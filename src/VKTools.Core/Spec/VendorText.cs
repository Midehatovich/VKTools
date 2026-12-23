using System;
using System.Linq;
using System.Text.RegularExpressions;
using VKTools.Core.Schedules;

namespace VKTools.Core.Spec
{
    /// <summary>Единое написание граф спецификации (0.18.0): единицы измерения и бренд завода-изготовителя.</summary>
    public static class VendorText
    {
        private const string LegalRu = "ООО|ОАО|ЗАО|ПАО|АО";
        private const string LegalForeign = @"GmbH(?:\s*&\s*Co\.?\s*KG)?|S\.p\.A\.?|S\.r\.l\.?|Sp\.\s*z\s*o\.\s*o\.?|Ltd\.?|LLC|Inc\.?|AG";
        private const string Countries = "Россия|РФ|Германия|Италия|Китай|Турция|Польша|Чехия|Финляндия|Дания|Швеция|Швейцария|Австрия|Франция|Испания|Беларусь|Словения|Нидерланды|"
            + "Russia|Germany|Italy|China|Turkey|Poland";

        private static readonly Regex Leading = new Regex(@"^(?:" + LegalRu + @")(?=[\s«""„“])\s*", RegexOptions.CultureInvariant);
        private static readonly Regex TrailingRu = new Regex(@"[\s,]+(?:" + LegalRu + @")$", RegexOptions.CultureInvariant);
        private static readonly Regex TrailingForeign = new Regex(@"[\s,]+(?:" + LegalForeign + @")$", RegexOptions.CultureInvariant);
        private static readonly Regex Country = new Regex(@"(?:\s*\(\s*(?:" + Countries + @")\s*\)|\s*[,;/]\s*(?:" + Countries + @")|\s+(?:" + Countries + @"))$", RegexOptions.CultureInvariant);

        /// <summary>«пог.м», «м.п.», «м.» → «м»; «шт», «Шт.» → «шт.»; «компл» → «компл.»; «кг.» → «кг». Прочее — как есть.</summary>
        public static string Unit(string unit)
        {
            string text = (unit ?? string.Empty).Trim();
            if (ScheduleAudit.IsMeter(text)) return "м";
            if (text.Any(c => char.IsDigit(c) || c == '²' || c == '³')) return text;
            string letters = text.TrimEnd('.').ToLowerInvariant();
            return letters switch
            {
                "шт" => "шт.",
                "штука" => "шт.",
                "компл" => "компл.",
                "комплект" => "компл.",
                "к-т" => "компл.",
                "кг" => "кг",
                _ => text,
            };
        }

        /// <summary>
        /// «ООО «Ридан»» → «Ридан», «WILO GmbH, Германия» → «WILO». Кавычки снимаются, только если в них всё название:
        /// «ЛТК «Свободный сокол»» остаётся. Одна страна («Россия») — тоже остаётся: так пишут изделия без бренда.
        /// </summary>
        public static string Brand(string maker)
        {
            string text = (maker ?? string.Empty).Trim();
            while (text.Length > 0)
            {
                string next = text;
                foreach (Regex rule in new[] { Country, TrailingForeign, TrailingRu, Leading }) next = rule.Replace(next, string.Empty).Trim();
                next = Unquote(next);
                if (next.Length == 0) return text;
                if (string.Equals(next, text, StringComparison.Ordinal)) return text;
                text = next;
            }
            return text;
        }

        private static string Unquote(string text)
        {
            if (text.Length < 3) return text;
            char first = text[0];
            char last = text[text.Length - 1];
            string inner = text.Substring(1, text.Length - 2).Trim();
            if (first == '«' && last == '»')
            {
                // Первая кавычка должна закрываться последней: «А» и «Б» — не одно название в кавычках
                int depth = 0;
                for (int i = 0; i < text.Length; i++)
                {
                    if (text[i] == '«') depth++;
                    else if (text[i] == '»') depth--;
                    if (depth == 0 && i < text.Length - 1) return text;
                }
                return depth == 0 ? inner : text;
            }
            return first == '"' && last == '"' && inner.IndexOf('"') < 0 ? inner : text;
        }
    }
}
