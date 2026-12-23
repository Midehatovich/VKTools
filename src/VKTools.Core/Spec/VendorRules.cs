using System;
using System.Collections.Generic;
using System.Linq;
using VKTools.Core.Checks;
using VKTools.Core.Config;
using VKTools.Core.Text;

namespace VKTools.Core.Spec
{
    /// <summary>Строка таблицы «Марки и поставщики»: маска наименования → марка, код изделия, завод, единица, примечание. Пустая графа — не трогать.</summary>
    public sealed class VendorRule
    {
        public VendorRule(string mask, string mark, string code, string maker, int line, string unit = "", string note = "")
        {
            Mask = mask;
            Mark = mark;
            Code = code;
            Maker = maker;
            Line = line;
            Unit = unit;
            Note = note;
        }

        /// <summary>Маска наименования элемента или «Семейство : Тип».</summary>
        public string Mask { get; }

        public string Mark { get; }

        public string Code { get; }

        public string Maker { get; }

        public string Unit { get; }

        /// <summary>Примечание, которое пишется в спецификацию (колонка «Примечание» таблицы — для себя, она не пишется).</summary>
        public string Note { get; }

        public int Line { get; }

        /// <summary>Строка без значений — исключение: элемент не трогается совсем.</summary>
        public bool IsException => VendorSettings.Roles.All(r => Value(r).Length == 0);

        public bool Matches(string name, string familyType) => MaskText.Matches(Mask, name, familyType);

        /// <summary>Значение графы для роли; пусто — графа правилом не задана.</summary>
        public string Value(ParamRole role) => role switch
        {
            ParamRole.Mark => Mark,
            ParamRole.Code => Code,
            ParamRole.Maker => Maker,
            ParamRole.Unit => Unit,
            ParamRole.Note => Note,
            _ => string.Empty,
        };
    }

    /// <summary>
    /// «Марки и поставщики» (0.15.0, объект «Пушкарев»): марка, код изделия и завод-изготовитель по маске наименования, таблица хранится
    /// в модели (ключи vd.*). Наименования не меняются (решение 2026-11-17: в отделе свои семейства). По умолчанию заполняются только пустые
    /// значения: марка из семейства (ADSK_) и ручная правка инженера не перетираются.
    /// </summary>
    public sealed class VendorSettings
    {
        public const string MaskColumn = "Маска наименования";
        public const string MarkColumn = "Марка";
        public const string CodeColumn = "Код изделия";
        public const string MakerColumn = "Завод-изготовитель";
        public const string UnitColumn = "Единица";
        public const string SpecNoteColumn = "Примечание в СО";
        public const string NoteColumn = "Примечание";

        public static readonly IReadOnlyList<string> Columns = new[] { MaskColumn, MarkColumn, CodeColumn, MakerColumn, UnitColumn, SpecNoteColumn, NoteColumn };

        /// <summary>Колонки 0.18.0: в файлах и таблицах прежних версий их нет — это не ошибка.</summary>
        public static readonly IReadOnlyList<string> OptionalColumns = new[] { UnitColumn, SpecNoteColumn };

        public static readonly IReadOnlyList<ParamRole> Roles = new[] { ParamRole.Mark, ParamRole.Code, ParamRole.Maker, ParamRole.Unit, ParamRole.Note };

        /// <summary>Встроенная таблица пустая: поставщики у каждого объекта свои (вендор-лист), правила — импортом CSV или вручную.</summary>
        public const string DefaultRules =
            "#schema=1\n"
            + "Маска наименования;Марка;Код изделия;Завод-изготовитель;Единица;Примечание в СО;Примечание\n";

        /// <summary>Значение графы «очистить» (например, лишний код изделия из семейства): пишется пустое, даже без «Перезаписывать».</summary>
        public const string ClearToken = "<пусто>";

        public static bool IsClear(string value) => string.Equals((value ?? string.Empty).Trim(), ClearToken, StringComparison.OrdinalIgnoreCase);

        private const string FlagsKey = "vd.flags";
        private const string NameKey = "vd.nameParam";
        private const string RulesKey = "vd.rules";
        private const string EmptyKey = "vd.empty";

        public const string DefaultEmptyMark = "-";
        public const string DefaultEmptyCode = "-";
        public const string DefaultEmptyMaker = "Россия";
        public const string DefaultEmptyNote = "или аналог";

        /// <summary>
        /// Заполнять графы, которые остались пустыми после правил (решения по Пушкареву и Можайскому Валу: код «-», завод «Россия»,
        /// примечание «или аналог»). По умолчанию выключено: на объекте, где пустая графа — сигнал «не заполнено», её видно.
        /// </summary>
        public bool FillEmpty { get; set; }

        public string EmptyMark { get; set; } = DefaultEmptyMark;

        public string EmptyCode { get; set; } = DefaultEmptyCode;

        public string EmptyMaker { get; set; } = DefaultEmptyMaker;

        public string EmptyNote { get; set; } = DefaultEmptyNote;

        /// <summary>Приводить единицы к одному написанию («пог.м» → «м», «шт» → «шт.»).</summary>
        public bool FixUnits { get; set; }

        /// <summary>Завод — только бренд, без ООО/GmbH и страны (решение 2026-12-22).</summary>
        public bool CleanMakers { get; set; }

        /// <summary>Перезаписывать заполненные значения (по умолчанию — только пустые).</summary>
        public bool Overwrite { get; set; }

        /// <summary>Параметр, по которому ищется маска (обычно наименование).</summary>
        public ParamKey? NameParam { get; set; }

        public string Rules { get; set; } = DefaultRules;

        public static VendorSettings Default() => new VendorSettings { NameParam = ParamProfile.TargetKey(ParamRole.Name) };

        public VendorSettings Clone() => (VendorSettings)MemberwiseClone();

        private string Flags() => $"ow={(Overwrite ? 1 : 0)};fill={(FillEmpty ? 1 : 0)};unit={(FixUnits ? 1 : 0)};brand={(CleanMakers ? 1 : 0)}";

        private string Empties() => string.Join("\t", new[] { EmptyMark, EmptyCode, EmptyMaker, EmptyNote }.Select(v => (v ?? string.Empty).Replace('\t', ' ').Trim()));

        /// <summary>Чем заполнять пустую графу роли; пусто — не заполнять (единицу плагин не угадывает).</summary>
        public string EmptyValue(ParamRole role) => !FillEmpty ? string.Empty : (role switch
        {
            ParamRole.Mark => EmptyMark,
            ParamRole.Code => EmptyCode,
            ParamRole.Maker => EmptyMaker,
            ParamRole.Note => EmptyNote,
            _ => string.Empty,
        }).Trim();

        public string Signature() => $"{Flags()}|{Empties()}|{NameParam?.Id}|" + InsulationSettings.Normalize(Rules);

        public void StoreTo(SpecProjectSettings settings, bool isDefault)
        {
            if (isDefault)
            {
                foreach (string key in new[] { FlagsKey, NameKey, RulesKey, EmptyKey }) settings.Set(key, null);
                return;
            }
            settings.Set(FlagsKey, Flags());
            settings.Set(EmptyKey, Empties() == Default().Empties() ? null : Empties());
            settings.Set(NameKey, NameParam == null ? string.Empty : NameParam.Id + ";" + NameParam.Name);
            settings.Set(RulesKey, InsulationSettings.Normalize(Rules) == InsulationSettings.Normalize(DefaultRules) ? null : Rules);
        }

        public static bool IsStored(SpecProjectSettings settings) => settings.Get(FlagsKey) != null;

        public static VendorSettings? Parse(SpecProjectSettings settings, List<ConfigIssue> issues)
        {
            VendorSettings result = Default();
            var flags = new HashSet<string>((settings.Get(FlagsKey) ?? string.Empty).Split(';').Select(p => p.Trim()), StringComparer.Ordinal);
            result.Overwrite = flags.Contains("ow=1");
            result.FillEmpty = flags.Contains("fill=1");
            result.FixUnits = flags.Contains("unit=1");
            result.CleanMakers = flags.Contains("brand=1");
            string[]? empties = settings.Get(EmptyKey)?.Split('\t');
            if (empties != null && empties.Length == 4)
            {
                result.EmptyMark = empties[0];
                result.EmptyCode = empties[1];
                result.EmptyMaker = empties[2];
                result.EmptyNote = empties[3];
            }
            bool ok = true;
            string? name = settings.Get(NameKey);
            if (name != null) result.NameParam = StoredKey.Parse(name, "настройка проекта: марки и поставщики", "параметр наименования", issues, ref ok);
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

        /// <summary>Разбор таблицы «Правила». Ошибки — с номером строки. Строка без значений — исключение (элемент не трогается).</summary>
        public static List<VendorRule> ParseRules(string text, List<ConfigIssue> issues)
        {
            const string file = "таблица «Марки и поставщики»";
            var result = new List<VendorRule>();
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
            if (!table.HasColumn(MaskColumn))
            {
                issues.Add(new ConfigIssue(Severity.Error, file, null, $"нет колонки «{MaskColumn}»"));
                return result;
            }
            foreach (string column in new[] { MarkColumn, CodeColumn, MakerColumn })
            {
                if (!table.HasColumn(column)) issues.Add(new ConfigIssue(Severity.Warning, file, null, $"нет колонки «{column}» — эта графа не заполняется"));
            }
            foreach (CsvRow row in table.Rows)
            {
                string mask = row.Get(MaskColumn).Trim();
                if (mask.Length == 0)
                {
                    issues.Add(new ConfigIssue(Severity.Error, file, row.LineNumber, "пустая «Маска наименования» (для всех — «*»)"));
                    continue;
                }
                string Cell(string column) => table.HasColumn(column) ? row.Get(column).Trim() : string.Empty;
                result.Add(new VendorRule(mask, Cell(MarkColumn), Cell(CodeColumn), Cell(MakerColumn), row.LineNumber, Cell(UnitColumn), Cell(SpecNoteColumn)));
            }
            return result;
        }

        /// <summary>Первое подходящее правило сверху.</summary>
        public static VendorRule? Match(IEnumerable<VendorRule> rules, string name, string familyType) =>
            rules.FirstOrDefault(r => r.Matches(name, familyType));

        /// <summary>
        /// Каким должно стать значение графы. Порядок: правило таблицы → заполнитель пустой графы → единое написание (единица, бренд).
        /// Заполнитель («-», «Россия», «или аналог») считается пустым местом: правило, добавленное позже, его заменит без «Перезаписывать».
        /// </summary>
        /// <param name="current">Значение сейчас (без пробелов по краям).</param>
        /// <param name="kept">true — правило есть, но графа уже заполнена и оставлена как есть.</param>
        public string Decide(ParamRole role, VendorRule? rule, string current, out bool kept)
        {
            kept = false;
            if (rule != null && rule.IsException) return current;
            string empty = EmptyValue(role);
            string wanted = rule?.Value(role) ?? string.Empty;
            string result = current;
            if (IsClear(wanted)) result = string.Empty;
            else if (wanted.Length > 0)
            {
                bool free = current.Length == 0 || (empty.Length > 0 && string.Equals(current, empty, StringComparison.Ordinal));
                if (free || Overwrite) result = wanted;
                else kept = !string.Equals(current, wanted, StringComparison.Ordinal);
            }
            if (result.Length == 0) result = empty;
            if (role == ParamRole.Unit && FixUnits) result = VendorText.Unit(result);
            if (role == ParamRole.Maker && CleanMakers) result = VendorText.Brand(result);
            return result;
        }
    }
}
