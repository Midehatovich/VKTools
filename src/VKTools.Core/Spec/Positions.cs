using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using VKTools.Core.Checks;
using VKTools.Core.Config;
using VKTools.Core.Text;

namespace VKTools.Core.Spec
{
    /// <summary>Строка таблицы «Спецификации»: маска имени спецификации → нумеровать с 1, сквозной по тому или не трогать.</summary>
    public sealed class PositionRule
    {
        public PositionRule(string mask, bool number, int line, string volume = "")
        {
            Mask = mask;
            Number = number;
            Line = line;
            Volume = volume;
        }

        public string Mask { get; }

        /// <summary>true — «с 1» или «том …», false — «не трогать».</summary>
        public bool Number { get; }

        /// <summary>Том сквозной нумерации («том ВК1» → «ВК1»); пусто — свои номера с 1.</summary>
        public string Volume { get; }

        public int Line { get; }

        public bool Matches(string scheduleName) => MaskText.Matches(Mask, scheduleName, string.Empty);
    }

    /// <summary>
    /// «Позиции» (0.17.1, решение 2026-11-24): своя нумерация в каждой оформленной спецификации, с 1, без дыр и повторов, в порядке строк.
    /// Номер пишется в параметр позиции, который показывает графа «Позиция» спецификации. Настройка хранится в модели (ключи pos.*).
    /// </summary>
    public sealed class PositionSettings
    {
        public const string MaskColumn = "Спецификация";
        public const string ModeColumn = "Нумерация";
        public const string NoteColumn = "Примечание";
        public const string NumberMode = "с 1";
        public const string KeepMode = "не трогать";

        /// <summary>«том ВК1»: спецификации одного тома нумеруются подряд (выпуски Пушкарева и Можайского Вала: ниже 1–662, выше 663–1131).</summary>
        public const string VolumePrefix = "том";

        public static readonly IReadOnlyList<string> Columns = new[] { MaskColumn, ModeColumn, NoteColumn };

        /// <summary>По умолчанию нумеруются все оформленные спецификации.</summary>
        public const string DefaultRules =
            "#schema=1\n"
            + "Спецификация;Нумерация;Примечание\n"
            + "*;с 1;все оформленные спецификации\n";

        private const string FlagsKey = "pos.flags";
        private const string ParamKeyName = "pos.param";
        private const string RulesKey = "pos.rules";
        private const string OwnNumberKey = "pos.ownNumber";

        /// <summary>Параметр позиции. Спецификация, графа «Позиция» которой показывает другой параметр, не нумеруется (замечание).</summary>
        public ParamKey? PosParam { get; set; }

        /// <summary>
        /// «Позиции вложенных через точку» (по умолчанию, решение 2026-11-26): детали сразу под родителем, «номер родителя.N» (39.1, 76.3),
        /// порядок держит скрытая графа «Р_Ключ позиции». false — «по порядку»: детали там, куда их ставит сортировка, свой номер.
        /// </summary>
        public bool SubNumbers { get; set; } = true;

        /// <summary>
        /// Вложенные детали, которые и «через точку» идут обычной строкой со своим номером: маски наименования через «;».
        /// Выпуск Пушкарева: подномера у комплекта крана и крепежа адаптеров, а направляющие и червячные хомуты — свои позиции.
        /// </summary>
        public string OwnNumberDetails { get; set; } = string.Empty;

        public bool HasOwnNumber(string name) => OwnNumberDetails.Split(';').Select(OwnMask).Any(m => m.Length > 0 && MaskText.Matches(m, name, string.Empty));

        /// <summary>Маски «Со своим номером», под которые не подошло ни одно наименование: опечатка в маске иначе видна только по сдвинутым номерам.</summary>
        public List<string> UnusedOwnMasks(IReadOnlyCollection<string> names) => OwnNumberDetails.Split(';').Select(OwnMask)
            .Where(m => m.Length > 0 && !names.Any(n => MaskText.Matches(m, n, string.Empty))).ToList();

        /// <summary>Точка в конце списка («…; Хомут червячный.») — конец фразы, а не часть маски: иначе маска молча не находит ничего.</summary>
        private static string OwnMask(string mask) => mask.IndexOf('*') >= 0 ? mask.Trim() : mask.Trim().TrimEnd('.', ',', ' ');

        public string Rules { get; set; } = DefaultRules;

        /// <summary>Только эти спецификации (шаг «Позиции» в «Создать спецификацию» — новая). Не хранится в модели; null — все по таблице.</summary>
        public IReadOnlyCollection<string>? OnlySchedules { get; set; }

        public static PositionSettings Default() => new PositionSettings { PosParam = ParamProfile.TargetKey(ParamRole.Position) };

        public PositionSettings Clone() => (PositionSettings)MemberwiseClone();

        public string Signature() => $"sub={(SubNumbers ? 1 : 0)}|{PosParam?.Id}|{OwnNumberDetails.Trim()}|" + InsulationSettings.Normalize(Rules);

        public void StoreTo(SpecProjectSettings settings, bool isDefault)
        {
            if (isDefault)
            {
                foreach (string key in new[] { FlagsKey, ParamKeyName, RulesKey, OwnNumberKey }) settings.Set(key, null);
                return;
            }
            settings.Set(FlagsKey, $"sub={(SubNumbers ? 1 : 0)}");
            settings.Set(OwnNumberKey, OwnNumberDetails.Trim().Length == 0 ? null : OwnNumberDetails.Trim());
            settings.Set(ParamKeyName, PosParam == null ? string.Empty : PosParam.Id + ";" + PosParam.Name);
            settings.Set(RulesKey, InsulationSettings.Normalize(Rules) == InsulationSettings.Normalize(DefaultRules) ? null : Rules);
        }

        public static bool IsStored(SpecProjectSettings settings) => settings.Get(FlagsKey) != null;

        public static PositionSettings? Parse(SpecProjectSettings settings, List<ConfigIssue> issues)
        {
            PositionSettings result = Default();
            result.SubNumbers = !(settings.Get(FlagsKey) ?? string.Empty).Split(';').Any(p => p.Trim() == "sub=0");
            result.OwnNumberDetails = settings.Get(OwnNumberKey) ?? string.Empty;
            bool ok = true;
            string? param = settings.Get(ParamKeyName);
            if (param != null) result.PosParam = StoredKey.Parse(param, "настройка проекта: позиции", "параметр позиции", issues, ref ok);
            string? rules = settings.Get(RulesKey);
            if (rules != null)
            {
                result.Rules = rules;
                var tableIssues = new List<ConfigIssue>();
                ParseRules(rules, tableIssues);
                if (tableIssues.Any(i => i.Severity == Severity.Error))
                {
                    issues.AddRange(tableIssues);
                    ok = false;
                }
            }
            return ok ? result : null;
        }

        public static List<PositionRule> ParseRules(string text, List<ConfigIssue> issues)
        {
            const string file = "таблица «Спецификации»";
            var result = new List<PositionRule>();
            CsvTable table;
            try
            {
                table = CsvTable.Parse((text ?? string.Empty).TrimStart('﻿'));
            }
            catch (FormatException ex)
            {
                issues.Add(new ConfigIssue(Severity.Error, file, null, ex.Message));
                return result;
            }
            foreach (string column in new[] { MaskColumn, ModeColumn })
            {
                if (!table.HasColumn(column))
                {
                    issues.Add(new ConfigIssue(Severity.Error, file, null, $"нет колонки «{column}»"));
                    return result;
                }
            }
            foreach (CsvRow row in table.Rows)
            {
                string mask = row.Get(MaskColumn).Trim();
                string mode = row.Get(ModeColumn).Trim();
                if (mask.Length == 0)
                {
                    issues.Add(new ConfigIssue(Severity.Error, file, row.LineNumber, "пустое имя спецификации (для всех — «*»)"));
                    continue;
                }
                bool number;
                string volume = string.Empty;
                if (string.Equals(mode, NumberMode, StringComparison.OrdinalIgnoreCase) || string.Equals(mode, "1", StringComparison.Ordinal)) number = true;
                else if (string.Equals(mode, KeepMode, StringComparison.OrdinalIgnoreCase) || mode.Length == 0) number = false;
                else if (VolumeOf(mode) is string v)
                {
                    number = true;
                    volume = v;
                }
                else
                {
                    issues.Add(new ConfigIssue(Severity.Error, file, row.LineNumber, $"«{mode}»: в «Нумерации» — «{NumberMode}», «{VolumePrefix} ВК1» (сквозная по тому) или «{KeepMode}»"));
                    continue;
                }
                result.Add(new PositionRule(mask, number, row.LineNumber, volume));
            }
            return result;
        }

        /// <summary>«том ВК1» → «ВК1»; без имени тома или другой режим — null.</summary>
        private static string? VolumeOf(string mode)
        {
            if (!mode.StartsWith(VolumePrefix, StringComparison.OrdinalIgnoreCase) || mode.Length <= VolumePrefix.Length || !char.IsWhiteSpace(mode[VolumePrefix.Length])) return null;
            string name = mode.Substring(VolumePrefix.Length).Trim();
            return name.Length == 0 ? null : name;
        }

        /// <summary>
        /// Порядок спецификаций внутри тома: по строкам таблицы; в одной строке (общая маска) — сначала «ниже», потом прочие, потом «выше»,
        /// затем по имени (по алфавиту «выше» встало бы раньше «ниже»).
        /// </summary>
        public static List<string> VolumeOrder(IReadOnlyList<PositionRule> rules, IEnumerable<string> scheduleNames, string volume)
        {
            static int Side(string name) => name.IndexOf("ниже", StringComparison.OrdinalIgnoreCase) >= 0 ? 0
                : name.IndexOf("выше", StringComparison.OrdinalIgnoreCase) >= 0 ? 2 : 1;
            return scheduleNames
                .Select(n => (Name: n, Rule: Match(rules, n)))
                .Where(x => x.Rule != null && SameVolume(x.Rule.Volume, volume))
                .OrderBy(x => x.Rule!.Line).ThenBy(x => Side(x.Name)).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.Name).ToList();
        }

        public static bool SameVolume(string a, string b) => a.Length > 0 && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Галка спецификации в окне: убрать строки с её точным именем и, если по оставшимся правилам режим другой, вставить строку
        /// «имя;с 1» или «имя;не трогать» сразу под заголовком (первой — она главнее масок). Строка с томом остаётся: снятая и
        /// возвращённая галка не должна терять сквозную нумерацию.
        /// </summary>
        public static string Toggle(string rules, string scheduleName, bool number)
        {
            string text = (rules ?? string.Empty).TrimStart('\uFEFF').Replace("\r\n", "\n");
            var lines = text.Split('\n').ToList();
            int header = lines.FindIndex(l => l.TrimStart().StartsWith(MaskColumn + ";", StringComparison.Ordinal));
            if (header < 0)
            {
                lines = DefaultRules.TrimEnd('\n').Split('\n').ToList();
                header = lines.FindIndex(l => l.StartsWith(MaskColumn + ";", StringComparison.Ordinal));
            }
            string quoted = (scheduleName.IndexOf(';') >= 0 || scheduleName.IndexOf('"') >= 0) ? "\"" + scheduleName.Replace("\"", "\"\"") + "\"" : scheduleName;
            lines = lines.Where((l, i) => i <= header || !l.StartsWith(quoted + ";", StringComparison.Ordinal)
                || VolumeOf(l.Substring(quoted.Length + 1).Split(';')[0].Trim()) != null).ToList();
            string rest = string.Join("\n", lines);
            PositionRule? now = Match(ParseRules(rest, new List<ConfigIssue>()), scheduleName);
            bool current = now != null && now.Number;
            if (current != number) lines.Insert(header + 1, $"{quoted};{(number ? NumberMode : KeepMode)};галка в окне");
            return string.Join("\n", lines).TrimEnd('\n') + "\n";
        }

        /// <summary>
        /// Первое подходящее правило сверху; null — спецификация не упомянута (не трогается). «*» — «все остальные», где бы ни стояла:
        /// новые строки добавляют в конец, и под «*» они молча не работали бы (Пушкарев, 25.12: том нумеровался с 1).
        /// </summary>
        public static PositionRule? Match(IEnumerable<PositionRule> rules, string scheduleName)
        {
            PositionRule? rest = null;
            foreach (PositionRule rule in rules)
            {
                if (rule.Mask == "*") rest ??= rule;
                else if (rule.Matches(scheduleName)) return rule;
            }
            return rest;
        }
    }

    /// <summary>Строка спецификации (как её собирает Revit без ключа позиции) в порядке таблицы.</summary>
    public sealed class PositionRow
    {
        public PositionRow(IReadOnlyList<long> ids, string current)
        {
            Ids = ids;
            Current = current;
        }

        public IReadOnlyList<long> Ids { get; }

        /// <summary>Позиция сейчас: общая у строки или «‹варианты›».</summary>
        public string Current { get; }

        /// <summary>Строка не нумеруется («!Не учитывать», без наименования): номер не занимает, но место (ключ) у неё есть.</summary>
        public bool Skip { get; set; }

        /// <summary>Вложенная деталь со своим номером: остаётся там, куда её ставит сортировка, даже «через точку».</summary>
        public bool OwnNumber { get; set; }

        /// <summary>Блок (шапка системы), под которым стоит строка. Деталь получает подномер только от родителя из того же блока.</summary>
        public string Group { get; set; } = string.Empty;
    }

    /// <summary>Итоговая строка: основная или часть строки деталей одного родителя («номер.N» сразу под ним).</summary>
    public sealed class PositionUnit
    {
        public PositionUnit(int source, List<long> ids, bool skip)
        {
            Source = source;
            Ids = ids;
            Skip = skip;
        }

        /// <summary>Индекс исходной строки.</summary>
        public int Source { get; }

        public List<long> Ids { get; }

        public bool Skip { get; }

        /// <summary>Индекс строки-родителя в итоговом списке; null — основная строка.</summary>
        public int? Parent { get; set; }

        /// <summary>Номер; null — строка без номера.</summary>
        public string? Number { get; set; }

        /// <summary>Ключ сортировки «Р_Ключ позиции»: «0012», деталь — «0012.01». Ставит строку сразу под родителем, какой бы ни была категория.</summary>
        public string Key { get; set; } = string.Empty;
    }

    /// <summary>Номера и ключи строк одной спецификации: 1, 2, 3… по порядку; вложенные детали — «номер родителя.N» сразу под родителем.</summary>
    public static class PositionNumbering
    {
        public const string Variants = "‹варианты›";

        /// <param name="rows">Строки в порядке таблицы (без ключа позиции).</param>
        /// <param name="parentRowOf">Элемент → индекс строки его верхнего родителя в этой спецификации; null — не вложенный или родителя нет.</param>
        /// <param name="subNumbers">true — «через точку» (детали под родителем), false — «по порядку» (детали там, куда их ставит сортировка).</param>
        /// <param name="previous">Последний номер предыдущей спецификации тома; 0 — нумерация с 1.</param>
        public static List<PositionUnit> Layout(IReadOnlyList<PositionRow> rows, Func<long, int?> parentRowOf, bool subNumbers, int previous = 0)
        {
            // Строка деталей: все элементы вложенные, родители — в других не пропускаемых строках того же блока
            var split = new Dictionary<int, List<(int Parent, long Id)>>();
            if (subNumbers)
            {
                for (int r = 0; r < rows.Count; r++)
                {
                    if (rows[r].Skip || rows[r].OwnNumber || rows[r].Ids.Count == 0) continue;
                    var parts = new List<(int, long)>();
                    bool ok = true;
                    foreach (long id in rows[r].Ids)
                    {
                        int? p = parentRowOf(id);
                        if (!(p is int pr) || pr == r || pr < 0 || pr >= rows.Count || rows[pr].Skip
                            || !string.Equals(rows[pr].Group, rows[r].Group, StringComparison.Ordinal))
                        {
                            ok = false;
                            break;
                        }
                        parts.Add((pr, id));
                    }
                    if (ok) split[r] = parts;
                }
                // Родитель сам деталь (цепочка) — такая строка остаётся обычной
                foreach (int r in split.Keys.ToList())
                {
                    if (split[r].Any(x => split.ContainsKey(x.Parent))) split.Remove(r);
                }
            }

            var children = new Dictionary<int, List<PositionUnit>>();
            foreach (KeyValuePair<int, List<(int Parent, long Id)>> pair in split.OrderBy(p => p.Key))
            {
                foreach (IGrouping<int, (int Parent, long Id)> byParent in pair.Value.GroupBy(x => x.Parent))
                {
                    if (!children.TryGetValue(byParent.Key, out List<PositionUnit>? list)) children[byParent.Key] = list = new List<PositionUnit>();
                    list.Add(new PositionUnit(pair.Key, byParent.Select(x => x.Id).ToList(), false));
                }
            }

            var result = new List<PositionUnit>();
            int n = previous;
            int rank = 0;
            for (int r = 0; r < rows.Count; r++)
            {
                if (split.ContainsKey(r)) continue;
                var main = new PositionUnit(r, rows[r].Ids.ToList(), rows[r].Skip);
                rank++;
                main.Key = rank.ToString("D4", CultureInfo.InvariantCulture);
                if (!main.Skip) main.Number = (++n).ToString(CultureInfo.InvariantCulture);
                int mainIndex = result.Count;
                result.Add(main);
                if (!children.TryGetValue(r, out List<PositionUnit>? subs)) continue;
                for (int k = 0; k < subs.Count; k++)
                {
                    PositionUnit sub = subs[k];
                    sub.Parent = mainIndex;
                    sub.Key = main.Key + "." + (k + 1).ToString("D2", CultureInfo.InvariantCulture);
                    sub.Number = main.Number + "." + (k + 1).ToString(CultureInfo.InvariantCulture);
                    result.Add(sub);
                }
            }
            return result;
        }

        /// <summary>Общее значение строки или «‹варианты›» (пусто, если строка пустая у всех).</summary>
        public static string Common(IEnumerable<string> values)
        {
            string? first = null;
            foreach (string v in values)
            {
                string t = (v ?? string.Empty).Trim();
                if (first == null) first = t;
                else if (!string.Equals(first, t, StringComparison.Ordinal)) return Variants;
            }
            return first ?? string.Empty;
        }
    }
}
