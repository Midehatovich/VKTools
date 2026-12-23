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
    /// <summary>0.19.0: зона по реальной отметке, дубли в одной точке, «Р_» от прежнего типоразмера.</summary>
    public class ElevationAndDuplicatesTests
    {
        [Theory]
        [InlineData(-3.2, "Ниже 0,000")]
        [InlineData(-0.05, "Ниже 0,000")]
        [InlineData(-0.005, "Выше 0,000")]   // прибор на полу 0,000, неточность моделирования
        [InlineData(0, "Выше 0,000")]
        [InlineData(24.6, "Выше 0,000")]
        public void Зона_по_отметке(double z, string zone) => Assert.Equal(zone, SystemFloorSettings.Default().ZoneAt(z));

        [Theory]
        [InlineData("0", 0.0)]
        [InlineData("0,000", 0.0)]
        [InlineData("-0,150", -0.15)]
        [InlineData("−1.2", -1.2)]
        [InlineData("+3,300", 3.3)]
        public void Граница_читается_как_пишут_на_чертеже(string text, double expected) =>
            Assert.Equal(expected, SystemFloorSettings.ParseElevation(text)!.Value, 6);

        [Fact]
        public void Граница_не_число_не_читается_а_текст_отметки_читается_обратно()
        {
            Assert.Null(SystemFloorSettings.ParseElevation("ноль"));
            Assert.Null(SystemFloorSettings.ParseElevation(""));
            Assert.Equal("−0,150", SystemFloorSettings.ElevationText(-0.15));
            Assert.Equal("0,000", SystemFloorSettings.ElevationText(0));
            Assert.Equal(-0.15, SystemFloorSettings.ParseElevation(SystemFloorSettings.ElevationText(-0.15))!.Value, 6);
        }

        [Fact]
        public void Зона_по_отметке_сохраняется_с_границей_и_названиями()
        {
            var sf = SystemFloorSettings.Default();
            sf.Zone = ZoneSource.Elevation;
            sf.ZoneLimit = -0.15;
            sf.ZoneBelow = "Подвал";
            sf.ZoneAbove = "Надземная часть";
            Assert.True(sf.WritesZone);
            var settings = new SpecProjectSettings();
            sf.StoreTo(settings, false);
            var issues = new List<ConfigIssue>();
            SystemFloorSettings back = SystemFloorSettings.Parse(settings, issues)!;
            Assert.Empty(issues);
            Assert.Equal(ZoneSource.Elevation, back.Zone);
            Assert.Equal(-0.15, back.ZoneLimit, 6);
            Assert.Equal("Подвал", back.ZoneAt(-3));
            Assert.Equal("Надземная часть", back.ZoneAt(0));
            Assert.Equal(sf.Signature(), back.Signature());
            Assert.Equal(sf.Signature(), sf.Clone().Signature());
        }

        [Fact]
        public void Повреждённая_зона_по_отметке_даёт_ошибку()
        {
            var sf = SystemFloorSettings.Default();
            sf.Zone = ZoneSource.Elevation;
            var settings = new SpecProjectSettings();
            sf.StoreTo(settings, false);
            settings.Values["sf.zone"] = "elevation\tx\tа\tб";
            var issues = new List<ConfigIssue>();
            SystemFloorSettings.Parse(settings, issues);
            Assert.Contains(issues, i => i.Message.Contains("отметке"));
        }

        private static AuditSchedule Schedule(params AuditElement[] elements)
        {
            var s = new AuditSchedule(1, "ВК1 ниже 0,000", new List<AuditField>
            {
                new AuditField("Наименование", AuditRole.Name) { Sort = true },
                new AuditField("Кол.", AuditRole.Quantity) { Totals = true },
            });
            s.Elements.AddRange(elements);
            return s;
        }

        private static AuditElement El(long id, double x, double qty = 1, long parent = 0, string type = "DN100") =>
            new AuditElement(id, new[] { "Хомут " + type, "1" })
            {
                Numbers = new[] { double.NaN, qty },
                Family = "Хомут SML",
                Type = type,
                Category = "Соединительные детали трубопроводов",
                Parent = parent,
                Place = new[] { x, 0, 0, x + 50, 50, 50 },
            };

        private static List<CheckFinding> Of(string check, params AuditElement[] elements) =>
            ScheduleAudit.Run(new[] { Schedule(elements) }).Where(f => f.Check == check).ToList();

        [Fact]
        public void Хомут_у_обеих_деталей_стыка_дубль_соседний_стык_нет()
        {
            CheckFinding f = Assert.Single(Of(ScheduleAudit.Duplicates, El(1, 0, parent: 100), El(2, 3, parent: 200), El(3, 500, parent: 200)));
            Assert.Equal(new long[] { 2 }, f.RelatedElementIds);
            Assert.Contains("галкой", f.Action);
        }

        [Fact]
        public void Не_дубли_другой_тип_количество_0_и_детали_одного_родителя()
        {
            Assert.Empty(Of(ScheduleAudit.Duplicates, El(1, 0), El(2, 0, type: "DN50")));
            Assert.Empty(Of(ScheduleAudit.Duplicates, El(1, 0), El(2, 0, qty: 0)));
            Assert.Empty(Of(ScheduleAudit.Duplicates, El(1, 0, parent: 9), El(2, 0, parent: 9)));
        }

        [Fact]
        public void Элемент_в_двух_спецификациях_сам_себе_не_дубль()
        {
            AuditElement e = El(1, 0);
            Assert.DoesNotContain(ScheduleAudit.Run(new[] { Schedule(e), Schedule(e) }), f => f.Check == ScheduleAudit.Duplicates);
        }

        [Fact]
        public void Имя_от_прежнего_типа_подозрительно_ручная_правка_нет()
        {
            AuditElement old = El(1, 0, type: "DN150");
            old.OwnName = old.AdskName = "Труба SML DN150";
            AuditElement changed = El(2, 500);
            changed.OwnName = "Труба SML DN150";
            changed.AdskName = "Труба SML DN100";
            AuditElement edited = El(3, 900);
            edited.OwnName = "Труба чугунная SML DN100";
            edited.AdskName = "Труба SML DN100";
            List<CheckFinding> found = Of(ScheduleAudit.Stale, old, changed, edited);
            CheckFinding f = Assert.Single(found, x => x.Severity == Severity.Warning);
            Assert.Equal(new long[] { 2 }, f.RelatedElementIds);
            Assert.Contains("2 эл.", Assert.Single(found, x => x.Severity == Severity.Info).Message);
        }
    }
}
