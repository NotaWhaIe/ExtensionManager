using Autodesk.Revit.UI;
using Autodesk.Revit.DB;
using Autodesk.Revit.Attributes;
using ExtensionManager.ViewModel;

namespace ExtensionManager.Logic.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class AllCommandsInFolder : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var result = CommandManager.Load(commandData.Application, out var manager, ref message);
            if (result == Result.Succeeded)
            {
                WindowManager.UpdateOpenWindows(manager);
                AllCommandsInFolderWindow.ShowCommands(manager.AllTypes);
            }
            return result;
        }
    }
}
