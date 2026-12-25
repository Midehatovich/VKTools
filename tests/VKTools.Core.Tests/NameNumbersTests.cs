using System;
using System.Collections.Generic;
using System.Linq;
using VKTools.Core.Checks;
using VKTools.Core.Schedules;
using Xunit;

namespace VKTools.Core.Tests
{
    /// <summary>0.19.4: угол, Ду и ГОСТ в наименованиях, новые детали вне спецификаций. Пары — с Пушкарева.</summary>
    public class NameNumbersTests
    {
        [Theory]
        [InlineData("Соединитель-хомут с блокирующей затяжкой Rapid DN100", "Соединитель-хомут с блокирующей затяжкой Rapid DN50", "Ду")]
        [InlineData("Хомут усиливающий Kombi Kralle DN150", "Хомут усиливающий Kombi Kralle DN100", "Ду")]
        [InlineData("Тройник чугунный безраструбный 45° DN100 x 100", "Тройник чугунный безраструбный 90° DN100 x 100", "угол")]
        [InlineData("Тройник 87.5° DN110х50", "Тройник 45° DN110х50", "угол")]
        [InlineData("Угольник 90° из ПП, 20", "Угольник 45° из ПП, 20", "угол")]
        [InlineData("Отвод 60° Ду65", "Отвод 55° Ду80", "угол и Ду")]
        [InlineData("Тройник DN100x50", "Тройник DN100x100", "Ду")]
        // Не расхождения
        [InlineData("Пресс-фитинг отвод DN25 90°", "Труба из сшитого полиэтилена ø25x3.5", "")]
        [InlineData("Отвод чугунный 90° DN50", "Отвод чугунный 90° из двух колен по 45° DN50", "")]
        [InlineData("Переход с чугунной безраструбной трубы DN100 на пластиковую DN110", "Переход чугун-пластик DN100х110", "")]
        [InlineData("Фильтр NEPTUN Ду40, кран Ду15", "Фильтр NEPTUN Dу40, кран Dy15", "")]
        [InlineData("Патрубок ПФГ Ду 100 DN 100", "Патрубок ПФГ Ду 150 DN 100", "")]
        [InlineData("Отвод 87,5° DN50", "Отвод 87.5° Ду50", "")]
        [InlineData("Переход DN50x100", "Переход DN100x50", "")]
        [InlineData("", "Отвод 45° DN50", "")]
        public void Угол_и_Ду(string own, string adsk, string expected) => Assert.Equal(expected, NameNumbers.Conflict(own, adsk));

        [Theory]
        [InlineData("ADSK_ЧугунРезьба_Тройник_ГОСТ8948-9-75", "8948,8949")]
        [InlineData("ГОСТ 8949-75*", "8949")]
        [InlineData("ADSK_Отвод_ГОСТ17375-2001", "17375")]
        [InlineData("ГОСТ 8948-75", "8948")]
        [InlineData("ГОСТ Р 52134-2013", "52134")]
        [InlineData("DIN EN 877", "")]
        public void Номер_ГОСТ(string text, string expected) => Assert.Equal(expected, string.Join(",", NameNumbers.Standards(text)));

        [Theory]
        [InlineData("К4.1 10", "К4.1")]
        [InlineData("К1 2", "К1")]
        [InlineData("В1", "В1")]
        [InlineData("К1 2,К1 3", "К1")]
        [InlineData("К1.1 2,Т3.1,В1.1 54", "В1.1, К1.1, Т3.1")]
        [InlineData("В1.1 54,Т3.1,К1.1 2", "В1.1, К1.1, Т3.1")]
        public void Система_из_имени(string name, string expected) => Assert.Equal(expected, ScheduleAudit.SystemOfName(name));

        private static AuditElement El(long id, string family, string own, string adsk, string mark = "") =>
            new AuditElement(id, new[] { own, mark }) { Family = family, Type = "Т", Category = "Соединительные детали", OwnName = own, AdskName = adsk, OwnRead = true };

        private static List<CheckFinding> Run(AuditElement[] inside, params AuditElement[] outside)
        {
            var s = new AuditSchedule(1, "ВК2", new List<AuditField> { new AuditField("Наименование", AuditRole.Name) { Sort = true }, new AuditField("Марка", AuditRole.Mark) });
            s.Elements.AddRange(inside);
            return ScheduleAudit.Run(new[] { s }, outside);
        }

        [Fact]
        public void Отвод_45_под_именем_90_находится_один_раз()
        {
            // Второй случай — имя другого типоразмера того же семейства: его уже называет «Р_ от другого типоразмера»
            AuditElement wrong = El(1, "Отвод", "Отвод 90° DN50", "Отвод 45° DN50");
            CheckFinding f = Assert.Single(Run(new[] { wrong }), x => x.Check == ScheduleAudit.Sizes);
            Assert.Equal(new long[] { 1 }, f.RelatedElementIds);
            AuditElement other = El(2, "Отвод", "Отвод 90° DN50", "Отвод 90° DN50");
            other.Type = "90";
            List<CheckFinding> both = Run(new[] { wrong, other });
            Assert.Single(both, x => x.Check == ScheduleAudit.Stale && x.Severity == Severity.Warning);
            Assert.DoesNotContain(both, x => x.Check == ScheduleAudit.Sizes);
        }

        [Fact]
        public void ГОСТ_марки_сверяется_с_именем_семейства()
        {
            const string Family = "ADSK_ЧугунРезьба_Тройник_ГОСТ8948-9-75";
            CheckFinding f = Assert.Single(Run(new[] { El(1, Family, "Т", "Т", "ГОСТ 6948-75"), El(2, Family, "Т", "Т", "ГОСТ 8948-75"), El(3, Family, "Т", "Т"), El(4, Family, "Т", "Т", "ГОСТ 8949-75*") }),
                x => x.Check == ScheduleAudit.Standards);
            Assert.Equal(new long[] { 1 }, f.RelatedElementIds);
        }

        [Fact]
        public void Расчётные_позиции_одного_типа_с_разными_именами_не_замечание()
        {
            const string Service = "_SYS_SpecCalcItem";
            Assert.DoesNotContain(Run(new[] { El(1, Service, "Грунтовка", ""), El(2, Service, "Эмаль", "") }), x => x.Check == ScheduleAudit.NameSplit);
            Assert.Contains(Run(new[] { El(1, "Отвод", "Грунтовка", ""), El(2, "Отвод", "Эмаль", "") }), x => x.Check == ScheduleAudit.NameSplit);
        }

        [Fact]
        public void Новые_детали_с_пустыми_Р_отдельно_от_обрезков_и_служебных()
        {
            AuditElement added = El(10, "Отвод", "", "Отвод чугунный 45° DN100");
            added.System = "К1";
            AuditElement nested = El(11, "Хомут", "", "");
            nested.Parent = 10;
            AuditElement cut = El(12, "Труба", "Труба DN50", "");
            cut.OwnQuantity = 0;
            AuditElement service = El(13, "Врезка", "", "!Не учитывать");
            List<CheckFinding> found = Run(Array.Empty<AuditElement>(), added, nested, cut, service).Where(x => x.Check == ScheduleAudit.Outside).ToList();
            CheckFinding lost = Assert.Single(found, x => x.Severity == Severity.Error);
            Assert.Equal(new long[] { 10 }, lost.RelatedElementIds);
            Assert.Contains("«К1»", lost.Message);
            Assert.Equal(new long[] { 12 }, Assert.Single(found, x => x.Severity == Severity.Info).RelatedElementIds);
            Assert.Equal(new long[] { 11 }, Assert.Single(found, x => x.Severity == Severity.Warning).RelatedElementIds);
        }
    }
}
