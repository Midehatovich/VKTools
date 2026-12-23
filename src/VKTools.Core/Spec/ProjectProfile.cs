using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace VKTools.Core.Spec
{
    /// <summary>
    /// Профиль объекта (0.18.0): все настройки VK Tools модели одним файлом — для похожего объекта или резервной копии.
    /// XML: внутри значений — таблицы CSV с кавычками, «;» и переводами строк.
    /// </summary>
    public static class ProjectProfile
    {
        public const string Extension = ".vkprofile";
        public const int Format = 1;

        private const string Root = "vktools-profile";

        /// <summary>Привязано к конкретной модели (отмеченные спецификации) — в файл не идёт, при загрузке остаётся своё.</summary>
        public static bool IsModelOnly(string key) => key == "calc.schedules" || key.StartsWith("schedule.", StringComparison.Ordinal);

        /// <summary>Кто и когда сохранил: в файле не нужно (профиль отдают другим), при загрузке ставится заново.</summary>
        private static bool IsStamp(string key) => key.EndsWith(".savedBy", StringComparison.Ordinal) || key.EndsWith(".savedAt", StringComparison.Ordinal);

        public static string Save(SpecProjectSettings settings, string model, string pluginVersion, DateTime when)
        {
            var root = new XElement(Root,
                new XAttribute("format", Format.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("plugin", pluginVersion),
                new XAttribute("model", model),
                new XAttribute("saved", when.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)));
            foreach (KeyValuePair<string, string> pair in settings.Values.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                if (IsModelOnly(pair.Key) || IsStamp(pair.Key)) continue;
                root.Add(new XElement("setting", new XAttribute("key", pair.Key), new XAttribute(XNamespace.Xml + "space", "preserve"), pair.Value.Replace("\r\n", "\n")));
            }
            var text = new StringBuilder();
            using (XmlWriter writer = XmlWriter.Create(text, new XmlWriterSettings { Indent = true, OmitXmlDeclaration = true, NewLineChars = "\n", NewLineHandling = NewLineHandling.None }))
            {
                new XDocument(root).Save(writer);
            }
            return text.ToString() + "\n";
        }

        /// <summary>Прочитать файл. null — не профиль или новее плагина, причина в <paramref name="error"/>.</summary>
        public static SpecProjectSettings? Load(string text, out string source, out string? error)
        {
            source = string.Empty;
            error = null;
            XElement root;
            try
            {
                root = XDocument.Parse((text ?? string.Empty).TrimStart('\uFEFF'), LoadOptions.PreserveWhitespace).Root!;
            }
            catch (XmlException ex)
            {
                error = "файл не похож на профиль VK Tools: " + ex.Message;
                return null;
            }
            if (root.Name.LocalName != Root)
            {
                error = "файл не похож на профиль VK Tools";
                return null;
            }
            if (!int.TryParse((string?)root.Attribute("format"), NumberStyles.None, CultureInfo.InvariantCulture, out int format) || format > Format)
            {
                error = $"профиль сохранён более новой версией VK Tools ({(string?)root.Attribute("plugin") ?? "?"}) — обновите плагин";
                return null;
            }
            var settings = new SpecProjectSettings();
            foreach (XElement item in root.Elements("setting"))
            {
                string key = ((string?)item.Attribute("key") ?? string.Empty).Trim();
                if (key.Length == 0 || IsModelOnly(key) || IsStamp(key)) continue;
                settings.Set(key, item.Value);
            }
            if (settings.Values.Count == 0)
            {
                error = "в профиле нет ни одной настройки";
                return null;
            }
            source = $"«{(string?)root.Attribute("model") ?? "?"}», {(string?)root.Attribute("saved") ?? "?"}, VK Tools {(string?)root.Attribute("plugin") ?? "?"}";
            return settings;
        }

        /// <summary>
        /// Настройки модели после загрузки профиля: всё из профиля; чего в нём нет — по умолчанию (не смесь двух объектов);
        /// привязанное к модели — своё. Штамп — кто загрузил.
        /// </summary>
        public static SpecProjectSettings Apply(SpecProjectSettings current, SpecProjectSettings profile, string user, DateTime when)
        {
            var result = new SpecProjectSettings();
            foreach (KeyValuePair<string, string> pair in current.Values.Where(p => IsModelOnly(p.Key))) result.Set(pair.Key, pair.Value);
            foreach (KeyValuePair<string, string> pair in profile.Values) result.Set(pair.Key, pair.Value);
            foreach (string section in profile.Values.Keys.Select(Section).Distinct(StringComparer.Ordinal))
            {
                if (Titles.ContainsKey(section)) result.SetStamp(section, user, when);
            }
            return result;
        }

        /// <summary>Разделы профиля по-русски — для подтверждения.</summary>
        public static IReadOnlyList<string> Describe(SpecProjectSettings settings) => settings.Values.Keys.Where(k => !IsStamp(k) && !IsModelOnly(k)).Select(Section)
            .Distinct(StringComparer.Ordinal).Select(s => Titles.TryGetValue(s, out string? t) ? t : Extra.TryGetValue(s, out string? x) ? x : s)
            .OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase).ToList();

        private static string Section(string key)
        {
            int dot = key.IndexOf('.');
            return dot < 0 ? key : key.Substring(0, dot);
        }

        /// <summary>Разделы со штампом «кто сохранил».</summary>
        private static readonly Dictionary<string, string> Titles = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [SpecProjectSettings.NestedSection] = "Перенос во вложенные",
            [SpecProjectSettings.GroupingSection] = "Группирование",
            [SpecProjectSettings.KitsSection] = "Комплекты",
            [SpecProjectSettings.SystemFloorSection] = "Система и этаж",
            [SpecProjectSettings.InsulationSection] = "Изоляция",
            [SpecProjectSettings.ReserveSection] = "Запас труб",
            [SpecProjectSettings.PipeNamesSection] = "Имена труб",
            [SpecProjectSettings.VendorSection] = "Марки и поставщики",
            [SpecProjectSettings.PositionsSection] = "Позиции",
            ["calc"] = "Расчётные позиции",
            ["prep"] = "Шаги «Подготовить и собрать»",
        };

        private static readonly Dictionary<string, string> Extra = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["params"] = "Набор параметров (ADSK_ или «Р_»)",
            ["names"] = "Одно наименование",
        };
    }
}
