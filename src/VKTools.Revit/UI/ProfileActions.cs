using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using Autodesk.Revit.DB;
using Microsoft.Win32;
using VKTools.Core.Calc;
using VKTools.Core.Config;
using VKTools.Core.Spec;
using VKTools.Core.Text;
using VKTools.Revit.Infrastructure;
using VKTools.Revit.Spec;

namespace VKTools.Revit.UI
{
    /// <summary>
    /// Профиль объекта (0.18.0): сохранить все настройки модели в файл и загрузить их в другую. Перед заменой прежние настройки
    /// сохраняются рядом с логами, запись — одна операция (Ctrl+Z).
    /// </summary>
    internal sealed class ProfileActions
    {
        private const string Filter = "Профиль объекта VK Tools (*" + ProjectProfile.Extension + ")|*" + ProjectProfile.Extension;
        private readonly Document _doc;

        public ProfileActions(Document doc) => _doc = doc;

        public string ModelTitle => _doc.Title;

        public void Save(Window owner)
        {
            SpecProjectSettings settings = SpecSettingsStore.Read(_doc, out _);
            if (ProjectProfile.Describe(settings).Count == 0)
            {
                Show(owner, "В модели нет своих настроек VK Tools: работают умолчания, сохранять нечего.", MessageBoxImage.Information);
                return;
            }
            var dialog = new SaveFileDialog { Filter = Filter, FileName = ReportWindow.SafeFileName("Профиль-" + _doc.Title + ProjectProfile.Extension) };
            if (dialog.ShowDialog(owner) != true) return;
            try
            {
                Write(dialog.FileName, settings);
                Host.Log.Info($"Профиль объекта «{_doc.Title}» сохранён: {dialog.FileName}");
                Show(owner, "Профиль сохранён: " + string.Join(", ", ProjectProfile.Describe(settings)) + ".\n\n"
                    + "Галки спецификаций окна «Расчётные позиции» в профиль не входят: в каждой модели свои.", MessageBoxImage.Information);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                Host.Log.Error("Профиль не сохранён.", ex);
                Show(owner, "Профиль не сохранён: " + ex.Message, MessageBoxImage.Warning);
            }
        }

        public void Load(Window owner)
        {
            if (_doc.IsReadOnly)
            {
                Show(owner, "Документ только для чтения: загрузить профиль нельзя.", MessageBoxImage.Warning);
                return;
            }
            var dialog = new OpenFileDialog { Filter = Filter + "|Все файлы|*.*" };
            if (dialog.ShowDialog(owner) != true) return;
            try
            {
                SpecProjectSettings? profile = ProjectProfile.Load(TextFileReader.ReadAllText(dialog.FileName, out _), out string source, out string? error);
                if (profile == null)
                {
                    Show(owner, "Профиль не загружен: " + error + ".", MessageBoxImage.Warning);
                    return;
                }
                SpecProjectSettings current = SpecSettingsStore.Read(_doc, out _);
                SpecProjectSettings next = ProjectProfile.Apply(current, profile, Environment.UserName, DateTime.Now);
                List<string> problems = Problems(next);
                if (problems.Count > 0)
                {
                    Show(owner, "Профиль не загружен, в нём ошибки:\n" + string.Join("\n", problems.Take(10)), MessageBoxImage.Warning);
                    return;
                }
                IReadOnlyList<string> before = ProjectProfile.Describe(current);
                List<string> lost = before.Except(ProjectProfile.Describe(profile)).ToList();
                ParamSetKind now = ParamProfile.Resolve(current);
                ParamSetKind then = ParamProfile.Resolve(next);
                string question = $"Профиль: {source}.\n\nЗаменить настройки модели «{_doc.Title}»?\n\nИз профиля: {string.Join(", ", ProjectProfile.Describe(profile))}."
                    + (lost.Count > 0 ? $"\nСтанут по умолчанию (в профиле их нет): {string.Join(", ", lost)}." : string.Empty)
                    + (now != then ? $"\nВНИМАНИЕ: сменится набор параметров: {ParamProfile.Title(now)} → {ParamProfile.Title(then)}." : string.Empty)
                    + "\n\nПараметры элементов не изменятся, пока вы не запустите кнопки.";
                if (MessageBox.Show(owner, question, "VK Tools", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;

                string backup = string.Empty;
                if (before.Count > 0)
                {
                    backup = Path.Combine(Host.LogDirectory, ReportWindow.SafeFileName($"Профиль до загрузки {DateTime.Now:yyyy-MM-dd HH-mm-ss} {_doc.Title}{ProjectProfile.Extension}"));
                    Directory.CreateDirectory(Host.LogDirectory);
                    Write(backup, current);
                }
                string? problem = Store(next);
                if (problem != null)
                {
                    Host.Log.Warn($"Профиль в «{_doc.Title}» не загружен: {problem}");
                    Show(owner, "Профиль не загружен: " + problem + ".", MessageBoxImage.Warning);
                    return;
                }
                Host.Log.Info($"Профиль загружен в «{_doc.Title}»: {dialog.FileName} ({source}); прежние настройки: {(backup.Length > 0 ? backup : "не было")}");
                Show(owner, "Профиль загружен (одна операция в журнале отмены)." + (backup.Length > 0 ? "\nПрежние настройки: " + backup : string.Empty)
                    + "\n\nДальше: проверьте таблицу «Позиции» (имена спецификаций этой модели) и галки в «Расчётных позициях»."
                    + (_doc.IsWorkshared ? "\nСинхронизируйте модель, чтобы коллеги увидели настройки." : string.Empty), MessageBoxImage.Information);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is Autodesk.Revit.Exceptions.ApplicationException)
            {
                Host.Log.Error("Профиль не загружен.", ex);
                Show(owner, "Профиль не загружен: " + ex.Message, MessageBoxImage.Warning);
            }
        }

        private void Write(string path, SpecProjectSettings settings) =>
            TextFileReader.WriteUtf8WithBom(path, ProjectProfile.Save(settings, _doc.Title, BuildInfo.PluginVersion, DateTime.Now));

        private string? Store(SpecProjectSettings settings)
        {
            using (var t = new Transaction(_doc, "VK Tools: загрузить профиль объекта"))
            {
                t.Start();
                string? problem = SpecSettingsStore.Write(_doc, settings);
                if (problem != null)
                {
                    t.RollBack();
                    return problem;
                }
                TransactionStatus status = t.Commit();
                return status == TransactionStatus.Committed ? null : $"Revit не зафиксировал настройки ({status})";
            }
        }

        /// <summary>Каждый раздел разбирается так же, как при работе кнопок: повреждённый профиль не должен попасть в модель.</summary>
        private static List<string> Problems(SpecProjectSettings settings)
        {
            var result = new List<string>();
            foreach (SpecModule module in Enum.GetValues(typeof(SpecModule)).Cast<SpecModule>())
            {
                var issues = new List<ConfigIssue>();
                SpecOptions.Load(module, settings, new SpecDefaults(), issues, out string? blocked);
                if (blocked != null) result.Add($"{module.Title()}: " + (issues.Count > 0 ? string.Join("; ", issues.Select(i => i.Message)) : blocked));
            }
            CalcOptions.Load(settings, new CalcDefaults(), new List<ConfigIssue>(), out string? calc);
            if (calc != null) result.Add("Расчётные позиции: " + calc);
            return result.Distinct(StringComparer.Ordinal).ToList();
        }

        private static void Show(Window owner, string text, MessageBoxImage icon) => MessageBox.Show(owner, text, "VK Tools", MessageBoxButton.OK, icon);
    }
}
