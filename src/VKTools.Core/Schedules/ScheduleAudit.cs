using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using VKTools.Core.Checks;

namespace VKTools.Core.Schedules
{
    /// <summary>Что значит графа для проверки: по имени параметра без префикса набора (ADSK_, Р_).</summary>
    public enum AuditRole
    {
        Other,
        Position,
        Name,
        Mark,
        Code,
        Maker,
        Unit,
        Quantity,
        Note,
    }

    /// <summary>Графа спецификации так, как её видит проверка.</summary>
    public sealed class AuditField
    {
        public AuditField(string name, AuditRole role)
        {
            Name = name;
            Role = role;
        }

        /// <summary>Заголовок графы, иначе имя параметра — для текста отчёта.</summary>
        public string Name { get; }

        public AuditRole Role { get; }

        public bool Hidden { get; set; }

        /// <summary>Поле сортировки/группировки: строки спецификации различаются по его значению.</summary>
        public bool Sort { get; set; }

        /// <summary>«Подсчитать итоги»: значения строки складываются, а не дают «‹варианты›».</summary>
        public bool Totals { get; set; }

        /// <summary>Шаг округления в спецификации (0,1; 0,01), 0 — не известен.</summary>
        public double Accuracy { get; set; }

        /// <summary>Имя параметра графы (у комбинированной — первого); пусто — не параметр (формула, счёт).</summary>
        public string Parameter { get; set; } = string.Empty;
    }

    /// <summary>Элемент спецификации: значения граф в порядке <see cref="AuditSchedule.Fields"/>.</summary>
    public sealed class AuditElement
    {
        public AuditElement(long id, IReadOnlyList<string> values)
        {
            Id = id;
            Values = values;
        }

        public long Id { get; }

        /// <summary>Текст графы, как его показывает спецификация (пусто — нет значения или параметра).</summary>
        public IReadOnlyList<string> Values { get; }

        /// <summary>Числа граф с итогами (количество); NaN — нет числа. Может быть null.</summary>
        public IReadOnlyList<double>? Numbers { get; set; }

        public string Category { get; set; } = string.Empty;

        public string Family { get; set; } = string.Empty;

        public string Type { get; set; } = string.Empty;

        /// <summary>Размер («20 мм», «50-32»): вместе с семейством и типом — «один типоразмер».</summary>
        public string Size { get; set; } = string.Empty;

        public string System { get; set; } = string.Empty;

        /// <summary>Место в модели, мм: концы трубы или углы габарита (6 чисел); null — не читалось, дубли не ищутся.</summary>
        public IReadOnlyList<double>? Place { get; set; }

        /// <summary>Родитель вложенного (0 — сам по себе): одинаковые детали одного семейства задуманы автором семейства.</summary>
        public long Parent { get; set; }

        /// <summary>Наименование и код: «Р_» и ADSK_ этого элемента (набор «Р_»); пусто — не читалось.</summary>
        public string OwnName { get; set; } = string.Empty;

        public string AdskName { get; set; } = string.Empty;

        public string OwnCode { get; set; } = string.Empty;

        public string AdskCode { get; set; } = string.Empty;

        /// <summary>«Р_Количество» элемента вне спецификаций; NaN — нет значения или набор ADSK_.</summary>
        public double OwnQuantity { get; set; } = double.NaN;

        /// <summary>Поля «Р_»/ADSK_ прочитаны (набор «Р_»): пустое <see cref="OwnName"/> значит «не заполнено», а не «не читалось».</summary>
        public bool OwnRead { get; set; }
    }

    public sealed class AuditSchedule
    {
        public AuditSchedule(long id, string name, IReadOnlyList<AuditField> fields)
        {
            Id = id;
            Name = name;
            Fields = fields;
        }

        public long Id { get; }

        public string Name { get; }

        public IReadOnlyList<AuditField> Fields { get; }

        /// <summary>«Для каждого экземпляра»: каждая строка — один элемент, «‹варианты›» не бывает.</summary>
        public bool Itemized { get; set; }

        public List<AuditElement> Elements { get; } = new List<AuditElement>();

        /// <summary>Графа позиции сверху вниз, как в таблице Revit (шапки и пустые строки тоже); null — таблица не читалась.</summary>
        public List<string>? TablePositions { get; set; }

        /// <summary>Том сквозной нумерации из настройки «Позиции»; пусто — номера с 1.</summary>
        public string Volume { get; set; } = string.Empty;
    }

    /// <summary>
    /// «Проверить спецификацию» (0.17.0): строки спецификации собираются так же, как в Revit (по полям сортировки),
    /// и по ним ищется то, что на «Пушкареве» искали глазами и правили через туннель: «‹варианты›» с причиной,
    /// пустые графы, количество, которое округляется в 0, дыры и повторы позиций, разные единицы, текст «не найдено»
    /// из таблиц семейств, элементы вне спецификаций и в двух спецификациях сразу. Только чтение.
    /// </summary>
    public static class ScheduleAudit
    {
        public const string Variants = "«‹варианты›» в строке";
        public const string NameSplit = "Один типоразмер — разные наименования";
        public const string Empty = "Пустые графы";
        public const string Zero = "Количество округляется в 0";
        public const string Numbering = "Нумерация позиций";

        public const string Excluded = "Служебные элементы «!»";

        /// <summary>Категория труб (как её отдаёт Revit на русском).</summary>
        public const string PipeCategory = "Трубы";
        public const string Units = "Единицы измерения";
        public const string FamilyText = "Текст из таблицы семейства";
        public const string Outside = "Вне спецификаций";
        public const string Twice = "В нескольких спецификациях";
        public const string Duplicates = "Дубли в одной точке";
        public const string Stale = "«Р_» от другого типоразмера";
        public const string Sizes = "Угол или Ду не как в ADSK_";
        public const string Standards = "ГОСТ не как у семейства";
        public const string Summary = "Итог";

        /// <summary>Допуск совпадения места дублей, мм.</summary>
        private const double DuplicateTolerance = 10;

        private const int MaxListed = 6;

        private static readonly (string Suffix, AuditRole Role)[] Roles =
        {
            ("Позиция", AuditRole.Position),
            ("Наименование", AuditRole.Name),
            ("Марка", AuditRole.Mark),
            ("Код изделия", AuditRole.Code),
            ("Завод-изготовитель", AuditRole.Maker),
            ("Единица измерения", AuditRole.Unit),
            ("Количество", AuditRole.Quantity),
            ("Примечание", AuditRole.Note),
        };

        private static readonly string[] FamilyMarkers = { "не найден", "проверить" };

        /// <summary>«ADSK_Наименование», «Р_Наименование» → Name; «ADSK_Позиция_Сортировка» → Other.</summary>
        public static AuditRole RoleOf(string parameterName)
        {
            string name = (parameterName ?? string.Empty).Trim();
            int us = name.IndexOf('_');
            string bare = us > 0 && us < name.Length - 1 ? name.Substring(us + 1) : name;
            foreach ((string suffix, AuditRole role) in Roles)
            {
                if (string.Equals(bare, suffix, StringComparison.OrdinalIgnoreCase)) return role;
            }
            return AuditRole.Other;
        }

        /// <param name="outside">Элементы категорий ВК, не попавшие ни в одну проверенную спецификацию (null — не проверять).</param>
        public static List<CheckFinding> Run(IReadOnlyList<AuditSchedule> schedules, IReadOnlyList<AuditElement>? outside = null)
        {
            var findings = new List<CheckFinding>();
            int rows = 0;
            var checkedSchedules = new List<AuditSchedule>();
            foreach (AuditSchedule original in schedules)
            {
                AuditSchedule schedule = WithoutExcluded(original, findings);
                checkedSchedules.Add(schedule);
                List<Row> built = BuildRows(schedule);
                rows += built.Count;
                CheckVariants(schedule, built, findings);
                CheckNameSplit(schedule, built, findings);
                CheckEmpty(schedule, built, findings);
                CheckZero(schedule, built, findings);
                CheckNumbering(schedule, built, schedules, findings);
                CheckUnits(schedule, findings);
                CheckFamilyText(schedule, findings);
            }
            CheckVolumes(checkedSchedules, findings);
            CheckTwice(checkedSchedules, findings);
            CheckDuplicates(checkedSchedules, findings);
            HashSet<long> stale = CheckStale(checkedSchedules, findings);
            CheckSizes(checkedSchedules, stale, findings);
            CheckStandards(checkedSchedules, findings);
            if (outside != null) CheckOutside(outside, findings);
            int elements = checkedSchedules.SelectMany(s => s.Elements).Select(e => e.Id).Distinct().Count();
            findings.Add(new CheckFinding(Summary, Severity.Info,
                $"Проверено спецификаций: {schedules.Count}, строк: {rows}, элементов: {elements}. "
                + (findings.Any(f => f.Severity != Severity.Info) ? "Замечания выше: «Выделить» показывает элементы в модели." : "Замечаний нет.")));
            return findings;
        }

        /// <summary>
        /// Элементы с наименованием на «!» («!Не учитывать») — служебные: в проверки не идут.
        /// Если они всё же есть в спецификации, это отдельное замечание (строка видна на листе).
        /// </summary>
        private static AuditSchedule WithoutExcluded(AuditSchedule schedule, List<CheckFinding> findings)
        {
            int nameIdx = Index(schedule, AuditRole.Name);
            if (nameIdx < 0) return schedule;
            var excluded = schedule.Elements.Where(e => IsExcludedName(Value(e, nameIdx))).ToList();
            if (excluded.Count == 0) return schedule;
            var finding = new CheckFinding(Excluded, Severity.Warning,
                $"«{schedule.Name}»: {excluded.Count} эл. с наименованием на «!» ({string.Join("; ", excluded.Select(e => Shorten(Value(e, nameIdx), 40)).Distinct(StringComparer.Ordinal).Take(MaxListed))}) — в остальных проверках не участвуют")
            {
                Current = "строка «!…» в спецификации",
                Expected = "служебные элементы скрыты фильтром",
                Action = $"Если строка видна на листе — добавьте в спецификацию фильтр «{schedule.Fields[nameIdx].Name} не начинается с !». Если скрыта иначе — ничего делать не нужно.",
                Category = excluded[0].Category,
                Family = excluded[0].Family,
                Type = excluded[0].Type,
            };
            Attach(finding, excluded);
            findings.Add(finding);
            var kept = new AuditSchedule(schedule.Id, schedule.Name, schedule.Fields) { Itemized = schedule.Itemized, TablePositions = schedule.TablePositions, Volume = schedule.Volume };
            kept.Elements.AddRange(schedule.Elements.Where(e => !IsExcludedName(Value(e, nameIdx))));
            return kept;
        }

        /// <summary>
        /// «К4.1 10» → «К4.1»: имя системы Revit — сокращение и порядковый номер. У прибора систем несколько: «К1.1 2,Т3.1,В1.1 54» → «В1.1, К1.1, Т3.1» —
        /// порядок и номера у каждого прибора свои, и одинаковые умывальники попадали в отчёт разными строками.
        /// </summary>
        public static string SystemOfName(string name)
        {
            string text = (name ?? string.Empty).Trim();
            if (text.IndexOf(',') >= 0)
            {
                return string.Join(", ", text.Split(',').Select(SystemOfName).Where(s => s.Length > 0).Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal));
            }
            int space = text.LastIndexOf(' ');
            if (space <= 0) return text;
            return text.Skip(space + 1).All(char.IsDigit) ? text.Substring(0, space).TrimEnd() : text;
        }

        /// <summary>Расчётная позиция плагина (_SYS_SpecCalcItem): один типоразмер на разные материалы — так задумано.</summary>
        private static bool IsService(AuditElement e) => e.Family.StartsWith("_SYS_", StringComparison.Ordinal);

        public static bool IsExcludedName(string name) => name.StartsWith("!", StringComparison.Ordinal);

        /// <summary>
        /// Наименование без чисел: «Отвод 90° … Ду50» и «Отвод 45° … Ду50» → одно и то же.
        /// Отличие только в числах у одного типоразмера — это разные изделия (угол, Ду у семейств без параметра размера,
        /// диаметр трубы у изоляции), а не «разъехавшееся» имя.
        /// </summary>
        public static string WithoutNumbers(string name)
        {
            var sb = new StringBuilder(name.Length);
            bool inNumber = false;
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool digit = char.IsDigit(c);
                bool joiner = inNumber && (c == ',' || c == '.') && i + 1 < name.Length && char.IsDigit(name[i + 1]);
                if (digit || joiner)
                {
                    if (!inNumber) sb.Append('#');
                    inNumber = true;
                    continue;
                }
                inNumber = false;
                sb.Append(c);
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- строки

        private sealed class Row
        {
            public Row(string key) => Key = key;

            public string Key { get; }

            public List<AuditElement> Elements { get; } = new List<AuditElement>();

            public string Label { get; set; } = string.Empty;
        }

        /// <summary>Строки спецификации так, как их собирает Revit (по полям сортировки), в порядке первого элемента — для «Позиций».</summary>
        public static List<List<AuditElement>> Rows(AuditSchedule schedule) => BuildRows(schedule).Select(r => r.Elements).ToList();

        /// <summary>Значение графы элемента (пусто, если графы нет).</summary>
        public static string ValueOf(AuditElement e, int fieldIndex) => fieldIndex < 0 ? string.Empty : Value(e, fieldIndex);

        /// <summary>Индекс графы роли (видимые раньше скрытых); -1 — нет.</summary>
        public static int FieldOf(AuditSchedule schedule, AuditRole role) => Index(schedule, role);

        /// <summary>Сравнение «по-человечески»: «2» &lt; «10».</summary>
        public static IComparer<string> Natural => NaturalOrder.Instance;

        private static List<Row> BuildRows(AuditSchedule schedule)
        {
            var sortIdx = Enumerable.Range(0, schedule.Fields.Count).Where(i => schedule.Fields[i].Sort).ToList();
            var rows = new Dictionary<string, Row>(StringComparer.Ordinal);
            var order = new List<Row>();
            foreach (AuditElement e in schedule.Elements)
            {
                // Без «Для каждого экземпляра» Revit сливает элементы с одинаковыми полями сортировки (без них — всё в одну строку)
                string key = schedule.Itemized
                    ? "#" + e.Id.ToString(CultureInfo.InvariantCulture)
                    : string.Join("\u001f", sortIdx.Select(i => Value(e, i)));
                if (!rows.TryGetValue(key, out Row? row))
                {
                    rows[key] = row = new Row(key);
                    order.Add(row);
                }
                row.Elements.Add(e);
            }
            int nameIdx = Index(schedule, AuditRole.Name);
            int posIdx = Index(schedule, AuditRole.Position);
            foreach (Row row in order) row.Label = Label(schedule, row, nameIdx, posIdx);
            return order;
        }

        /// <summary>
        /// Заголовок группы, под которым элемент стоит в спецификации: первое поле сортировки (обычно сокращение системы),
        /// если это не наименование/позиция/марка. Иначе — система элемента. Так у начинки шкафов в отчёте та же система,
        /// что в шапке спецификации, а не система родителя или соседа.
        /// </summary>
        public static string GroupOf(AuditSchedule schedule, AuditElement e)
        {
            // Поле сортировки, похожее на систему («UNI_Сокращение для системы», «Р_Сокращение системы»), а не «UNI_Сортировка» = 6
            for (int i = 0; i < schedule.Fields.Count; i++)
            {
                AuditField f = schedule.Fields[i];
                if (!f.Sort || f.Role != AuditRole.Other) continue;
                if (f.Name.IndexOf("систем", StringComparison.OrdinalIgnoreCase) < 0) continue;
                string v = Value(e, i);
                if (v.Length > 0) return v;
            }
            return e.System;
        }

        private static string Label(AuditSchedule schedule, Row row, int nameIdx, int posIdx)
        {
            AuditElement first = row.Elements[0];
            string name = nameIdx >= 0 ? Common(row, nameIdx) : string.Empty;
            if (name.Length == 0) name = $"{first.Family}: {first.Type}".Trim(' ', ':');
            string pos = posIdx >= 0 ? Common(row, posIdx) : string.Empty;
            string sys = GroupOf(schedule, first);
            var label = new StringBuilder();
            if (sys.Length > 0) label.Append(sys).Append(", ");
            if (pos.Length > 0) label.Append("поз. ").Append(pos).Append(", ");
            label.Append(Shorten(name, 90));
            return label.ToString();
        }

        /// <summary>Значение графы, одно на всю строку; иначе пусто.</summary>
        private static string Common(Row row, int idx)
        {
            string? value = null;
            foreach (AuditElement e in row.Elements)
            {
                string v = Value(e, idx);
                if (value == null) value = v;
                else if (!string.Equals(value, v, StringComparison.Ordinal)) return string.Empty;
            }
            return value ?? string.Empty;
        }

        private static string Value(AuditElement e, int idx) => idx < e.Values.Count ? (e.Values[idx] ?? string.Empty).Trim() : string.Empty;

        private static double Number(AuditElement e, int idx) => e.Numbers != null && idx < e.Numbers.Count ? e.Numbers[idx] : double.NaN;

        private static int Index(AuditSchedule schedule, AuditRole role)
        {
            for (int i = 0; i < schedule.Fields.Count; i++)
            {
                if (schedule.Fields[i].Role == role && !schedule.Fields[i].Hidden) return i;
            }
            for (int i = 0; i < schedule.Fields.Count; i++)
            {
                if (schedule.Fields[i].Role == role) return i;
            }
            return -1;
        }

        // ---------------------------------------------------------------- проверки

        private static void CheckVariants(AuditSchedule schedule, List<Row> rows, List<CheckFinding> findings)
        {
            if (schedule.Itemized) return;
            for (int f = 0; f < schedule.Fields.Count; f++)
            {
                AuditField field = schedule.Fields[f];
                if (field.Hidden || field.Totals) continue;
                foreach (Row row in rows)
                {
                    if (row.Elements.Count < 2) continue;
                    var groups = row.Elements.GroupBy(e => Value(e, f), StringComparer.Ordinal)
                        .Select(g => (Value: g.Key, Items: g.ToList())).OrderByDescending(g => g.Items.Count).ThenBy(g => g.Value, StringComparer.CurrentCulture).ToList();
                    if (groups.Count < 2) continue;
                    bool tie = groups[0].Items.Count == groups[1].Items.Count;
                    List<AuditElement> suspects = (tie ? groups : groups.Skip(1)).SelectMany(g => g.Items).ToList();
                    var finding = new CheckFinding(Variants, Severity.Warning,
                        $"«{schedule.Name}»: строка «{row.Label}» — в графе «{field.Name}» «‹варианты›» ({groups.Count} значения)")
                    {
                        Current = Breakdown(groups),
                        Expected = "одно значение на строку",
                        Action = VariantAction(field.Role, groups),
                    };
                    Attach(finding, suspects);
                    findings.Add(finding);
                }
            }
        }

        private static string VariantAction(AuditRole role, List<(string Value, List<AuditElement> Items)> groups)
        {
            bool hasEmpty = groups.Any(g => g.Value.Length == 0);
            switch (role)
            {
                case AuditRole.Position:
                    return hasEmpty
                        ? "У части одинаковых изделий позиция пустая: выделите их и дайте ту же позицию (или кнопка «Позиции» перенумерует спецификацию целиком)."
                        : "У одинаковых изделий разные позиции (например, начинка шкафов пронумерована по шкафам). Выровняйте позицию или решите, что это разные строки, и добавьте позицию в сортировку.";
                case AuditRole.Name:
                    return "В одну строку слились разные наименования: графа наименования не входит в сортировку или показывает другой параметр, чем сортировка "
                        + "(комбинированная графа на ADSK_ при сортировке по Р_). Проверьте «Сортировка/группировка» и «Поля».";
                case AuditRole.Note:
                    return "Разное примечание у одинаковых изделий («или аналог» не у всех): заполните одинаково у выделенных элементов или в таблице плагина.";
                default:
                    return hasEmpty
                        ? "У части элементов строки графа пустая: заполните её у выделенных элементов (марку/код/завод — «Марки и поставщики»)."
                        : "Разные значения графы у элементов одной строки: заполните одинаково или добавьте графу в сортировку, если это разные изделия.";
            }
        }

        private static void CheckNameSplit(AuditSchedule schedule, List<Row> rows, List<CheckFinding> findings)
        {
            int nameIdx = Index(schedule, AuditRole.Name);
            if (nameIdx < 0 || schedule.Fields[nameIdx].Hidden) return;
            var byType = schedule.Elements.Where(e => (e.Family.Length > 0 || e.Type.Length > 0) && !IsService(e))
                .GroupBy(e => (e.Family, e.Type, e.Size));
            foreach (var group in byType)
            {
                var names = group.Select(e => Value(e, nameIdx)).Where(v => v.Length > 0)
                    .GroupBy(v => v, StringComparer.Ordinal).Select(g => (Value: g.Key, Count: g.Count())).OrderByDescending(g => g.Count).ToList();
                if (names.Count < 2) continue;
                // У труб размер в ключе надёжный — там «ø15x2,8» и «ø21.3x2,8» одного Ду и есть ошибка.
                // У фитингов, муфт и изоляции «размер» часто не тот (толщина, пусто) — отличие только в числах не считаем.
                bool numbersMatter = string.Equals(group.First().Category, PipeCategory, StringComparison.OrdinalIgnoreCase);
                if (!numbersMatter && names.Select(n => WithoutNumbers(n.Value)).Distinct(StringComparer.Ordinal).Count() < 2) continue;
                string size = group.Key.Size.Length > 0 ? ", " + group.Key.Size : string.Empty;
                var finding = new CheckFinding(NameSplit, Severity.Warning,
                    $"«{schedule.Name}»: «{group.Key.Family}: {group.Key.Type}{size}» — {names.Count} наименования, это {names.Count} строки вместо одной")
                {
                    Current = string.Join("; ", names.Take(MaxListed).Select(n => $"«{Shorten(n.Value, 80)}» — {n.Count} шт.")),
                    Expected = "одно наименование на типоразмер",
                    Action = "Обычно отличается одно слово («…неоцинкованная…» и без него): кнопка «Одно наименование…» запишет выбранное в Р_Наименование "
                        + "и запомнит правило в модели; либо поправьте правило «Имён труб»/«Изоляции» или ADSK_Наименование в семействе. Выделены элементы с более редким вариантом.",
                    Category = group.First().Category,
                    Family = group.Key.Family,
                    Type = group.Key.Type,
                };
                string major = names[0].Value;
                Attach(finding, group.Where(e => !string.Equals(Value(e, nameIdx), major, StringComparison.Ordinal) && Value(e, nameIdx).Length > 0));
                finding.NameParameter = schedule.Fields[nameIdx].Parameter;
                foreach ((string value, int _) in names)
                {
                    finding.NameVariants.Add(new NameVariant(value, group.Where(e => string.Equals(Value(e, nameIdx), value, StringComparison.Ordinal)).Select(e => e.Id).ToList()));
                }
                findings.Add(finding);
            }
        }

        private static void CheckEmpty(AuditSchedule schedule, List<Row> rows, List<CheckFinding> findings)
        {
            foreach (AuditRole role in new[] { AuditRole.Name, AuditRole.Position, AuditRole.Unit, AuditRole.Quantity })
            {
                int idx = Index(schedule, role);
                if (idx < 0 || schedule.Fields[idx].Hidden) continue;
                AuditField field = schedule.Fields[idx];
                var empty = new List<AuditElement>();
                foreach (Row row in rows)
                {
                    bool isEmpty;
                    if (role == AuditRole.Quantity && field.Totals)
                    {
                        double sum = RowSum(row, idx);
                        isEmpty = double.IsNaN(sum) ? row.Elements.All(e => Value(e, idx).Length == 0) : sum == 0;
                    }
                    else
                    {
                        isEmpty = row.Elements.All(e => IsBlank(Value(e, idx)));
                    }
                    if (isEmpty) empty.AddRange(row.Elements);
                }
                foreach (var group in empty.GroupBy(e => (e.Family, e.Type)).OrderByDescending(g => g.Count()))
                {
                    AuditElement first = group.First();
                    string systems = string.Join(", ", group.Select(e => GroupOf(schedule, e)).Where(s => s.Length > 0).Distinct().OrderBy(s => s, StringComparer.CurrentCulture).Take(MaxListed));
                    var finding = new CheckFinding(Empty, role == AuditRole.Name || role == AuditRole.Quantity ? Severity.Error : Severity.Warning,
                        $"«{schedule.Name}»: пустая графа «{field.Name}» — {group.Count()} эл. «{group.Key.Family}: {group.Key.Type}»"
                        + (systems.Length > 0 ? $" ({systems})" : string.Empty))
                    {
                        Current = role == AuditRole.Quantity ? "0 или пусто" : "пусто",
                        Expected = "значение",
                        Action = EmptyAction(role),
                        Category = first.Category,
                        Family = group.Key.Family,
                        Type = group.Key.Type,
                    };
                    Attach(finding, group);
                    findings.Add(finding);
                }
            }
        }

        private static string EmptyAction(AuditRole role) => role switch
        {
            AuditRole.Name => "Наименование не собралось: у труб — «Имена труб» (пустые «Комментарии к типоразмеру»), у изоляции — «Изоляция», "
                + "у фасонины — таблица выбора семейства не нашла типоразмер. В строке спецификации без имени эти метры и штуки теряются.",
            AuditRole.Quantity => "Количество 0: у труб и изоляции — «Запас труб» (или ADSK_Количество не заполнено в модели), у штучных — параметр количества в семействе.",
            AuditRole.Position => "Позиция не задана: заполните ADSK_Позиция (набор «Р_» перенесёт её «Системой и этажом»).",
            _ => "Единица не задана: заполните «Единицу измерения» в типе семейства.",
        };

        private static void CheckZero(AuditSchedule schedule, List<Row> rows, List<CheckFinding> findings)
        {
            int idx = Index(schedule, AuditRole.Quantity);
            if (idx < 0) return;
            AuditField field = schedule.Fields[idx];
            if (field.Hidden || field.Accuracy <= 0) return;
            foreach (Row row in rows)
            {
                double sum = RowSum(row, idx);
                if (double.IsNaN(sum) || sum <= 0 || sum >= field.Accuracy / 2) continue;
                int unitIdx = Index(schedule, AuditRole.Unit);
                string unit = unitIdx >= 0 ? Common(row, unitIdx) : string.Empty;
                var finding = new CheckFinding(Zero, Severity.Error,
                    $"«{schedule.Name}»: строка «{row.Label}» — количество {Format(sum)} {unit} при округлении {Format(field.Accuracy)} покажется как 0")
                {
                    Current = Format(sum) + (unit.Length > 0 ? " " + unit : string.Empty),
                    Expected = $"не меньше {Format(field.Accuracy / 2)}",
                    Action = unit.Contains("3") || unit.Contains("³")
                        ? "Изоляцию малой толщины удобнее считать в метрах (длина), а не в м³: поменяйте единицу или добавьте знаков в графе «Кол.» (Формат поля)."
                        : "Добавьте знаков после запятой в графе количества (Формат поля) или проверьте единицу.",
                };
                Attach(finding, row.Elements);
                findings.Add(finding);
            }
        }

        private static double RowSum(Row row, int idx)
        {
            double sum = 0;
            bool any = false;
            foreach (AuditElement e in row.Elements)
            {
                double n = Number(e, idx);
                if (double.IsNaN(n)) continue;
                sum += n;
                any = true;
            }
            return any ? sum : double.NaN;
        }

        private static void CheckNumbering(AuditSchedule schedule, List<Row> rows, IReadOnlyList<AuditSchedule> all, List<CheckFinding> findings)
        {
            int idx = Index(schedule, AuditRole.Position);
            if (idx < 0 || schedule.Fields[idx].Hidden) return;
            var byPosition = new Dictionary<string, List<Row>>(StringComparer.Ordinal);
            var numbers = new SortedSet<int>();
            foreach (Row row in rows)
            {
                string pos = Common(row, idx);
                if (IsBlank(pos)) continue;
                if (!byPosition.TryGetValue(pos, out List<Row>? list)) byPosition[pos] = list = new List<Row>();
                list.Add(row);
                if (LeadingInt(pos) is int n) numbers.Add(n);
            }
            foreach (KeyValuePair<string, List<Row>> kv in byPosition.Where(kv => kv.Value.Count > 1).OrderBy(kv => kv.Key, NaturalOrder.Instance))
            {
                var finding = new CheckFinding(Numbering, Severity.Warning,
                    $"«{schedule.Name}»: позиция {kv.Key} у {kv.Value.Count} разных строк")
                {
                    Current = string.Join("; ", kv.Value.Take(MaxListed).Select(r => "«" + r.Label + "»")),
                    Expected = "своя позиция у каждой строки",
                    Action = "Обычно это одно изделие под двумя наименованиями (см. «Один типоразмер — разные наименования») или ошибка нумерации. "
                        + "Перенумерация по спецификации — кнопка «Позиции».",
                };
                Attach(finding, kv.Value.SelectMany(r => r.Elements));
                findings.Add(finding);
            }
            CheckOrder(schedule, findings);
            if (numbers.Count == 0) return;
            int max = numbers.Max;
            // Сквозная по тому: первый номер спецификации зависит от предыдущей, начало проверяет CheckVolumes
            bool volume = schedule.Volume.Length > 0;
            string previous = volume || numbers.Min <= 1 ? string.Empty : EndsAt(all, schedule, numbers.Min - 1);
            if (previous.Length > 0)
            {
                findings.Add(new CheckFinding(Numbering, Severity.Info,
                    $"«{schedule.Name}»: номера {numbers.Min}…{max} продолжают «{previous}» — нумерация сквозная, а том в «Позициях» не задан. "
                    + "Перед перенумерацией впишите в таблицу «Позиций» строку с «том …», иначе номера начнутся с 1."));
            }
            int min = volume || previous.Length > 0 ? numbers.Min : 1;
            var missing = Enumerable.Range(min, max - min + 1).Where(n => !numbers.Contains(n)).ToList();
            if (missing.Count == 0) return;
            findings.Add(new CheckFinding(Numbering, Severity.Warning,
                $"«{schedule.Name}»: в нумерации {min}…{max} нет {missing.Count} номеров")
            {
                Current = "нет: " + Ranges(missing),
                Expected = volume ? $"позиции подряд, сквозные по тому «{schedule.Volume}»" : "позиции подряд с 1 в каждой спецификации (решение 2026-11-24)",
                Action = !volume && missing.Count > max / 2
                    ? "Похоже, нумерация сквозная по модели, а не по спецификации. Перенумерацию с 1 сделает кнопка «Позиции»; если том нумеруется насквозь — задайте в её таблице «том …»."
                    : "Номера заняты элементами, которых в этой спецификации нет, или освободились после правок. Перенумерацию без дыр сделает кнопка «Позиции».",
            });
        }

        /// <summary>Имя другой спецификации без тома, номера которой заканчиваются на <paramref name="last"/>; пусто — такой нет.</summary>
        private static string EndsAt(IReadOnlyList<AuditSchedule> all, AuditSchedule self, int last)
        {
            foreach (AuditSchedule s in all)
            {
                int idx = Index(s, AuditRole.Position);
                if (idx < 0 || s.Id == self.Id || s.Volume.Length > 0) continue;
                if (s.Elements.Select(e => LeadingInt(Value(e, idx)) ?? 0).DefaultIfEmpty(0).Max() == last) return s.Name;
            }
            return string.Empty;
        }

        /// <summary>Сквозная нумерация тома: диапазоны спецификаций не должны пересекаться (после правок одной номера «наезжают» на другую).</summary>
        private static void CheckVolumes(IReadOnlyList<AuditSchedule> schedules, List<CheckFinding> findings)
        {
            foreach (IGrouping<string, AuditSchedule> volume in schedules.Where(s => s.Volume.Length > 0).GroupBy(s => s.Volume, StringComparer.OrdinalIgnoreCase))
            {
                var ranges = new List<(string Name, int Min, int Max)>();
                foreach (AuditSchedule s in volume)
                {
                    int idx = Index(s, AuditRole.Position);
                    if (idx < 0) continue;
                    var numbers = s.Elements.Select(e => LeadingInt(Value(e, idx))).Where(n => n.HasValue).Select(n => n!.Value).ToList();
                    if (numbers.Count > 0) ranges.Add((s.Name, numbers.Min(), numbers.Max()));
                }
                ranges.Sort((a, b) => a.Min.CompareTo(b.Min));
                for (int i = 1; i < ranges.Count; i++)
                {
                    int expected = ranges[i - 1].Max + 1;
                    if (ranges[i].Min == expected) continue;
                    findings.Add(new CheckFinding(Numbering, Severity.Warning,
                        $"том «{volume.Key}»: «{ranges[i].Name}» начинается с {ranges[i].Min}, а «{ranges[i - 1].Name}» заканчивается на {ranges[i - 1].Max}")
                    {
                        Current = string.Join("; ", ranges.Select(r => $"«{r.Name}» {r.Min}…{r.Max}")),
                        Expected = $"продолжение с {expected}",
                        Action = "После правок одной спецификации перенумеруйте том целиком — кнопка «Позиции».",
                    });
                }
            }
        }

        /// <summary>Номера в таблице сверху вниз должны расти: 1, 2, 2.1, 2.2, 3… Иначе после правок порядок строк поменялся.</summary>
        private static void CheckOrder(AuditSchedule schedule, List<CheckFinding> findings)
        {
            if (schedule.TablePositions == null) return;
            List<string> breaks = PositionOrderBreaks(schedule.TablePositions);
            if (breaks.Count == 0) return;
            findings.Add(new CheckFinding(Numbering, Severity.Warning,
                $"«{schedule.Name}»: номера идут не по порядку строк — {breaks.Count} мест")
            {
                Current = string.Join("; ", breaks.Take(MaxListed)),
                Expected = "сверху вниз 1, 2, 2.1, 2.2, 3…",
                Action = "После правок модели или наименований строки переставились. Перенумерация по порядку строк — кнопка «Позиции».",
            });
        }

        /// <summary>Места, где номер в таблице меньше предыдущего или деталь «N.k» стоит не под строкой N. Пустые и нечисловые ячейки пропускаются.</summary>
        public static List<string> PositionOrderBreaks(IReadOnlyList<string> cells)
        {
            var result = new List<string>();
            (int Main, int Sub)? prev = null;
            string prevText = string.Empty;
            foreach (string raw in cells)
            {
                string text = (raw ?? string.Empty).Trim();
                if (!TryPosition(text, out int main, out int sub)) continue;
                if (prev is (int pm, int ps))
                {
                    bool back = main < pm || (main == pm && sub < ps);
                    bool orphan = sub > 0 && main != pm;
                    if (back || orphan) result.Add(orphan && !back ? $"{text} не под строкой {main} (после {prevText})" : $"{prevText} → {text}");
                }
                prev = (main, sub);
                prevText = text;
            }
            return result;
        }

        private static bool TryPosition(string text, out int main, out int sub)
        {
            main = 0;
            sub = 0;
            if (text.Length == 0) return false;
            int dot = text.IndexOf('.');
            string head = dot < 0 ? text : text.Substring(0, dot);
            string tail = dot < 0 ? string.Empty : text.Substring(dot + 1);
            if (!int.TryParse(head, NumberStyles.None, CultureInfo.InvariantCulture, out main)) return false;
            if (dot < 0) return true;
            return int.TryParse(tail, NumberStyles.None, CultureInfo.InvariantCulture, out sub) && sub > 0;
        }

        private static void CheckUnits(AuditSchedule schedule, List<CheckFinding> findings)
        {
            int idx = Index(schedule, AuditRole.Unit);
            if (idx < 0 || schedule.Fields[idx].Hidden) return;
            var meters = schedule.Elements.Select(e => (Element: e, Raw: Value(e, idx))).Where(x => IsMeter(x.Raw))
                .GroupBy(x => x.Raw, StringComparer.Ordinal).Select(g => (Value: g.Key, Items: g.Select(x => x.Element).ToList()))
                .OrderByDescending(g => g.Items.Count).ToList();
            if (meters.Count < 2) return;
            var finding = new CheckFinding(Units, Severity.Warning,
                $"«{schedule.Name}»: метры записаны по-разному — {string.Join(", ", meters.Select(m => "«" + m.Value + "»"))}")
            {
                Current = string.Join("; ", meters.Select(m => $"«{m.Value}» — {m.Items.Count} эл. ({string.Join(", ", m.Items.Select(e => e.Type).Distinct().Take(3))})")),
                Expected = "одна единица — «м»",
                Action = "«Марки и поставщики» → галка «Единицы одинаково»: в «Р_Единица измерения» все метры станут «м», семейства менять не нужно.",
            };
            Attach(finding, meters.Skip(1).SelectMany(m => m.Items));
            findings.Add(finding);
        }

        private static void CheckFamilyText(AuditSchedule schedule, List<CheckFinding> findings)
        {
            for (int f = 0; f < schedule.Fields.Count; f++)
            {
                if (schedule.Fields[f].Hidden) continue;
                int idx = f;
                var hits = schedule.Elements.Select(e => (Element: e, Text: Value(e, idx)))
                    .Where(x => FamilyMarkers.Any(m => x.Text.IndexOf(m, StringComparison.CurrentCultureIgnoreCase) >= 0))
                    .GroupBy(x => x.Text, StringComparer.Ordinal);
                foreach (var hit in hits)
                {
                    AuditElement first = hit.First().Element;
                    var finding = new CheckFinding(FamilyText, Severity.Error,
                        $"«{schedule.Name}»: в графе «{schedule.Fields[f].Name}» текст «{Shorten(hit.Key, 80)}» — {hit.Count()} эл.")
                    {
                        Current = hit.Key,
                        Expected = "наименование изделия",
                        Action = "Семейство не нашло типоразмер в своей таблице выбора (или помечено «ПРОВЕРИТЬ»): подберите существующий типоразмер у выделенных элементов или дополните таблицу семейства.",
                        Category = first.Category,
                        Family = first.Family,
                        Type = first.Type,
                    };
                    Attach(finding, hit.Select(x => x.Element));
                    findings.Add(finding);
                }
            }
        }

        private static void CheckTwice(IReadOnlyList<AuditSchedule> schedules, List<CheckFinding> findings)
        {
            if (schedules.Count < 2) return;
            var where = new Dictionary<long, List<string>>();
            var elements = new Dictionary<long, AuditElement>();
            foreach (AuditSchedule schedule in schedules)
            {
                foreach (AuditElement e in schedule.Elements)
                {
                    if (!where.TryGetValue(e.Id, out List<string>? list)) where[e.Id] = list = new List<string>();
                    if (!list.Contains(schedule.Name)) list.Add(schedule.Name);
                    elements[e.Id] = e;
                }
            }
            foreach (var group in where.Where(kv => kv.Value.Count > 1).GroupBy(kv => string.Join("\u001f", kv.Value)).OrderByDescending(g => g.Count()))
            {
                List<string> names = group.First().Value;
                var finding = new CheckFinding(Twice, Severity.Warning,
                    $"{group.Count()} эл. сразу в {names.Count} спецификациях: {string.Join(", ", names.Select(n => "«" + n + "»"))}")
                {
                    Current = string.Join(", ", group.Select(kv => elements[kv.Key]).Select(e => e.Family + ": " + e.Type).Distinct().Take(MaxListed)),
                    Expected = "элемент в одной спецификации",
                    Action = "Посчитаются дважды, а номер позиции станет неоднозначным (нумерация своя в каждой спецификации). "
                        + "Разведите фильтры (зона, этаж, помещение «только в своей») или не отмечайте справочную спецификацию при проверке.",
                };
                Attach(finding, group.Select(kv => elements[kv.Key]));
                findings.Add(finding);
            }
        }

        /// <summary>
        /// Два одинаковых элемента в одном месте — в спецификации лишнее количество. На «Можайском Вале» так нашлись 118 лишних хомутов SML:
        /// вложенный хомут был включён у обеих деталей стыка. Элементы с количеством 0 (фланец, оставленный ради трубы) не считаются.
        /// </summary>
        private static void CheckDuplicates(IReadOnlyList<AuditSchedule> schedules, List<CheckFinding> findings)
        {
            var elements = new Dictionary<long, AuditElement>();
            // Один тип может быть двумя изделиями: муфты Ду100 и Ду65 адаптера и перехода отличаются только наименованием (Пушкарев)
            var names = new Dictionary<long, string>();
            foreach (AuditSchedule schedule in schedules)
            {
                int qty = Index(schedule, AuditRole.Quantity);
                int name = Index(schedule, AuditRole.Name);
                foreach (AuditElement e in schedule.Elements)
                {
                    names[e.Id] = name < 0 ? string.Empty : Value(e, name);
                    if (e.Place == null || e.Place.Count != 6 || (qty >= 0 && Math.Abs(Number(e, qty)) < 1e-9)) continue;
                    elements[e.Id] = e;
                }
            }
            foreach (var group in elements.Values.GroupBy(e => (e.Category, e.Family, e.Type, e.Size, Name: names[e.Id])))
            {
                List<AuditElement> sorted = group.OrderBy(e => e.Place![0]).ThenBy(e => e.Id).ToList();
                var extra = new List<AuditElement>();
                var taken = new HashSet<long>();
                var kept = new List<AuditElement>();
                for (int i = 0; i < sorted.Count; i++)
                {
                    if (taken.Contains(sorted[i].Id)) continue;
                    bool pair = false;
                    for (int j = i + 1; j < sorted.Count && sorted[j].Place![0] - sorted[i].Place![0] <= DuplicateTolerance; j++)
                    {
                        if (taken.Contains(sorted[j].Id) || !SamePlace(sorted[i], sorted[j])) continue;
                        if (sorted[i].Parent != 0 && sorted[i].Parent == sorted[j].Parent) continue;
                        taken.Add(sorted[j].Id);
                        extra.Add(sorted[j]);
                        pair = true;
                    }
                    if (pair) kept.Add(sorted[i]);
                }
                if (extra.Count == 0) continue;
                bool nested = extra.Any(e => e.Parent != 0);
                var finding = new CheckFinding(Duplicates, Severity.Warning,
                    $"{extra.Count} лишн. эл. «{group.Key.Family}: {group.Key.Type}» стоят в той же точке, что такие же ({kept.Count} мест)")
                {
                    Current = "id " + string.Join(", ", kept.Take(MaxListed).Select(e => e.Id)) + (kept.Count > MaxListed ? "…" : string.Empty) + " — под ними лежат лишние",
                    Expected = "один элемент в одном месте",
                    Action = nested
                        ? "Вложенная деталь включена у обоих соседних элементов (хомут, крепёж стыка): выключите её галкой у одного из них. «Выделить» показывает лишние."
                        : "Проверьте выделенные элементы и удалите копии: в спецификации количество завышено. Если это не дубль, ничего делать не нужно.",
                };
                Attach(finding, extra);
                findings.Add(finding);
            }
        }

        private static bool SamePlace(AuditElement a, AuditElement b)
        {
            for (int i = 0; i < 6; i++)
            {
                if (Math.Abs(a.Place![i] - b.Place![i]) > DuplicateTolerance) return false;
            }
            return true;
        }

        /// <summary>
        /// «Р_» копируется только в пустые, поэтому после смены типа элемент остаётся со старым наименованием. Просто «Р_ ≠ ADSK_» — норма
        /// (имена труб, правила, ручная правка); подозрительно, когда «Р_» слово в слово как ADSK_ другого типоразмера модели.
        /// </summary>
        private static HashSet<long> CheckStale(IReadOnlyList<AuditSchedule> schedules, List<CheckFinding> findings)
        {
            var elements = new Dictionary<long, AuditElement>();
            foreach (AuditElement e in schedules.SelectMany(s => s.Elements)) elements[e.Id] = e;
            var found = new HashSet<long>();
            int differ = elements.Values.Count(e => Differs(e.OwnName, e.AdskName) || Differs(e.OwnCode, e.AdskCode));
            foreach ((string what, Func<AuditElement, string> own, Func<AuditElement, string> adsk) in new (string, Func<AuditElement, string>, Func<AuditElement, string>)[]
                { ("Наименование", e => e.OwnName, e => e.AdskName), ("Код изделия", e => e.OwnCode, e => e.AdskCode) })
            {
                // Только в своём семействе: одно имя у разных семейств бывает задумано (повороты REHAU на Пушкареве)
                var source = new Dictionary<(string Family, string Value), AuditElement>();
                foreach (AuditElement e in elements.Values)
                {
                    string value = adsk(e);
                    if (!IsBlank(value) && !source.ContainsKey((e.Family, value))) source[(e.Family, value)] = e;
                }
                var stale = elements.Values.Where(e => Differs(own(e), adsk(e)) && source.TryGetValue((e.Family, own(e)), out AuditElement? other) && !SameTypeSize(e, other));
                foreach (var group in stale.GroupBy(e => (e.Family, e.Type, e.Size, Own: own(e), Adsk: adsk(e))).OrderByDescending(g => g.Count()))
                {
                    AuditElement other = source[(group.Key.Family, group.Key.Own)];
                    var finding = new CheckFinding(Stale, Severity.Warning,
                        $"{group.Count()} эл. «{group.Key.Family}: {group.Key.Type}»: «Р_{what}» как у другого типоразмера («{other.Family}: {other.Type}»" + (other.Size.Length > 0 ? $", {other.Size}" : string.Empty) + ")")
                    {
                        Current = "Р_: " + Shorten(group.Key.Own, 90),
                        Expected = "ADSK_: " + Shorten(group.Key.Adsk, 90),
                        Action = $"Похоже, тип сменили после заполнения «Р_». Очистите «Р_{what}» у выделенных и запустите «Система и этаж» — значение возьмётся из ADSK_. Если так задумано, оставьте.",
                    };
                    Attach(finding, group);
                    findings.Add(finding);
                    found.UnionWith(group.Select(e => e.Id));
                }
            }
            if (differ > 0)
            {
                findings.Add(new CheckFinding(Stale, Severity.Info,
                    $"Наименование или код в «Р_» отличается от ADSK_ у {differ} эл. — это норма для имён труб, правил и ручной правки; подозрительные перечислены отдельно."));
            }
            return found;
        }

        /// <summary>
        /// Угол и Ду в «Р_Наименование» против ADSK_ того же элемента: на Пушкареве так нашлись бы 19 строк — отводы 45°, записанные 90°,
        /// и хомуты DN50 под именем DN100. Уже названные «Р_ от другого типоразмера» (<paramref name="skip"/>) не повторяются.
        /// </summary>
        private static void CheckSizes(IReadOnlyList<AuditSchedule> schedules, HashSet<long> skip, List<CheckFinding> findings)
        {
            var elements = new Dictionary<long, AuditElement>();
            foreach (AuditElement e in schedules.SelectMany(s => s.Elements)) elements[e.Id] = e;
            foreach (var group in elements.Values.Where(e => !skip.Contains(e.Id) && Differs(e.OwnName, e.AdskName))
                .GroupBy(e => (e.Family, e.Type, e.OwnName, e.AdskName)).OrderByDescending(g => g.Count()))
            {
                string what = NameNumbers.Conflict(group.Key.OwnName, group.Key.AdskName);
                if (what.Length == 0) continue;
                AuditElement first = group.First();
                var finding = new CheckFinding(Sizes, Severity.Warning,
                    $"{group.Count()} эл. «{group.Key.Family}: {group.Key.Type}»: {what} в «Р_Наименование» не как в ADSK_Наименование")
                {
                    Current = "Р_: " + Shorten(group.Key.OwnName, 90),
                    Expected = "ADSK_: " + Shorten(group.Key.AdskName, 90),
                    Action = "Сверьте с деталью в модели. Верно ADSK_ — очистите «Р_Наименование» у выделенных и запустите «Система и этаж», потом «Позиции». Верно «Р_» — оставьте.",
                    Category = first.Category,
                    Family = group.Key.Family,
                    Type = group.Key.Type,
                };
                Attach(finding, group);
                findings.Add(finding);
            }
        }

        /// <summary>
        /// Номер ГОСТ в марке против номера в имени семейства: тройник «…ГОСТ8948-9-75» с маркой «ГОСТ 6948-75» (Пушкарев).
        /// Сравнение с ADSK_Марка не помогает: ошибка пришла из неё.
        /// </summary>
        private static void CheckStandards(IReadOnlyList<AuditSchedule> schedules, List<CheckFinding> findings)
        {
            var marks = new Dictionary<long, (AuditElement Element, string Mark)>();
            foreach (AuditSchedule schedule in schedules)
            {
                int idx = Index(schedule, AuditRole.Mark);
                if (idx < 0) continue;
                foreach (AuditElement e in schedule.Elements) marks[e.Id] = (e, Value(e, idx));
            }
            foreach (var group in marks.Values.GroupBy(m => (m.Element.Family, m.Mark)).OrderByDescending(g => g.Count()))
            {
                HashSet<string> family = NameNumbers.Standards(group.Key.Family);
                HashSet<string> mark = NameNumbers.Standards(group.Key.Mark);
                if (family.Count == 0 || mark.Count == 0 || family.Overlaps(mark)) continue;
                AuditElement first = group.First().Element;
                var finding = new CheckFinding(Standards, Severity.Warning,
                    $"{group.Count()} эл. «{group.Key.Family}»: в марке {Shorten(group.Key.Mark, 60)}, а в имени семейства ГОСТ {string.Join(", ", family)}")
                {
                    Current = Shorten(group.Key.Mark, 90),
                    Expected = "ГОСТ " + string.Join(", ", family),
                    Action = "Проверьте номер: опечатка в марке — исправьте её в семействе и в «Р_Марка» (или строкой в «Марках и поставщиках»). Марка верная — оставьте.",
                    Category = first.Category,
                    Family = group.Key.Family,
                    Type = first.Type,
                };
                Attach(finding, group.Select(m => m.Element));
                findings.Add(finding);
            }
        }

        private static bool Differs(string own, string adsk) => !IsBlank(own) && !IsBlank(adsk) && !string.Equals(own, adsk, StringComparison.Ordinal);

        private static bool SameTypeSize(AuditElement a, AuditElement b) => a.Family == b.Family && a.Type == b.Type && a.Size == b.Size;

        private static void CheckOutside(IReadOnlyList<AuditElement> all, List<CheckFinding> findings)
        {
            List<AuditElement> outside = all.Where(e => !IsExcludedName(e.OwnName) && !IsExcludedName(e.AdskName)).ToList();

            // Новые детали с пустыми «Р_» — настоящая потеря; среди сотен строк про обрезки и вложенные муфты их не видно (Пушкарев: 5 деталей)
            List<AuditElement> blank = outside.Where(e => e.OwnRead && IsBlank(e.OwnName) && (e.Parent == 0 || !IsBlank(e.AdskName))).ToList();
            foreach (var group in blank.GroupBy(e => (e.Category, e.System)).OrderByDescending(g => g.Count()))
            {
                AuditElement first = group.First();
                var finding = new CheckFinding(Outside, Severity.Error,
                    $"{group.Count()} эл. «{group.Key.Category}» {(group.Key.System.Length > 0 ? $"системы «{group.Key.System}»" : "без системы")} не в спецификации: «Р_» не заполнены")
                {
                    Current = string.Join("; ", group.Select(e => IsBlank(e.AdskName) ? e.Family + ": " + e.Type : Shorten(e.AdskName, 80)).Distinct().Take(MaxListed)),
                    Expected = "«Р_Наименование», «Р_Количество» и система заполнены",
                    Action = "Скорее всего, элементы добавили после подготовки. Запустите «Система и этаж», «Запас труб» и «Имена труб» (для труб), затем «Позиции»: строки и номера изменятся. "
                        + "Если их в этой спецификации быть не должно (например, сантехника отдельно) — ничего не запускайте.",
                    Category = group.Key.Category,
                    Family = first.Family,
                    Type = first.Type,
                };
                Attach(finding, group);
                findings.Add(finding);
            }

            // Количество 0 при заполненном имени ставят нарочно: длина обрезка перенесена в соседнюю трубу, фланец оставлен ради соединения
            List<AuditElement> zero = outside.Where(e => e.OwnRead && !IsBlank(e.OwnName) && Math.Abs(e.OwnQuantity) < 1e-9).ToList();
            if (zero.Count > 0)
            {
                var finding = new CheckFinding(Outside, Severity.Info,
                    $"{zero.Count} эл. с «Р_Количество» = 0 не в спецификациях — обычно так и задумано (обрезки, чья длина учтена в соседней трубе, вложенные детали).");
                Attach(finding, zero);
                findings.Add(finding);
            }

            var handled = new HashSet<long>(blank.Concat(zero).Select(e => e.Id));
            foreach (var group in outside.Where(e => !handled.Contains(e.Id)).GroupBy(e => (e.Category, e.System)).OrderByDescending(g => g.Count()))
            {
                AuditElement first = group.First();
                string sys = group.Key.System.Length > 0 ? $"системы «{group.Key.System}»" : "без системы";
                var finding = new CheckFinding(Outside, Severity.Warning,
                    $"{group.Count()} эл. «{group.Key.Category}» {sys} не попали ни в одну проверенную спецификацию")
                {
                    Current = string.Join(", ", group.Select(e => e.Family + ": " + e.Type).Distinct().Take(MaxListed)),
                    Expected = "каждый элемент ВК — в одной спецификации",
                    Action = group.Key.System.Length == 0
                        ? "Нет системы: подключите к системе или задайте систему в «Системе и этаже» (приборы в двух системах, неподключённые трубы)."
                        : "Отсекли фильтры: проверьте у выделенных зону (ADSK_Группирование / помещение), этаж и «Учитывать в спецификации».",
                    Category = group.Key.Category,
                    Family = first.Family,
                    Type = first.Type,
                };
                Attach(finding, group);
                findings.Add(finding);
            }
        }

        // ---------------------------------------------------------------- помощники

        private static void Attach(CheckFinding finding, IEnumerable<AuditElement> elements)
        {
            foreach (AuditElement e in elements)
            {
                if (finding.ElementId == null)
                {
                    finding.ElementId = e.Id;
                    if (finding.Category.Length == 0) finding.Category = e.Category;
                    if (finding.Family.Length == 0) finding.Family = e.Family;
                    if (finding.Type.Length == 0) finding.Type = e.Type;
                }
                finding.RelatedElementIds.Add(e.Id);
            }
        }

        private static string Breakdown(List<(string Value, List<AuditElement> Items)> groups) =>
            string.Join("; ", groups.Take(MaxListed).Select(g => $"{(g.Value.Length == 0 ? "(пусто)" : "«" + Shorten(g.Value, 70) + "»")} — {g.Items.Count} шт."))
            + (groups.Count > MaxListed ? $"; ещё {groups.Count - MaxListed}" : string.Empty);

        private static bool IsBlank(string value) => value.Length == 0 || value == "-" || value == "—";

        /// <summary>Метры в разном написании: «м», «п.м», «пог.м», «м.п.», «м пог.».</summary>
        public static bool IsMeter(string unit)
        {
            string raw = unit ?? string.Empty;
            if (raw.Any(c => char.IsDigit(c) || c == '²' || c == '³')) return false;
            string u = new string(raw.ToLowerInvariant().Where(char.IsLetter).ToArray());
            return u == "м" || u == "пм" || u == "погм" || u == "мп" || u == "мпог";
        }

        public static int? LeadingInt(string position)
        {
            long n = 0;
            int i = 0;
            while (i < position.Length && position[i] >= '0' && position[i] <= '9')
            {
                n = n * 10 + (position[i] - '0');
                if (n > int.MaxValue) return null;
                i++;
            }
            return i == 0 ? (int?)null : (int)n;
        }

        /// <summary>1, 2, 3, 5, 7, 8 → «1–3, 5, 7, 8».</summary>
        public static string Ranges(IReadOnlyList<int> numbers)
        {
            var parts = new List<string>();
            for (int i = 0; i < numbers.Count; i++)
            {
                int start = numbers[i];
                int end = start;
                while (i + 1 < numbers.Count && numbers[i + 1] == end + 1) end = numbers[++i];
                parts.Add(end - start >= 2 ? $"{start}–{end}" : end == start ? start.ToString(CultureInfo.InvariantCulture)
                    : $"{start}, {end}");
                if (parts.Count >= 40)
                {
                    parts.Add("…");
                    break;
                }
            }
            return string.Join(", ", parts);
        }

        private static string Format(double value) => value.ToString("0.####", CultureInfo.GetCultureInfo("ru-RU"));

        private static string Shorten(string text, int max) => text.Length <= max ? text : text.Substring(0, max - 1) + "…";

        /// <summary>
        /// Как сортирует Revit: числа внутри текста сравниваются числами — «2» &lt; «10», «отвод DN50» &lt; «отвод DN100»
        /// (проверка на Пушкареве 2026-12-23: посимвольное сравнение ставило DN100 раньше DN50).
        /// </summary>
        private sealed class NaturalOrder : IComparer<string>
        {
            public static readonly NaturalOrder Instance = new NaturalOrder();

            public int Compare(string? x, string? y)
            {
                string a = x ?? string.Empty;
                string b = y ?? string.Empty;
                int i = 0;
                int j = 0;
                while (i < a.Length && j < b.Length)
                {
                    if (IsDigit(a[i]) && IsDigit(b[j]))
                    {
                        string p = Digits(a, ref i);
                        string q = Digits(b, ref j);
                        // Без ведущих нулей длиннее — больше: так не бывает переполнения на артикулах
                        int c = p.Length != q.Length ? p.Length.CompareTo(q.Length) : string.CompareOrdinal(p, q);
                        if (c != 0) return c;
                        continue;
                    }
                    int d = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                    if (d != 0) return d;
                    i++;
                    j++;
                }
                int rest = (a.Length - i).CompareTo(b.Length - j);
                return rest != 0 ? rest : string.CompareOrdinal(a, b);
            }

            private static bool IsDigit(char c) => c >= '0' && c <= '9';

            private static string Digits(string text, ref int i)
            {
                int start = i;
                while (i < text.Length && IsDigit(text[i])) i++;
                return text.Substring(start, i - start).TrimStart('0');
            }
        }
    }
}
