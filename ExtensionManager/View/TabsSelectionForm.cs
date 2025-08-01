using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using ExtensionManager.Model;

namespace ExtensionManager
{
    public class TabsSelectionForm : Form
    {
        private readonly CheckedListBox _checkedList;
        private readonly Button _okButton;

        public IEnumerable<string> SelectedTabs => _checkedList.CheckedItems.Cast<string>();

        public TabsSelectionForm(IEnumerable<string> allTabNames, IEnumerable<string> hiddenTabs = null)
        {
            Text = Const.Ui.ConfigureTabs;
            Width = 300;
            Height = 647;
            StartPosition = FormStartPosition.Manual;


            // вручную задаём позицию
            var area = Screen.FromControl(this).WorkingArea;
            int centerX = area.Left + area.Width / 2;
            int centerY = area.Top + area.Height / 2;
            int offsetX = 387 / 2 + Width;
            Location = new Point(centerX - offsetX, centerY - Height / 2);

            TopMost = true;


            _okButton = new Button
            {
                Text = Const.Ui.OK,
                Dock = DockStyle.Bottom,
                Height = 30
            };
            _okButton.Click += (s, e) => Close();

            _checkedList = new CheckedListBox
            {
                Dock = DockStyle.Fill,
                CheckOnClick = true
            };
            _checkedList.Items.AddRange(allTabNames.ToArray());

            // Устанавливаем галочки: отмечены только видимые вкладки
            for (int i = 0; i < _checkedList.Items.Count; i++)
            {
                string tabName = _checkedList.Items[i].ToString();
                bool isHidden = hiddenTabs != null && hiddenTabs.Contains(tabName);
                _checkedList.SetItemChecked(i, !isHidden);
            }

            // Добавляем контролы: сначала список, потом кнопка
            Controls.Add(_checkedList);
            Controls.Add(_okButton);
        }
    }
}