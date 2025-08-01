using Autodesk.Revit.UI;
using Autodesk.Revit.DB;
using Autodesk.Revit.Attributes;
using ExtensionManager.ViewModel;

namespace ExtensionManager.Model.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class AllCommandsInFolder : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Const.Initialize(commandData);

            TempFiles tempFiles = new TempFiles();
            ConfigManager configManager = new ConfigManager(tempFiles, Const.UiApplication);
            CommandManager commandManager = new CommandManager(
                Const.UiApplication, configManager.FolderDllPath, tempFiles.TempDirectory, configManager);

            foreach (var type in commandManager.AllTypes)
            {
                AllCommandsInFolderWindow.AddRow(type.FullName);
            }
            AllCommandsInFolderWindow.Show();

            return Result.Succeeded;
        }
    }
}
