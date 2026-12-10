using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ExtensionManager.Infrastructure;
using ExtensionManager.ViewModel;

using ExtensionManager.Model;

namespace ExtensionManager.Logic.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class RepeatLastCommand : IExternalCommand
    {
        public Result Execute(
            ExternalCommandData commandData,
            ref string message,
            ElementSet elements)
        {

            // 1. Получаем последний сохранённый код
            var lastCode = UserSettings.Default.LastCommandCode;
            if (string.IsNullOrEmpty(lastCode))
                return Result.Cancelled;

            var result = CommandManager.Load(commandData.Application, out var cm, ref message);
            if (result != Result.Succeeded)
                return result;
            WindowManager.UpdateOpenWindows(cm);

            // 4. Ищем модель команды по сохранённому коду
            var command = cm.FindCommand(lastCode);
            if (command != null && cm.ConfigManager.LogPluginWorkToDb)  // проверяем флаг из XML

            {
                // 5. Логируем запуск именно этой команды, если разрешено
                PluginStatisticsService.Log(
                                    command.CmdCode,
                                    command.CmdName, commandData.Application.Application.VersionNumber);
            }

            // 6. Запоминаем и запускаем последнюю команду
            UserSettings.Default.LastCommandCode = lastCode;
            UserSettings.Default.Save();

            return cm.RunCommand(lastCode, commandData, ref message, elements);
        }
    }
}
