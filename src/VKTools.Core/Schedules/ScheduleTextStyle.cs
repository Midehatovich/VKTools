using System;
using System.Collections.Generic;

namespace VKTools.Core.Schedules
{
    /// <summary>Тип текста проекта: шрифт, размер (мм), коэффициент ширины.</summary>
    public readonly struct TextTypeInfo
    {
        public TextTypeInfo(string font, double sizeMm, double widthFactor)
        {
            Font = font;
            SizeMm = sizeMm;
            WidthFactor = widthFactor;
        }

        public string Font { get; }

        public double SizeMm { get; }

        public double WidthFactor { get; }
    }

    /// <summary>
    /// Шрифт спецификации по эталону КрМа3 и Пушкарева (замечание 2026-12-22): GOST Common, тело 2,5 мм с коэффициентом ширины 0,88,
    /// шапка 3,5 мм.
    /// </summary>
    public static class ScheduleTextStyle
    {
        public const string FontName = "GOST Common";
        public const double BodyMm = 2.5;
        public const double BodyWidth = 0.88;
        public const double HeaderMm = 3.5;

        /// <summary>В проектах тот же стиль бывает с шириной 0,9 («ADSK_Спецификация_Строки» Пушкарева): второй такой тип не нужен.</summary>
        public const double WidthTolerance = 0.03;

        public static bool SameWidth(double widthFactor, double? wanted) => wanted == null || Math.Abs(widthFactor - wanted.Value) <= WidthTolerance;

        /// <summary>
        /// Лучший тип нужного размера: GOST Common с нужной шириной → GOST Common → другой чертёжный шрифт. -1 — подходящего нет.
        /// </summary>
        public static int Pick(IReadOnlyList<TextTypeInfo> types, double sizeMm, double? widthFactor)
        {
            int best = -1;
            int bestScore = 0;
            for (int i = 0; i < types.Count; i++)
            {
                TextTypeInfo t = types[i];
                if (Math.Abs(t.SizeMm - sizeMm) > 0.05) continue;
                int score = string.Equals(t.Font.Trim(), FontName, StringComparison.OrdinalIgnoreCase) ? 4
                    : t.Font.IndexOf("GOST", StringComparison.OrdinalIgnoreCase) >= 0 ? 2
                    : t.Font.IndexOf("ISOCPEUR", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0;
                if (score == 0) continue;
                score *= 2;
                if (SameWidth(t.WidthFactor, widthFactor)) score++;
                if (score <= bestScore) continue;
                best = i;
                bestScore = score;
            }
            return best;
        }
    }
}
