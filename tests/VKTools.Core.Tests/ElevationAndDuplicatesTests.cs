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

        // Санузел 0…3 м над ИТП −3,75…−1,1 м: контуры в плане совпадают, у санузла стена на 14 мм ближе (Пушкарев)
        private static (IReadOnlyList<IReadOnlyList<(double X, double Y)>> Loops, double ZMin, double ZMax) Room(double x0, double x1, double z0, double z1) =>
            (new[] { new[] { (x0, 0.0), (x1, 0.0), (x1, 4.0), (x0, 4.0) } }, z0, z1);

        [Theory]
        [InlineData(-0.014, 0.4, 1)]   // за отделкой на 14 мм — санузел, а не ИТП под ним
        [InlineData(1.0, 0.4, 1)]
        [InlineData(-0.2, 0.2, -1)]    // в стене санузла дальше 50 мм — вне помещений, но не ИТП этажом ниже (0.19.4)
        [InlineData(1.0, 0.0, 1)]      // ровно на полу
        [InlineData(1.0, -0.001, 1)]   // на полу с погрешностью модели
        [InlineData(-3.0, 0.2, 0)]     // над ИТП рядом нет помещений 1 этажа — как раньше, под перекрытием
        [InlineData(-5.003, -0.6, 0)]  // под перекрытием у самой стены ИТП
        [InlineData(1.0, -2.0, 0)]
        [InlineData(1.0, -0.6, 0)]     // под перекрытием ИТП
        [InlineData(-9.0, 0.4, -1)]
        public void Прибор_у_стены_остаётся_в_своём_помещении(double x, double z, int expected)
        {
            var rooms = new[] { Room(-5, 5, -3.75, -1.1), Room(0, 5, 0, 3) };
            Assert.Equal(expected, RoomGeometry.Find(rooms, x, 2, z, 0.05, 1.5, 1.0, 1.0));
        }

        [Theory]
        [InlineData(1.0, 0)]      // под перекрытием своего тамбура
        [InlineData(-0.02, -1)]   // у стены прихожей 2 этажа, но под её полом — не «приямок»
        public void Деталь_под_перекрытием_у_стены_не_уходит_этажом_выше(double x, int expected)
        {
            var rooms = new[] { Room(0.5, 5, 0, 3.4), Room(0, 5, 4.8, 7.5) };
            Assert.Equal(expected, RoomGeometry.Find(rooms, x, 2, 3.93, 0.05, 1.5, 1.0, 1.0));
        }

        [Fact]
        public void Под_низким_потолком_рядом_с_высоким_коридором_помещение_то_же()
        {
            // Коридор того же этажа выше потолка кладовой — это не следующий этаж
            var rooms = new[] { Room(0, 2, 0, 2.5), Room(2.2, 4, 0, 4) };
            Assert.Equal(0, RoomGeometry.Find(rooms, 1.9, 2, 3, 0.05, 1.5, 1.0, 1.0));
        }

        [Fact]
        public void В_тонкой_перегородке_берётся_ближнее_помещение()
        {
            var rooms = new[] { Room(0, 2, 0, 3), Room(2.06, 4, 0, 3) };
            Assert.Equal(0, RoomGeometry.Find(rooms, 2.02, 2, 1, 0.05, 1.5, 1.0, 1.0));
            Assert.Equal(1, RoomGeometry.Find(rooms, 2.05, 2, 1, 0.05, 1.5, 1.0, 1.0));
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
        public void Муфты_Ду100_и_Ду65_одного_типа_не_дубли()
        {
            AuditElement a = El(1, 0, parent: 100);
            var b = new AuditElement(2, new[] { "Муфта грувлочная Ду65", "1" })
            {
                Numbers = a.Numbers, Family = a.Family, Type = a.Type, Category = a.Category, Parent = 200, Place = a.Place,
            };
            Assert.Empty(Of(ScheduleAudit.Duplicates, a, b));
        }

        [Fact]
        public void Одно_имя_у_разных_семейств_не_смена_типа()
        {
            AuditElement a = El(1, 0);
            a.Family = "Угольник";
            a.OwnName = a.AdskName = "Угольник 90° 20";
            AuditElement b = El(2, 500, type: "Поворот");
            b.Family = "Поворот с фиксатором";
            b.OwnName = "Угольник 90° 20";
            b.AdskName = "Труба из сшитого полиэтилена";
            Assert.DoesNotContain(Of(ScheduleAudit.Stale, a, b), x => x.Severity == Severity.Warning);
        }

        [Fact]
        public void Галка_заполненную_систему_не_менять_выключена_и_хранится()
        {
            SystemFloorSettings sf = SystemFloorSettings.Default();
            Assert.False(sf.KeepSystem);
            string before = sf.Signature();
            sf.KeepSystem = true;
            Assert.NotEqual(before, sf.Signature());
            Assert.True(sf.Clone().KeepSystem);
            var settings = new SpecProjectSettings();
            sf.StoreTo(settings, false);
            Assert.True(SystemFloorSettings.Parse(settings, new List<ConfigIssue>())!.KeepSystem);
        }

        [Fact]
        public void Заполненный_этаж_не_меняется_только_для_своих_параметров_и_галка_хранится()
        {
            ParamSetKind before = ParamProfile.Active;
            try
            {
                ParamProfile.Active = ParamSetKind.Adsk;
                Assert.False(SystemFloorSettings.Default().KeepFloor);
                ParamProfile.Active = ParamSetKind.Own;
                SystemFloorSettings sf = SystemFloorSettings.Default();
                Assert.True(sf.KeepFloor);
                sf.KeepFloor = false;
                var settings = new SpecProjectSettings();
                sf.StoreTo(settings, false);
                Assert.False(SystemFloorSettings.Parse(settings, new List<ConfigIssue>())!.KeepFloor);
                Assert.False(sf.Clone().KeepFloor);
                // Настройка прежней версии: галки нет — действует умолчание
                settings.Set("sf.flags", "system=1;floor=1");
                Assert.True(SystemFloorSettings.Parse(settings, new List<ConfigIssue>())!.KeepFloor);
            }
            finally
            {
                ParamProfile.Active = before;
            }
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
