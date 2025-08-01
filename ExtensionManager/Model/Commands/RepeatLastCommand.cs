using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ExtensionManager.Infrastructure;
using ExtensionManager.ViewModel;

namespace ExtensionManager.Model.Commands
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

            // 2. Воссоздаём TempFiles и ConfigManager (считаем настройки из XML)
            var temp = new TempFiles();
            var cfg = new ConfigManager(temp, commandData.Application);

            // 3. Создаём CommandManager с теми же параметрами
            var cm = new CommandManager(
                commandData.Application,
                cfg.FolderDllPath,
                temp.TempDirectory,
                cfg);

            // 4. Ищем модель команды по сохранённому коду
            var command = cm.FindCommand(lastCode);
            if (command != null && cfg.LogPluginWorkToDb)  // проверяем флаг из XML

            {
                // 5. Логируем запуск именно этой команды, если разрешено
                PluginStatisticsService.Log(
                                    command.CmdCode,
                                    command.CmdName);
            }

            // 6. Запоминаем и запускаем последнюю команду
            UserSettings.Default.LastCommandCode = lastCode;
            UserSettings.Default.Save();

            cm.RunCommand(lastCode);
            return Result.Succeeded;
        }
    }
}
