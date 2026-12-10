using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ExtensionManager.Infrastructure;

namespace ExtensionManager.Model.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class ExtensionManager : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
            => LogicLoader.Execute(nameof(ExtensionManager), data, ref message, elements);
    }

    [Transaction(TransactionMode.Manual)]
    public class RepeatLastCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
            => LogicLoader.Execute(nameof(RepeatLastCommand), data, ref message, elements);
    }

    [Transaction(TransactionMode.Manual)]
    public class AllCommandsInFolder : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
            => LogicLoader.Execute(nameof(AllCommandsInFolder), data, ref message, elements);
    }
}
