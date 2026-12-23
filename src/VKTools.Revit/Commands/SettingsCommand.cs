using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using VKTools.Revit.Infrastructure;
using VKTools.Revit.UI;

namespace VKTools.Revit.Commands
{
    /// <summary>«Настройки»: пользователя и профиль объекта (загрузка профиля пишет в модель — поэтому Manual).</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class SettingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Document? doc = commandData.Application.ActiveUIDocument?.Document;
            var window = new SettingsWindow(Host.LoadSettings(), doc == null || doc.IsFamilyDocument ? null : new ProfileActions(doc));
            window.AttachTo(commandData.Application.MainWindowHandle);
            window.ShowDialog();
            return Result.Succeeded;
        }
    }
}
