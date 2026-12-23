using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using VKTools.Core.Config;
using VKTools.Core.Schedules;
using VKTools.Core.Spec;
using VKTools.Revit.Compat;
using VKTools.Revit.Infrastructure;

namespace VKTools.Revit.Schedules
{
    internal sealed class ScheduleResult
    {
        public long? ScheduleId { get; set; }

        public string? Error { get; set; }

        public List<string> Lines { get; } = new List<string>();

        public List<string> Notes { get; } = new List<string>();
    }

    /// <summary>
    /// Создание и обновление спецификации. Встроенная форма — новая спецификация нескольких категорий по schedule_form.csv;
    /// эталон — копия существующей (оформление переходит как есть). В обоих случаях плагин ставит только свои фильтры
    /// по полям системы и этажа (старые по этим полям снимает), остальные фильтры эталона не трогает.
    /// </summary>
    internal static class ScheduleBuilder
    {
        private const double MmPerFoot = 304.8;

        public static ScheduleResult Create(Document doc, ScheduleModelData data, ScheduleRequest request)
        {
            var result = new ScheduleResult();
            string name = ScheduleRequest.CleanName(request.Name);
            if (name.Length == 0)
            {
                result.Error = "не задано название";
                return result;
            }
            if (data.ViewNames.Contains(name))
            {
                result.Error = $"вид «{name}» уже есть в модели. Задайте другое название или обновите созданную спецификацию в списке ниже";
                return result;
            }
            ViewSchedule? template = null;
            int other = 0;
            if (!request.UsesForm)
            {
                template = new FilteredElementCollector(doc).OfClass(typeof(ViewSchedule)).Cast<ViewSchedule>()
                    .FirstOrDefault(v => !v.IsTemplate && v.Name == request.Template);
                if (template == null)
                {
                    result.Error = $"эталона «{request.Template}» нет в модели";
                    return result;
                }
                other = ScheduleModel.OtherFilters(doc, template.Definition, data);
            }
            ScheduleFilterSet set = data.Plan(request, other, out List<string> systems, out List<string> floors);
            if (set.Error != null)
            {
                result.Error = set.Error;
                return result;
            }

            var collector = new FailureCollector();
            using (Transaction t = FailureCollector.Start(doc, "VK Tools: создать спецификацию", collector))
            {
                try
                {
                    ViewSchedule schedule;
                    if (template == null)
                    {
                        schedule = ViewSchedule.CreateSchedule(doc, ElementId.InvalidElementId);
                        schedule.Name = name;
                        ApplyForm(doc, schedule, data, request, result);
                    }
                    else
                    {
                        ElementId copyId = template.Duplicate(ViewDuplicateOption.Duplicate);
                        schedule = (ViewSchedule)doc.GetElement(copyId);
                        schedule.Name = name;
                        if (schedule.ViewTemplateId != ElementId.InvalidElementId)
                        {
                            string templateName = doc.GetElement(schedule.ViewTemplateId)?.Name ?? "?";
                            schedule.ViewTemplateId = ElementId.InvalidElementId;
                            result.Notes.Add($"копия отвязана от шаблона вида «{templateName}»: иначе шаблон не дал бы поставить фильтры (эталон не тронут)");
                        }
                        if (ParamProfile.IsOwn) RemapToOwn(doc, schedule, result);
                    }
                    if (!ApplyFilters(doc, schedule, data, request, set, result))
                    {
                        t.RollBack();
                        return result;
                    }
                    if (template == null || !request.KeepTemplateSort) ApplySorting(doc, schedule, data, request, template == null, result);
                    request.Name = name;
                    MarkPurpose(schedule, result);
                    Remember(request, data, set);
                    ScheduleStore.Write(schedule, request);
                    if (t.Commit() != TransactionStatus.Committed)
                    {
                        result.Error = "Revit не сохранил спецификацию: " + string.Join("; ", collector.Errors);
                        return result;
                    }
                    result.ScheduleId = schedule.Id.ToLong();
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                {
                    if (t.HasStarted() && !t.HasEnded()) t.RollBack();
                    result.Error = "Revit отказал: " + ex.Message;
                    Host.Log.Error("Создать спецификацию: Revit отказал.", ex);
                    return result;
                }
            }
            result.Lines.Add($"Системы: {(set.Systems.All ? "все" : ScheduleRequest.JoinAnd(systems))}.");
            result.Lines.Add($"Этажи: {(set.Floors.All ? "все" : ScheduleRequest.JoinAnd(floors))}.");
            if (!set.Zones.All) result.Lines.Add("Зоны: " + ScheduleRequest.JoinAnd(request.ResolveZones(data.Zones)) + ".");
            if (request.IsRoom) result.Lines.Add($"Помещение: {(request.RoomTitle.Length > 0 ? request.RoomTitle : request.Room)}" + (request.RoomExclusive ? " — только в этой спецификации." : "."));
            result.Lines.Add("Фильтры: " + string.Join("; ", set.Describe(data.SystemParam.Name, data.FloorParam.Name, data.RoomParam.Name, data.ZoneParam.Name)) + ".");
            return result;
        }

        /// <summary>Пересобрать фильтры созданной спецификации по сохранённому выбору и текущей модели.</summary>
        public static ScheduleResult Update(Document doc, ScheduleModelData data, long scheduleId)
        {
            var result = new ScheduleResult { ScheduleId = scheduleId };
            if (!(doc.GetElement(scheduleId.ToElementId()) is ViewSchedule schedule))
            {
                result.Error = "спецификации уже нет в модели";
                return result;
            }
            ScheduleRequest? request = ScheduleStore.Read(schedule);
            if (request == null)
            {
                result.Error = "спецификация создана не кнопкой «Создать спецификацию»";
                return result;
            }
            int other = ScheduleModel.OtherFilters(doc, schedule.Definition, data);
            ScheduleFilterSet set = data.Plan(request, other, out _, out _);
            if (set.Error != null)
            {
                result.Error = set.Error;
                return result;
            }
            var collector = new FailureCollector();
            using (Transaction t = FailureCollector.Start(doc, "VK Tools: обновить фильтры спецификации", collector))
            {
                try
                {
                    if (schedule.ViewTemplateId != ElementId.InvalidElementId)
                    {
                        schedule.ViewTemplateId = ElementId.InvalidElementId;
                        result.Notes.Add("спецификация отвязана от шаблона вида");
                    }
                    // 0.14.3: графы, оставшиеся на ADSK_ (в т. ч. комбинированные), переводятся на «Р_» и при «Обновить».
                    if (ParamProfile.IsOwn) RemapToOwn(doc, schedule, result);
                    if (!ApplyFilters(doc, schedule, data, request, set, result))
                    {
                        t.RollBack();
                        return result;
                    }
                    Remember(request, data, set);
                    ScheduleStore.Write(schedule, request);
                    if (t.Commit() != TransactionStatus.Committed)
                    {
                        result.Error = "Revit не сохранил изменения: " + string.Join("; ", collector.Errors);
                    }
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                {
                    if (t.HasStarted() && !t.HasEnded()) t.RollBack();
                    result.Error = "Revit отказал: " + ex.Message;
                    Host.Log.Error("Обновить фильтры спецификации: Revit отказал.", ex);
                }
            }
            result.Lines.Add("Фильтры: " + string.Join("; ", set.Describe(data.SystemParam.Name, data.FloorParam.Name, data.RoomParam.Name, data.ZoneParam.Name)) + ".");
            return result;
        }

        private static void Remember(ScheduleRequest request, ScheduleModelData data, ScheduleFilterSet set)
        {
            request.KnownSystems = data.Systems.ToList();
            request.KnownFloors = data.KnownFloorValues;
            request.KnownZones = data.Zones.ToList();
            request.SystemParam = data.SystemParam.Id;
            request.FloorParam = data.FloorParam.Id;
            request.FilterSignature = string.Join("\n", set.Describe(data.SystemParam.Name, data.FloorParam.Name, data.RoomParam.Name, data.ZoneParam.Name));
        }

        /// <summary>Графы формы: заголовок, ширина, выравнивание, итог. Неразвёрнутые строки, без общего итога.</summary>
        private static void ApplyForm(Document doc, ViewSchedule schedule, ScheduleModelData data, ScheduleRequest request, ScheduleResult result)
        {
            ScheduleDefinition definition = schedule.Definition;
            definition.IsItemized = false;
            definition.ShowGrandTotal = false;
            // Шапка граф есть в основной надписи («Девятиграфка_Шапка») — своя скрыта, иначе на листе две шапки
            definition.ShowHeaders = !request.HeaderInTitleBlock;
            // По ГОСТ 21.110 название — в основной надписи листа, не строкой над таблицей
            definition.ShowTitle = false;
            var missing = new List<string>();
            foreach (FormColumn column in data.Form)
            {
                ParamKey key = ParamKey.Shared(column.Parameter.Name, column.Parameter.Guid);
                ScheduleField? field = ScheduleFields.Ensure(doc, definition, key, column.Hidden);
                if (field == null)
                {
                    missing.Add(column.Parameter.Name);
                    continue;
                }
                field.ColumnHeading = column.Heading;
                field.GridColumnWidth = column.WidthMm / MmPerFoot;
                field.IsHidden = column.Hidden;
                field.HorizontalAlignment = column.Center ? ScheduleHorizontalAlignment.Center : ScheduleHorizontalAlignment.Left;
                MiddleVertically(field);
                if (column.Accuracy.HasValue && !RevitCompat.TrySetFieldAccuracy(doc, field, column.Accuracy.Value, out string? why))
                {
                    result.Notes.Add($"«{column.Heading}»: округление {column.Accuracy.Value.ToString(System.Globalization.CultureInfo.CurrentCulture)} не применилось ({why}) — формат как в проекте");
                }
                if (column.Total)
                {
                    if (field.CanTotal()) field.DisplayType = ScheduleFieldDisplayType.Totals;
                    else result.Notes.Add($"«{column.Heading}»: Revit не суммирует это поле («Вычислить итоги» недоступно)");
                }
            }
            if (missing.Count > 0)
            {
                result.Notes.Add("графы пропущены — параметров нет в проекте: " + string.Join(", ", missing)
                    + ". Добавьте их как параметры проекта (Управление → Параметры проекта, ФОП ADSK) и пересоздайте спецификацию");
            }
            // Высоту строк не задаём: с телом 2,5 мм Revit сам даёт строку как в эталоне, а длинные наименования переносятся без обрезки
            ApplyTextStyle(doc, schedule, result);
        }

        /// <summary>
        /// Свой набор «Р_» (0.14.0): в копии эталона КрМа3 графы ADSK_* заменяются на Р_* той же роли — место, заголовок, ширины,
        /// выравнивание, формат, стиль, итоги, скрытость, сортировка и фильтры переносятся на новую графу. Эталон не меняется.
        /// Вычисляемые графы (формулы с ADSK_*) Revit пересобрать не даёт — о них замечание.
        /// </summary>
        internal static void RemapToOwn(Document doc, ViewSchedule schedule, ScheduleResult result, bool legacyOnly = false)
        {
            ScheduleDefinition definition = schedule.Definition;
            var replaced = new List<string>();
            var failed = new List<string>();
            IList<ScheduleFieldId> order = definition.GetFieldOrder();
            for (int index = 0; index < order.Count; index++)
            {
                ScheduleField old = definition.GetField(order[index]);
                if (old.IsCalculatedField)
                {
                    if (old.GetName().IndexOf("ADSK_", StringComparison.Ordinal) >= 0) failed.Add($"«{old.ColumnHeading}» (вычисляемая)");
                    continue;
                }
#if REVIT2022_OR_GREATER
                if (old.IsCombinedParameterField)
                {
                    RemapCombined(doc, old, replaced, failed, legacyOnly);
                    continue;
                }
#endif
                if (!(doc.GetElement(old.ParameterId) is SharedParameterElement shared)) continue;
                ParamRole? role = ParamProfile.RoleOf(shared.GuidValue);
                if (role == null) continue;
                if (legacyOnly && !ParamProfile.LegacyOwnGuids.ContainsKey(shared.GuidValue)) continue;   // перенос «Р_» 0.14 → 0.15: ADSK_ графы не трогать
                OwnParamDef own = ParamProfile.Own(role.Value);
                if (shared.GuidValue == own.Guid) continue;
                SchedulableField? candidate = definition.GetSchedulableFields()
                    .Where(c => doc.GetElement(c.ParameterId) is SharedParameterElement sp && sp.GuidValue == own.Guid)
                    .OrderBy(c => c.FieldType == ScheduleFieldType.Instance ? 0 : 1).FirstOrDefault();
                if (candidate == null)
                {
                    failed.Add($"«{old.ColumnHeading}» ({own.Name} нет у категорий спецификации)");
                    continue;
                }
                try
                {
                    ScheduleField field = definition.InsertField(candidate, index);
                    field.ColumnHeading = old.ColumnHeading;
                    field.IsHidden = old.IsHidden;
                    field.HorizontalAlignment = old.HorizontalAlignment;
                    field.GridColumnWidth = old.GridColumnWidth;
                    field.SetStyle(old.GetStyle());
                    try
                    {
                        field.SetFormatOptions(old.GetFormatOptions());
                    }
                    catch (Autodesk.Revit.Exceptions.ApplicationException)
                    {
                        // формат числа к тексту не подходит — как в проекте
                    }
                    if (old.DisplayType == ScheduleFieldDisplayType.Totals && field.CanTotal()) field.DisplayType = ScheduleFieldDisplayType.Totals;

                    ScheduleFieldId oldId = old.FieldId;
                    ScheduleFieldId newId = field.FieldId;
                    IList<ScheduleSortGroupField> sorts = definition.GetSortGroupFields();
                    var remapped = new List<ScheduleSortGroupField>();
                    foreach (ScheduleSortGroupField sg in sorts)
                    {
                        if (sg.FieldId != oldId)
                        {
                            remapped.Add(sg);
                            continue;
                        }
                        remapped.Add(new ScheduleSortGroupField(newId, sg.SortOrder)
                        {
                            ShowHeader = sg.ShowHeader,
                            ShowFooter = sg.ShowFooter,
                            ShowBlankLine = sg.ShowBlankLine,
                        });
                    }
                    definition.SetSortGroupFields(remapped);
                    IList<ScheduleFilter> filters = definition.GetFilters();
                    foreach (ScheduleFilter f in filters)
                    {
                        if (f.FieldId == oldId) f.FieldId = newId;
                    }
                    definition.SetFilters(filters);
                    definition.RemoveField(oldId);
                    replaced.Add($"{shared.Name} → {own.Name}");
                    order = definition.GetFieldOrder();
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                {
                    failed.Add($"«{old.ColumnHeading}» ({ex.Message})");
                }
            }
            if (replaced.Count > 0) result.Notes.Add("графы эталона на свои параметры: " + string.Join(", ", replaced));
            if (failed.Count > 0) result.Notes.Add("графы остались на ADSK_ — проверьте вручную: " + string.Join("; ", failed));
        }

#if REVIT2022_OR_GREATER
        /// <summary>
        /// Графа «Комбинировать параметры» (Пушкарев 2026-11-23: наименование эталона КрМа3 показывало ADSK_, а сортировка уже шла по Р_ —
        /// в строках «‹варианты›» и пустые имена): части ADSK_ роли заменяются своими «Р_», префиксы и разделители сохраняются.
        /// </summary>
        private static void RemapCombined(Document doc, ScheduleField field, List<string> replaced, List<string> failed, bool legacyOnly)
        {
            IList<TableCellCombinedParameterData> parts = field.GetCombinedParameters();
            var updated = new List<TableCellCombinedParameterData>();
            var names = new List<string>();
            bool changed = false;
            foreach (TableCellCombinedParameterData part in parts)
            {
                ElementId id = part.ParamId;
                if (doc.GetElement(id) is SharedParameterElement shared && ParamProfile.RoleOf(shared.GuidValue) is ParamRole role
                    && shared.GuidValue != ParamProfile.Own(role).Guid && (!legacyOnly || ParamProfile.LegacyOwnGuids.ContainsKey(shared.GuidValue)))
                {
                    OwnParamDef own = ParamProfile.Own(role);
                    SharedParameterElement? target = SharedParameterElement.Lookup(doc, own.Guid);
                    if (target == null)
                    {
                        failed.Add($"«{field.ColumnHeading}» (комбинированная: {own.Name} нет в проекте)");
                        return;
                    }
                    id = target.Id;
                    names.Add($"{shared.Name} → {own.Name}");
                    changed = true;
                }
                TableCellCombinedParameterData copy = TableCellCombinedParameterData.Create();
                copy.ParamId = id;
                copy.Prefix = part.Prefix;
                copy.Suffix = part.Suffix;
                copy.Separator = part.Separator;
                copy.SampleValue = part.SampleValue;
                updated.Add(copy);
            }
            if (!changed) return;
            try
            {
                field.SetCombinedParameters(updated);
                replaced.Add($"«{field.ColumnHeading}» (комбинированная): " + string.Join(", ", names));
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                failed.Add($"«{field.ColumnHeading}» (комбинированная: {ex.Message})");
            }
        }
#endif

        /// <summary>Текст ячеек графы — по центру строки по вертикали (в многострочном наименовании соседние графы не прилипают к верху).</summary>
        private static void MiddleVertically(ScheduleField field)
        {
            TableCellStyle style = field.GetStyle();
            TableCellStyleOverrideOptions overrides = style.GetCellStyleOverrideOptions();
            overrides.VerticalAlignment = true;
            style.SetCellStyleOverrideOptions(overrides);
            style.FontVerticalAlignment = VerticalAlignmentStyle.Middle;
            field.SetStyle(style);
        }

        /// <summary>Шрифт по эталону (<see cref="ScheduleTextStyle"/>): тело 2,5 мм, шапка и заголовок 3,5 мм. Нет таких типов текста — создаются.</summary>
        private static void ApplyTextStyle(Document doc, ViewSchedule schedule, ScheduleResult result)
        {
            TextNoteType? body = TextType(doc, ScheduleTextStyle.BodyMm, ScheduleTextStyle.BodyWidth, result);
            TextNoteType? header = TextType(doc, ScheduleTextStyle.HeaderMm, null, result);
            if (body == null || header == null)
            {
                result.Notes.Add($"в проекте нет типов текста GOST {ScheduleTextStyle.BodyMm} и {ScheduleTextStyle.HeaderMm} мм, а шрифт «{ScheduleTextStyle.FontName}» в Windows не установлен — "
                    + "шрифт Revit по умолчанию. Назначьте свой в «Свойства → Внешний вид»");
                return;
            }
            if (!schedule.IsValidTextTypeId(body.Id) || !schedule.IsValidTextTypeId(header.Id)) return;
            schedule.BodyTextTypeId = body.Id;
            schedule.HeaderTextTypeId = header.Id;
            schedule.TitleTextTypeId = header.Id;
            result.Notes.Add($"шрифт: строки — «{body.Name}», шапка — «{header.Name}»");
        }

        /// <summary>Подходящий тип текста проекта или новый «VK Tools_GOST Common …»; null — нет ни типа, ни шрифта в Windows.</summary>
        private static TextNoteType? TextType(Document doc, double sizeMm, double? widthFactor, ScheduleResult result)
        {
            List<TextNoteType> types = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().ToList();
            List<TextTypeInfo> infos = types.Select(t => new TextTypeInfo(
                t.get_Parameter(BuiltInParameter.TEXT_FONT)?.AsString() ?? string.Empty,
                (t.get_Parameter(BuiltInParameter.TEXT_SIZE)?.AsDouble() ?? 0) * MmPerFoot,
                t.get_Parameter(BuiltInParameter.TEXT_WIDTH_SCALE)?.AsDouble() ?? 1)).ToList();
            int index = ScheduleTextStyle.Pick(infos, sizeMm, widthFactor);
            bool exact = index >= 0 && (widthFactor == null || Math.Abs(infos[index].WidthFactor - widthFactor.Value) < 0.005);
            if (exact) return types[index];
            TextNoteType? found = index >= 0 ? types[index] : null;
            bool installed = System.Windows.Media.Fonts.SystemFontFamilies.Any(f => string.Equals(f.Source, ScheduleTextStyle.FontName, StringComparison.OrdinalIgnoreCase));
            // Шрифта нет — Revit молча подставил бы Arial: лучше тип проекта с другой шириной, чем чужой шрифт
            if (types.Count == 0 || !installed) return found;
            string name = $"VK Tools_{ScheduleTextStyle.FontName} {sizeMm} мм" + (widthFactor.HasValue ? $" ({widthFactor.Value})" : string.Empty);
            if (types.Any(t => t.Name == name)) return types.First(t => t.Name == name);
            var created = (TextNoteType)(found ?? types[0]).Duplicate(name);
            created.get_Parameter(BuiltInParameter.TEXT_FONT)?.Set(ScheduleTextStyle.FontName);
            created.get_Parameter(BuiltInParameter.TEXT_SIZE)?.Set(sizeMm / MmPerFoot);
            created.get_Parameter(BuiltInParameter.TEXT_WIDTH_SCALE)?.Set(widthFactor ?? 1.0);
            result.Notes.Add($"создан тип текста «{name}» — такого в проекте не было");
            return created;
        }

        /// <summary>
        /// Снять фильтры плагина (по полям системы и этажа) и поставить новые. Поля добавляются скрытыми, если их нет.
        /// false — поле не добавить или Revit не принимает условие: причина в <paramref name="result"/>.
        /// </summary>
        private static bool ApplyFilters(Document doc, ViewSchedule schedule, ScheduleModelData data, ScheduleRequest request, ScheduleFilterSet set, ScheduleResult result)
        {
            ScheduleDefinition definition = schedule.Definition;
            ScheduleField? system = ScheduleFields.Ensure(doc, definition, data.SystemParam, true);
            if (system == null)
            {
                result.Error = $"параметра «{data.SystemParam.Name}» нет среди полей спецификации: назначьте его категориям ВК (Управление → Параметры проекта)";
                return false;
            }
            ScheduleField? floor = null;
            if (set.Floors.Conditions.Count > 0 || request.GroupByFloor)
            {
                floor = ScheduleFields.Ensure(doc, definition, data.FloorParam, true);
                if (floor == null && set.Floors.Conditions.Count > 0)
                {
                    result.Error = $"параметра «{data.FloorParam.Name}» нет среди полей спецификации: назначьте его категориям ВК (Управление → Параметры проекта)";
                    return false;
                }
            }

            ScheduleField? room = null;
            if (set.Rooms.Count > 0)
            {
                room = ScheduleFields.Ensure(doc, definition, data.RoomParam, true);
                if (room == null)
                {
                    result.Error = $"параметра «{data.RoomParam.Name}» нет среди полей спецификации: запустите «Система и этаж» — плагин добавит его";
                    return false;
                }
            }

            ScheduleField? zone = null;
            if (set.Zones.Conditions.Count > 0)
            {
                zone = ScheduleFields.Ensure(doc, definition, data.ZoneParam, true);
                if (zone == null)
                {
                    result.Error = $"параметра «{data.ZoneParam.Name}» нет среди полей спецификации: запустите «Система и этаж» с выбранным источником зоны — плагин добавит его";
                    return false;
                }
            }

            var keep = new List<ScheduleFilter>();
            var removed = new List<string>();
            foreach (ScheduleFilter filter in definition.GetFilters())
            {
                ScheduleField field = definition.GetField(filter.FieldId);
                if (data.IsReplaced(doc, field.ParameterId))
                {
                    if (!ScheduleFields.Is(doc, field.ParameterId, data.SystemParam) && !ScheduleFields.Is(doc, field.ParameterId, data.FloorParam)
                        && !ScheduleFields.Is(doc, field.ParameterId, data.RoomParam) && !ScheduleFields.Is(doc, field.ParameterId, data.ZoneParam))
                    {
                        removed.Add($"«{field.GetName()}» {FilterText(filter)}");
                    }
                    continue;
                }
                keep.Add(filter);
            }
            if (removed.Count > 0) result.Notes.Add("сняты фильтры эталона по системе: " + string.Join(", ", removed) + " — их заменяет выбор систем");
            var filters = new List<ScheduleFilter>(keep);
            foreach (FilterCondition c in set.SystemConditions)
            {
                ScheduleFilter? f = Make(definition, system.FieldId, c, data.SystemParam.Name, result);
                if (f == null) return false;
                filters.Add(f);
            }
            if (floor != null)
            {
                foreach (FilterCondition c in set.Floors.Conditions)
                {
                    ScheduleFilter? f = Make(definition, floor.FieldId, c, data.FloorParam.Name, result);
                    if (f == null) return false;
                    filters.Add(f);
                }
            }
            if (room != null)
            {
                foreach (FilterCondition c in set.Rooms)
                {
                    ScheduleFilter? f = Make(definition, room.FieldId, c, data.RoomParam.Name, result);
                    if (f == null) return false;
                    filters.Add(f);
                }
            }
            if (zone != null)
            {
                foreach (FilterCondition c in set.Zones.Conditions)
                {
                    ScheduleFilter? f = Make(definition, zone.FieldId, c, data.ZoneParam.Name, result);
                    if (f == null) return false;
                    filters.Add(f);
                }
            }
            definition.SetFilters(filters);
            return true;
        }

        /// <summary>Параметр вида для папок диспетчера (ADSK): созданная спецификация без листа — «Оформленные спецификации».</summary>
        public const string PurposeParam = "ADSK_Назначение вида";

        public const string PurposeValue = "Оформленные спецификации";

        private static void MarkPurpose(ViewSchedule schedule, ScheduleResult result)
        {
            Parameter? p = schedule.LookupParameter(PurposeParam);
            if (p == null || p.StorageType != StorageType.String) return;
            if (p.IsReadOnly)
            {
                result.Notes.Add($"«{PurposeParam}» только для чтения (задаёт шаблон вида?) — не изменён");
                return;
            }
            if (p.AsString() == PurposeValue) return;
            p.Set(PurposeValue);
            result.Notes.Add($"«{PurposeParam}» = «{PurposeValue}»");
        }

        private static string FilterText(ScheduleFilter filter)
        {
            string value = filter.IsStringValue ? filter.GetStringValue() : filter.IsDoubleValue ? filter.GetDoubleValue().ToString(System.Globalization.CultureInfo.CurrentCulture)
                : filter.IsIntegerValue ? filter.GetIntegerValue().ToString(System.Globalization.CultureInfo.CurrentCulture) : string.Empty;
            return value.Length > 0 ? $"{filter.FilterType} «{value}»" : filter.FilterType.ToString();
        }

        private static ScheduleFilter? Make(ScheduleDefinition definition, ScheduleFieldId fieldId, FilterCondition c, string fieldName, ScheduleResult result)
        {
            bool can = c.Kind switch
            {
                ConditionKind.HasParameter => definition.CanFilterByParameterExistence(fieldId),
                ConditionKind.HasValue => definition.CanFilterByValuePresence(fieldId),
                ConditionKind.BeginsWith or ConditionKind.NotBeginsWith => definition.CanFilterBySubstring(fieldId),
                _ => definition.CanFilterByValue(fieldId),
            };
            if (!can)
            {
                result.Error = $"Revit не позволяет фильтр {c.Describe(fieldName)} (поле не текстовое?)";
                return null;
            }
            return c.Kind switch
            {
                ConditionKind.HasParameter => new ScheduleFilter(fieldId, ScheduleFilterType.HasParameter),
                ConditionKind.HasValue => new ScheduleFilter(fieldId, ScheduleFilterType.HasValue),
                ConditionKind.Equal => new ScheduleFilter(fieldId, ScheduleFilterType.Equal, c.Value),
                ConditionKind.NotEqual => new ScheduleFilter(fieldId, ScheduleFilterType.NotEqual, c.Value),
                ConditionKind.BeginsWith => new ScheduleFilter(fieldId, ScheduleFilterType.BeginsWith, c.Value),
                _ => new ScheduleFilter(fieldId, ScheduleFilterType.NotBeginsWith, c.Value),
            };
        }

        /// <summary>Заголовки по системам и этажам, затем сортировка формы (или оставшаяся сортировка эталона).</summary>
        private static void ApplySorting(Document doc, ViewSchedule schedule, ScheduleModelData data, ScheduleRequest request, bool form, ScheduleResult result)
        {
            ScheduleDefinition definition = schedule.Definition;
            var fields = new List<ScheduleSortGroupField>();
            foreach ((bool on, ParamKey key) in new[] { (request.GroupBySystem, data.SystemParam), (request.GroupByFloor, data.FloorParam) })
            {
                if (!on) continue;
                ScheduleField? field = ScheduleFields.Ensure(doc, definition, key, true);
                if (field == null)
                {
                    result.Notes.Add($"заголовков по «{key.Name}» не будет: поля нет в спецификации");
                    continue;
                }
                fields.Add(new ScheduleSortGroupField(field.FieldId, ScheduleSortOrder.Ascending) { ShowHeader = true });
            }
            if (form)
            {
                foreach (FormColumn column in data.Form.Where(c => c.Sort > 0).OrderBy(c => c.Sort))
                {
                    ScheduleField? field = ScheduleFields.Find(doc, definition, ParamKey.Shared(column.Parameter.Name, column.Parameter.Guid));
                    if (field != null && definition.CanSortByField(field.FieldId)) fields.Add(new ScheduleSortGroupField(field.FieldId, ScheduleSortOrder.Ascending));
                }
            }
            else
            {
                foreach (ScheduleSortGroupField old in definition.GetSortGroupFields())
                {
                    ScheduleField field = definition.GetField(old.FieldId);
                    if (ScheduleFields.Is(doc, field.ParameterId, data.SystemParam) || ScheduleFields.Is(doc, field.ParameterId, data.FloorParam)) continue;
                    fields.Add(old);
                }
            }
            // Revit 2022 и раньше держит не больше 4 ключей: лишние с конца снимаются (с заметкой)
            while (true)
            {
                try
                {
                    definition.SetSortGroupFields(fields);
                    return;
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException) when (fields.Count > 1)
                {
                    ScheduleSortGroupField last = fields[fields.Count - 1];
                    result.Notes.Add($"ключ сортировки «{definition.GetField(last.FieldId).GetName()}» снят: Revit держит не больше 4 ключей");
                    fields.RemoveAt(fields.Count - 1);
                }
            }
        }
    }
}
