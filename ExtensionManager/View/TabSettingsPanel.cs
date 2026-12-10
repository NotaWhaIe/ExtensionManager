using System.Collections.Generic;
using System.Windows.Forms;

namespace ExtensionManager
{
    internal sealed class TabSettingsPanel : Panel
    {
        internal readonly RoleSwitch Administrator = new RoleSwitch { Dock = DockStyle.Left };
        private readonly Label roleLabel = Heading("Пользователь");
        internal readonly CheckedListBox Tabs = new CheckedListBox
        {
            Name = "tabVisibility", AccessibleName = "Вкладки", Dock = DockStyle.Fill,
            CheckOnClick = true, IntegralHeight = false, HorizontalScrollbar = true
        };
        internal bool IsUpdating { get; private set; }
        internal int PreferredPanelWidth => Font.Height * 13;

        internal TabSettingsPanel()
        {
            Name = "tabSettings";
            Dock = DockStyle.Left;
            Padding = new Padding(6);
            Visible = false;
            // Размеры при 96 DPI. Масштабирование выполняет главная форма.
            var sliderRow = new Panel { Dock = DockStyle.Top, Height = 28 };
            Administrator.Width = 48;
            sliderRow.Controls.Add(Administrator);
            Controls.Add(Tabs);
            Controls.Add(Heading("Вкладки"));
            Controls.Add(sliderRow);
            Controls.Add(roleLabel);
        }

        private static Label Heading(string text) => new Label
        {
            Text = text, AutoSize = true, Dock = DockStyle.Top,
            Padding = new Padding(0, 3, 0, 3)
        };

        internal void Display(bool administrator, IEnumerable<string> available, ISet<string> hidden)
        {
            IsUpdating = true;
            Tabs.BeginUpdate();
            try
            {
                Administrator.Checked = administrator;
                roleLabel.Text = administrator ? "Администратор" : "Пользователь";
                Tabs.Items.Clear();
                foreach (string name in available)
                    Tabs.Items.Add(name, !hidden.Contains(name));
            }
            finally
            {
                Tabs.EndUpdate();
                IsUpdating = false;
            }
        }

        internal void SyncOtherChecks(int changingIndex, ISet<string> hidden)
        {
            // WinForms применяет галочку текущей строки после возврата из ItemCheck.
            IsUpdating = true;
            try
            {
                for (int i = 0; i < Tabs.Items.Count; i++)
                    if (i != changingIndex)
                        Tabs.SetItemChecked(i, !hidden.Contains((string)Tabs.Items[i]));
            }
            finally { IsUpdating = false; }
        }
    }
}
