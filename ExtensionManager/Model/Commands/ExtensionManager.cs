using Autodesk.Revit.UI;
using Autodesk.Revit.DB;
using Autodesk.Revit.Attributes;
using ExtensionManager.ViewModel;

namespace ExtensionManager.Logic.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class ExtensionManager : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            if (WindowManager.TryActivate())
                return Result.Succeeded;

            var result = CommandManager.Load(commandData.Application, out var manager, ref message);
            while (result == Result.Failed && TaskDialog.Show("Загрузка плагинов",
                $"{message}\n\nВыбрать другую папку?", TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No) == TaskDialogResult.Yes)
                result = CommandManager.Load(commandData.Application, out manager, ref message, chooseFolder: true);
            if (result != Result.Succeeded)
                return result;

            new WindowManager(commandData.Application, manager);
            return Result.Succeeded;
        }
    }
}
