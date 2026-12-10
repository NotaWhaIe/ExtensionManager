using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows.Forms;
using ExtensionManager.Model;

namespace ExtensionManager
{
    public static class AllCommandsInFolderWindow
    {
        public static void ShowCommands(IEnumerable<Type> types, IWin32Window owner = null)
        {
            var window = new AllCommandsInFolder { Text = Const.Ui.PluginsList };
            SetCommands(window, types);
            var lease = Infrastructure.HostSession.HoldLogic();
            window.Disposed += (s, e) => lease.Dispose();
            try { window.Show(owner); }
            catch { window.Dispose(); lease.Dispose(); throw; }
        }

        internal static void RefreshOpenLists(IEnumerable<Type> types)
        {
            foreach (var window in Application.OpenForms.OfType<AllCommandsInFolder>().ToArray())
                SetCommands(window, types);
        }

        private static void SetCommands(AllCommandsInFolder window, IEnumerable<Type> types)
        {
            var commands = new DataTable();
            commands.Columns.Add(Const.Ui.PluginsList);
            foreach (var type in types)
                commands.Rows.Add(type.FullName);
            window.debugTable.DataSource = commands;
        }
    }
}
