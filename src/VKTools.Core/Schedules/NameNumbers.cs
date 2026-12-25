using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace VKTools.Core.Schedules
{
    /// <summary>
    /// Угол, Ду и номер ГОСТ из наименования — чтобы сравнить «Р_» с ADSK_ (0.19.4). Записи разные: «DN100», «Ду 100», «Dу40» и «Dy15»
    /// с латинскими буквами, «DN100 x 100». Наружный диаметр («ø57x3,5») и «ПП, 20» — не Ду, их не сравниваем.
    /// </summary>
    public static class NameNumbers
    {
        private static readonly Regex Angle = new Regex(@"(\d+(?:[.,]\d+)?)\s*°", RegexOptions.CultureInvariant);

        // D/Д и N/y/у: кириллица и латиница вперемешку; второй размер — через x (лат.), х (кир.) или ×
        private static readonly Regex Nominal = new Regex(@"(?<![A-Za-zА-Яа-яЁё])(?:DN|[DДд][yуYУ])\s*=?\s*(\d+)(?:\s*[xхXХ×]\s*(\d+))?", RegexOptions.CultureInvariant);

        private static readonly Regex Standard = new Regex(@"ГОСТ[\s_]*(?:Р[\s_]*)?(\d{3,5})(?:-(\d{1,2})(?=-\d))?", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        /// <summary>
        /// Что расходится: «угол», «Ду», «угол и Ду» или пусто. Нет чисел в одном из имён или одно подробнее другого
        /// («90° DN50» и «90° из двух колен по 45° DN50») — не расхождение.
        /// </summary>
        public static string Conflict(string own, string adsk)
        {
            var parts = new List<string>();
            if (Disagree(Angles(own), Angles(adsk))) parts.Add("угол");
            if (Disagree(Sizes(own), Sizes(adsk)) || PairsDisagree(Pairs(own), Pairs(adsk))) parts.Add("Ду");
            return string.Join(" и ", parts);
        }

        /// <summary>Номера ГОСТ: «ГОСТ 8948-75» → 8948; «…_ГОСТ8948-9-75» — два стандарта одного года, 8948 и 8949.</summary>
        public static HashSet<string> Standards(string text)
        {
            var result = new HashSet<string>();
            foreach (Match m in Standard.Matches(text ?? string.Empty))
            {
                string number = m.Groups[1].Value;
                string tail = m.Groups[2].Value;
                result.Add(number);
                if (tail.Length > 0) result.Add(number.Substring(0, number.Length - tail.Length) + tail);
            }
            return result;
        }

        private static HashSet<string> Angles(string text) => new HashSet<string>(Angle.Matches(text ?? string.Empty).Cast<Match>()
            .Select(m => double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture).ToString("0.##", CultureInfo.InvariantCulture)));

        private static HashSet<string> Sizes(string text)
        {
            var result = new HashSet<string>();
            foreach (Match m in Nominal.Matches(text ?? string.Empty))
            {
                result.Add(m.Groups[1].Value);
                if (m.Groups[2].Success) result.Add(m.Groups[2].Value);
            }
            return result;
        }

        /// <summary>«DN100 x 50» → «50x100»: порядок сторон не важен.</summary>
        private static HashSet<string> Pairs(string text) => new HashSet<string>(Nominal.Matches(text ?? string.Empty).Cast<Match>().Where(m => m.Groups[2].Success)
            .Select(m => string.Join("x", new[] { m.Groups[1].Value, m.Groups[2].Value }.OrderBy(v => v.Length).ThenBy(v => v, StringComparer.Ordinal))));

        private static bool Disagree(HashSet<string> a, HashSet<string> b) => a.Count > 0 && b.Count > 0 && !a.IsSubsetOf(b) && !b.IsSubsetOf(a);

        /// <summary>Тройник 100x50 против 100x100: множества размеров вложены, а изделия разные.</summary>
        private static bool PairsDisagree(HashSet<string> a, HashSet<string> b) => a.Count > 0 && b.Count > 0 && !a.Overlaps(b);
    }
}
