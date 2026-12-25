using System;
using System.Collections.Generic;
using System.Linq;
using VKTools.Core.Checks;
using VKTools.Core.Config;
using VKTools.Core.Schedules;
using VKTools.Core.Spec;
using Xunit;

namespace VKTools.Core.Tests
{
    /// <summary>0.18.0: сквозная нумерация по тому, заполнение граф, шрифт по эталону и профиль объекта (КрМа3, Пушкарев, Можайский Вал).</summary>
    public class VolumeProfileTests
    {
        private static readonly string[] Schedules =
        {
            "ВК1 выше отм. 0,000", "ВК1 ниже отм. 0,000", "ВК2 выше отм. 0,000", "ВК2 ниже отм. 0,000", "Насосная",
        };

        private static List<PositionRule> Rules(string body)
        {
            var issues = new List<ConfigIssue>();
            List<PositionRule> rules = PositionSettings.ParseRules("Спецификация;Нумерация;Примечание\n" + body, issues);
            Assert.Empty(issues);
            return rules;
        }

        [Fact]
        public void Том_одной_маской_сначала_ниже_потом_выше_и_каждый_том_отдельно()
        {
            List<PositionRule> rules = Rules("*ВК1*;том ВК1;\n*ВК2*;Том вк2;\n*;с 1;\n");
            Assert.Equal(new[] { "ВК1 ниже отм. 0,000", "ВК1 выше отм. 0,000" }, PositionSettings.VolumeOrder(rules, Schedules, "ВК1"));
            Assert.Equal(new[] { "ВК2 ниже отм. 0,000", "ВК2 выше отм. 0,000" }, PositionSettings.VolumeOrder(rules, Schedules, "ВК2"));
            Assert.Equal(string.Empty, PositionSettings.Match(rules, "Насосная")!.Volume);
            Assert.True(PositionSettings.Match(rules, "Насосная")!.Number);
        }

        [Fact]
        public void Строки_под_звёздочкой_работают()
        {
            List<PositionRule> rules = Rules("*;с 1;\n*ВК1*;том ВК1;\n*ВК2*;том ВК2;\n");
            Assert.Equal(new[] { "ВК1 ниже отм. 0,000", "ВК1 выше отм. 0,000" }, PositionSettings.VolumeOrder(rules, Schedules, "ВК1"));
            Assert.Equal("ВК2", PositionSettings.Match(rules, "ВК2 выше отм. 0,000")!.Volume);
            Assert.Equal("*", PositionSettings.Match(rules, "Насосная")!.Mask);
        }

        [Fact]
        public void Порядок_в_томе_задают_строки_таблицы()
        {
            List<PositionRule> rules = Rules("Насосная;том ВК1;\n*ВК1 выше*;том ВК1;\n*ВК1 ниже*;том ВК1;\n");
            Assert.Equal(new[] { "Насосная", "ВК1 выше отм. 0,000", "ВК1 ниже отм. 0,000" }, PositionSettings.VolumeOrder(rules, Schedules, "вк1"));
        }

        [Fact]
        public void Вторая_спецификация_тома_продолжает_номера_и_подномера()
        {
            var rows = new[] { new PositionRow(new long[] { 1 }, ""), new PositionRow(new long[] { 2 }, ""), new PositionRow(new long[] { 3 }, "") };
            List<PositionUnit> units = PositionNumbering.Layout(rows, id => id == 3 ? 0 : (int?)null, true, 662);
            Assert.Equal(new[] { "663", "663.1", "664" }, units.Select(u => u.Number));
            // Ключ сортировки — внутри своей спецификации
            Assert.Equal(new[] { "0001", "0001.01", "0002" }, units.Select(u => u.Key));
        }

        [Theory]
        [InlineData("том")]
        [InlineData("томВК1")]
        public void Том_без_имени_ошибка(string mode)
        {
            var issues = new List<ConfigIssue>();
            PositionSettings.ParseRules("Спецификация;Нумерация\n*;" + mode + "\n", issues);
            Assert.Contains(issues, i => i.Severity == Severity.Error);
        }

        [Fact]
        public void Снятая_и_возвращённая_галка_не_теряет_том()
        {
            const string rules = "Спецификация;Нумерация;Примечание\nНасосная;том ВК1;\n*;с 1;\n";
            string off = PositionSettings.Toggle(rules, "Насосная", false);
            Assert.False(PositionSettings.Match(PositionSettings.ParseRules(off, new List<ConfigIssue>()), "Насосная")!.Number);
            string on = PositionSettings.Toggle(off, "Насосная", true);
            Assert.Equal("ВК1", PositionSettings.Match(PositionSettings.ParseRules(on, new List<ConfigIssue>()), "Насосная")!.Volume);
        }

        [Fact]
        public void Деталь_со_своим_номером_не_уходит_под_родителя()
        {
            // Пушкарев: крепёж адаптера — 82.1, направляющая отвода — своя позиция; у направляющей два родителя, строка не делится
            var ps = new PositionSettings { OwnNumberDetails = "Направляющая; Хомут червячный*" };
            Assert.True(ps.HasOwnNumber("Направляющая 45° 25"));
            Assert.True(ps.HasOwnNumber("Хомут червячный DN50"));
            Assert.False(ps.HasOwnNumber("Шпилька М16"));
            Assert.True(new PositionSettings { OwnNumberDetails = "Направляющая; Хомут червячный." }.HasOwnNumber("Хомут червячный DN50"));
            Assert.False(new PositionSettings().HasOwnNumber("Шпилька М16"));
            Assert.Equal(new[] { "Хамут" }, new PositionSettings { OwnNumberDetails = "Направляющая; Хамут." }.UnusedOwnMasks(new[] { "Направляющая 45° 25", "Хомут червячный DN50" }));
            var rows = new[]
            {
                new PositionRow(new long[] { 1 }, ""), new PositionRow(new long[] { 2 }, ""),
                new PositionRow(new long[] { 3, 4 }, "") { OwnNumber = true }, new PositionRow(new long[] { 5 }, ""),
            };
            List<PositionUnit> units = PositionNumbering.Layout(rows, id => id == 3 ? 0 : id == 4 || id == 5 ? 1 : (int?)null, true);
            Assert.Equal(new[] { "1", "2", "2.1", "3" }, units.Select(u => u.Number));
            Assert.Equal(new long[] { 3, 4 }, units[3].Ids);
            var settings = new SpecProjectSettings();
            ps.StoreTo(settings, false);
            Assert.Equal(ps.OwnNumberDetails, PositionSettings.Parse(settings, new List<ConfigIssue>())!.OwnNumberDetails);
        }

        [Fact]
        public void Числа_внутри_наименования_сортируются_как_в_Revit()
        {
            string[] sorted = { "2", "10", "Отвод 45° DN50", "Отвод 45° DN100", "Отвод 90° DN50", "Труба ø40x3,5", "Труба ø100x3,5" };
            Assert.Equal(sorted, sorted.Reverse().OrderBy(s => s, ScheduleAudit.Natural));
        }

        private static AuditSchedule Audit(string name, string volume, params string[] positions)
        {
            var s = new AuditSchedule(name.GetHashCode(), name, new[] { new AuditField("Поз.", AuditRole.Position), new AuditField("Имя", AuditRole.Name) { Sort = true } }) { Volume = volume };
            for (int i = 0; i < positions.Length; i++) s.Elements.Add(new AuditElement(name.GetHashCode() + 1000L * (i + 1), new[] { positions[i], name + i }) { Numbers = new[] { double.NaN, double.NaN } });
            return s;
        }

        private static List<CheckFinding> Numbering(params AuditSchedule[] schedules) => ScheduleAudit.Run(schedules).Where(f => f.Check == ScheduleAudit.Numbering).ToList();

        [Fact]
        public void Проверка_сквозной_тома_не_считает_начало_дырой_а_наезд_и_разрыв_находит()
        {
            Assert.Empty(Numbering(Audit("ниже", "ВК1", "1", "2"), Audit("выше", "ВК1", "3", "4")));
            Assert.Contains("нет 2 номеров", Assert.Single(Numbering(Audit("выше", "", "3", "4"))).Message);
            Assert.Contains("начинается с 2", Assert.Single(Numbering(Audit("ниже", "ВК1", "1", "2"), Audit("выше", "ВК1", "2", "3"))).Message);
            Assert.Contains("начинается с 5", Assert.Single(Numbering(Audit("ниже", "ВК1", "1", "2"), Audit("выше", "ВК1", "5", "6"))).Message);
        }

        [Fact]
        public void Сквозная_без_тома_в_настройках_не_дыра_а_справка()
        {
            CheckFinding f = Assert.Single(Numbering(Audit("выше", "", "3", "4"), Audit("ниже", "", "1", "2")));
            Assert.Equal(Severity.Info, f.Severity);
            Assert.Contains("продолжают «ниже»", f.Message);
            // Дыра внутри диапазона остаётся замечанием
            Assert.Contains(Numbering(Audit("выше", "", "3", "5"), Audit("ниже", "", "1", "2")), x => x.Severity == Severity.Warning && x.Message.Contains("нет 1 номеров"));
        }

        private static VendorSettings Fill() => new VendorSettings { FillEmpty = true, FixUnits = true, CleanMakers = true };

        private static VendorRule Rule(string mark = "", string code = "", string maker = "", string unit = "", string note = "") => new VendorRule("*", mark, code, maker, 1, unit, note);

        [Fact]
        public void Пустые_графы_заполняются_после_правил()
        {
            VendorSettings vd = Fill();
            Assert.Equal("ГОСТ 3262-75", vd.Decide(ParamRole.Mark, Rule(mark: "ГОСТ 3262-75"), "", out _));
            Assert.Equal("-", vd.Decide(ParamRole.Code, Rule(mark: "ГОСТ 3262-75"), "", out _));
            Assert.Equal("Россия", vd.Decide(ParamRole.Maker, null, "", out _));
            Assert.Equal("или аналог", vd.Decide(ParamRole.Note, null, "", out _));
            Assert.Equal("по дизайн-проекту", vd.Decide(ParamRole.Note, Rule(note: "по дизайн-проекту"), "или аналог", out _));
            Assert.Equal(string.Empty, vd.Decide(ParamRole.Unit, null, "", out _));
        }

        [Fact]
        public void Заполнитель_не_мешает_правилу_а_ручное_значение_остаётся()
        {
            VendorSettings vd = Fill();
            Assert.Equal("Ридан", vd.Decide(ParamRole.Maker, Rule(maker: "Ридан"), "Россия", out bool kept));
            Assert.False(kept);
            Assert.Equal("Wilo", vd.Decide(ParamRole.Maker, Rule(maker: "Ридан"), "Wilo", out kept));
            Assert.True(kept);
            Assert.Equal("-", vd.Decide(ParamRole.Code, Rule(code: VendorSettings.ClearToken), "лишний", out _));
        }

        [Fact]
        public void Исключение_и_выключенные_галки_ничего_не_меняют()
        {
            Assert.Equal("ООО «Ридан»", Fill().Decide(ParamRole.Maker, Rule(), "ООО «Ридан»", out _));
            Assert.Equal(string.Empty, Fill().Decide(ParamRole.Code, Rule(), "", out _));
            VendorSettings off = VendorSettings.Default();
            Assert.Equal(string.Empty, off.Decide(ParamRole.Maker, null, "", out _));
            Assert.Equal("пог.м", off.Decide(ParamRole.Unit, null, "пог.м", out _));
        }

        [Theory]
        [InlineData("пог.м", "м")]
        [InlineData("м.", "м")]
        [InlineData("м.п.", "м")]
        [InlineData("шт", "шт.")]
        [InlineData("Шт.", "шт.")]
        [InlineData("компл", "компл.")]
        [InlineData("кг.", "кг")]
        [InlineData("м2", "м2")]
        [InlineData("м²", "м²")]
        [InlineData("л", "л")]
        [InlineData("", "")]
        public void Единицы(string from, string to) => Assert.Equal(to, VendorText.Unit(from));

        [Theory]
        [InlineData("ООО «Ридан»", "Ридан")]
        [InlineData("ООО Ридан", "Ридан")]
        [InlineData("WILO GmbH, Германия", "WILO")]
        [InlineData("Uponor (Финляндия)", "Uponor")]
        [InlineData("ООО «ЛТК «Свободный сокол»»", "ЛТК «Свободный сокол»")]
        [InlineData("ЛТК «Свободный сокол»", "ЛТК «Свободный сокол»")]
        [InlineData("«Альтеза» и «Хилти»", "«Альтеза» и «Хилти»")]
        [InlineData("Россия", "Россия")]
        [InlineData("АОК", "АОК")]
        [InlineData("K-FLEX", "K-FLEX")]
        [InlineData("ООО", "ООО")]
        [InlineData("-", "-")]
        public void Бренд(string from, string to) => Assert.Equal(to, VendorText.Brand(from));

        [Fact]
        public void Таблица_прежней_версии_без_новых_колонок_читается_без_замечаний()
        {
            var issues = new List<ConfigIssue>();
            VendorRule rule = Assert.Single(VendorSettings.ParseRules("Маска наименования;Марка;Код изделия;Завод-изготовитель;Примечание\n*;-;;Россия;для себя\n", issues));
            Assert.Empty(issues);
            Assert.Equal(string.Empty, rule.Note);
        }

        [Fact]
        public void Заполнители_сохраняются_в_модели()
        {
            VendorSettings vd = Fill();
            vd.EmptyMark = string.Empty;
            vd.EmptyCode = "–";
            var settings = new SpecProjectSettings();
            vd.StoreTo(settings, false);
            VendorSettings back = VendorSettings.Parse(settings, new List<ConfigIssue>())!;
            Assert.True(back.FillEmpty && back.FixUnits && back.CleanMakers && !back.Overwrite);
            Assert.Equal(string.Empty, back.EmptyMark);
            Assert.Equal("–", back.EmptyCode);
            Assert.Equal("Россия", back.EmptyMaker);
        }

        [Fact]
        public void Шрифт_по_эталону_выбирается_раньше_похожих()
        {
            var types = new[]
            {
                new TextTypeInfo("Arial", 2.5, 1), new TextTypeInfo("ISOCPEUR", 2.5, 0.88), new TextTypeInfo("GOST Common", 2.5, 1),
                new TextTypeInfo("GOST Common", 2.5, 0.88), new TextTypeInfo("GOST type A", 3.5, 1),
            };
            Assert.Equal(3, ScheduleTextStyle.Pick(types, ScheduleTextStyle.BodyMm, ScheduleTextStyle.BodyWidth));
            Assert.Equal(1, ScheduleTextStyle.Pick(new[] { new TextTypeInfo("GOST Common", 2.5, 1), new TextTypeInfo("GOST Common", 2.5, 0.9) }, 2.5, 0.88));
            Assert.Equal(4, ScheduleTextStyle.Pick(types, ScheduleTextStyle.HeaderMm, null));
            Assert.Equal(-1, ScheduleTextStyle.Pick(types.Take(1).ToList(), 2.5, null));
        }

        private static SpecProjectSettings Model()
        {
            var s = new SpecProjectSettings();
            s.Set("params.set", "own");
            s.Set("vd.flags", "ow=0;fill=1");
            s.Set("vd.rules", "#schema=1\r\nМаска наименования;Марка\r\n\"Труба; <SML> & \"\"Ду\"\"\";DIN EN 877\r\n");
            s.Set("names.aliases", "Отвод  90°\tОтвод 90°\n");
            s.Set("vd.savedBy", "Иванов");
            s.Set("vd.savedAt", "01.12.2026 10:00");
            s.Set("calc.schedules", "ВК1 ниже");
            s.Set("prep.skip", "Calc");
            return s;
        }

        [Fact]
        public void Профиль_туда_и_обратно_без_имён_и_галок_модели()
        {
            string text = ProjectProfile.Save(Model(), "Маяк & Ко", "0.18.0", new DateTime(2026, 12, 23));
            Assert.DoesNotContain("Иванов", text);
            SpecProjectSettings? back = ProjectProfile.Load("\uFEFF" + text.Replace("\n", "\r\n"), out string source, out string? error);
            Assert.Null(error);
            Assert.Contains("Маяк & Ко", source);
            Assert.Equal(Model().Get("vd.rules")!.Replace("\r\n", "\n"), back!.Get("vd.rules"));
            Assert.Equal("Отвод  90°\tОтвод 90°\n", back.Get("names.aliases"));
            Assert.Null(back.Get("calc.schedules"));
            Assert.Equal(new[] { "names.aliases", "params.set", "prep.skip", "vd.flags", "vd.rules" }, back.Values.Keys.OrderBy(k => k, StringComparer.Ordinal));
        }

        [Fact]
        public void Загрузка_заменяет_целиком_но_оставляет_галки_этой_модели()
        {
            SpecProjectSettings profile = ProjectProfile.Load(ProjectProfile.Save(Model(), "А", "0.18.0", DateTime.Now), out _, out _)!;
            var current = new SpecProjectSettings();
            current.Set("calc.schedules", "ВК2 ниже");
            current.Set("pos.rules", "старое");
            SpecProjectSettings next = ProjectProfile.Apply(current, profile, "Петров", new DateTime(2026, 12, 23, 9, 0, 0));
            Assert.Equal("ВК2 ниже", next.Get("calc.schedules"));
            Assert.Null(next.Get("pos.rules"));
            Assert.Equal("own", next.Get("params.set"));
            Assert.Equal("Петров", next.Get("vd.savedBy"));
            Assert.Contains("Марки и поставщики", ProjectProfile.Describe(next));
        }

        [Theory]
        [InlineData("не xml")]
        [InlineData("<other/>")]
        [InlineData("<vktools-profile format=\"99\" plugin=\"9.0\"><setting key=\"a\">1</setting></vktools-profile>")]
        [InlineData("<vktools-profile format=\"1\"/>")]
        public void Чужой_или_новый_файл_не_загружается(string text)
        {
            Assert.Null(ProjectProfile.Load(text, out _, out string? error));
            Assert.NotNull(error);
        }
    }
}
