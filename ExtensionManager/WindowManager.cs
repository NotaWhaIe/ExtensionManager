using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Autodesk.Revit.UI;
using static ExtensionManager.Const;

namespace ExtensionManager
{
    public class WindowManager
    {
        public ExternalCommandData Сommand_Data { get; set; }
        public ExternalEvent External_event { get; set; }
        public ExtensionManagerForm Window { get; set; }
        public CommandManager Command_manager { get; set; }
        public ConfigManager File_manager { get; set; }
        public UIApplication UiApp { get; set; }
        public ConfigManager ConfigManager { get; set; }
        public TempFiles Temp { get; set; }

        public WindowManager(ExternalCommandData commandData, CommandManager command_manager, ConfigManager file_manager, ConfigManager configManager, TempFiles tempFiles, UIApplication uiApp)
        {
            Сommand_Data = commandData;
            Command_manager = command_manager;
            File_manager = file_manager;
            ConfigManager = configManager;
            UiApp = uiApp;
            External_event = Command_manager.ExternalEvent;
            var window = new ExtensionManagerForm();
            Temp = tempFiles;
            Window = window;

            var v = Assembly.GetExecutingAssembly().GetName().Version;
            window.Text = $"Менеджер плагинов v{v.Major}.{v.Minor}.{v.Build}";
            window.groupBox1.Text = $"Информация о плагине";
            window.tabControl.Font = new Font("Microsoft Sans Serif", 10, FontStyle.Regular);
            window.toolStripButton1.Click += (s, e) => ChangeFolder();
            window.toolStripButton1.Text = "Выбрать папку с плагинами";
            window.toolStripButton2.Click += (s, e) => OpenGitHub();
            //window.toolStripButton2.Text = "";
            window.toolStripButton2.Text = "Инструкция";
            window.toolStripButton3.Click += (s, e) => { Refresh(); };
            window.toolStripButton3.Text = "Обновить";
            window.toolStripButton4.Click += (s, e) => { ShowCommandsList(); };
            window.toolStripButton4.Text = "Список плагинов в папке";
            window.richTextBox1.LinkClicked += RichTextBox1_LinkClicked;
            CreateTabs();
            window.ShowDialog();
        }

        private void ChangeFolder()
        {
            var dialogResult = File_manager.SetPathToUserConfigFileDialog();
            if (dialogResult)
            {
                Temp.CreateTemp(File_manager.FolderDllPath);
                ConfigManager.GetDllSettings(Temp.TempDirectory);
                //ConfigManager.GetDllSettings();
                Command_manager.Refresh(Temp.TempDirectory);
                Window.tabControl.TabPages.Clear();
                CreateTabs();
            }
        }

        private void Refresh()
        {
            Temp.CreateTemp(File_manager.FolderDllPath);
            ConfigManager.GetDllSettings(Temp.TempDirectory);
            //ConfigManager.GetDllSettings();
            Command_manager.Refresh(Temp.TempDirectory);
            Window.tabControl.TabPages.Clear();
            CreateTabs();
        }

        private void ShowCommandsList()
        {
            var cmd = new AllCommandsInFolder();
            string message = null;
            var elements = new Autodesk.Revit.DB.ElementSet();
            var result = cmd.Execute(Сommand_Data, ref message, elements);

            if (result != Autodesk.Revit.UI.Result.Succeeded)
            {
                MessageBox.Show(
                    $"Команда AllCommandsInFolder завершилась с ошибкой:{Environment.NewLine}{message}",
                    "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void table_CellClickRunCommand(object sender, DataGridViewCellEventArgs e, DataGridView dataGridView)
        {
            // Номер колонки "Выбор" остался прежним, просто реагируем на клик по изображению
            if (e.RowIndex < 0 || e.ColumnIndex != dataGridView.Columns["Выбор"].Index)
                return;
            GlobComandName.Name = dataGridView["id", e.RowIndex].Value.ToString();
            External_event.Raise();
            Window.Close();
        }

        void table_CellClickDescription(object sender, DataGridViewCellEventArgs e, DataGridView dataGridView)
        {
            if (e.RowIndex < 0)
                return;
            string code = dataGridView["id", e.RowIndex].Value.ToString();
            var command = Command_manager.AllCommands.FirstOrDefault(cmd => cmd.CmdCode == code);
            Window.richTextBox1.Text = command.CmdDescription;
        }

        private void RichTextBox1_LinkClicked(object sender, LinkClickedEventArgs e)
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.LinkText)
            {
                UseShellExecute = true
            });
        }

        private void OpenGitHub()
        {
            System.Diagnostics.Process.Start("https://github.com/NotaWhaIe/ExtensionManager");
            Window.Close();
        }

        public void CreateTabs()
        {
            if (Command_manager.CommandsDictionary != null)
            {
                foreach (var tab in Command_manager.CommandsDictionary)
                {
                    bool include = string.Equals(File_manager.Post, UserConfigFile.ManagerPost, StringComparison.InvariantCultureIgnoreCase)
                                   ? !File_manager.ExceptionTabs.Contains(tab.Key)
                                   : (!File_manager.ExceptionTabs.Contains(tab.Key) && !tab.Key.Contains('#'));
                    if (include)
                        CreateNewTab(tab.Key);
                }
            }
        }

        private void CreateNewTab(string tabName)
        {
            var tabPage = new TabPage { Text = tabName };
            var dataGridView = CreateDataGrid(tabName);
            tabPage.Controls.Add(dataGridView);
            Window.tabControl.TabPages.Add(tabPage);
        }

        public DataGridView CreateDataGrid(string tabName)
        {
            var dataGridView = new DataGridView
            {
                AllowUserToResizeColumns = false,
                AllowUserToResizeRows = false,
                Name = $"table{tabName}",
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                MultiSelect = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.CellSelect,
                //SelectionMode = DataGridViewSelectionMode.FullRowSelect,//Будет выделена вся строка синим, а не ячейка
                RowTemplate = { Height = 50 }
            };

            var headerStyle = new DataGridViewCellStyle
            {
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                BackColor = SystemColors.Control,
                Font = new Font("Microsoft Sans Serif", 10, FontStyle.Bold),
                ForeColor = SystemColors.WindowText,
                SelectionBackColor = SystemColors.Highlight,
                SelectionForeColor = SystemColors.HighlightText,
                WrapMode = DataGridViewTriState.True
            };
            dataGridView.ColumnHeadersDefaultCellStyle = headerStyle;
            dataGridView.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;

            var cellStyle = new DataGridViewCellStyle
            {
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                BackColor = SystemColors.Window,
                Font = new Font("Microsoft Sans Serif", 10, FontStyle.Regular),
                ForeColor = SystemColors.ControlText,
                SelectionBackColor = SystemColors.Highlight,
                SelectionForeColor = SystemColors.HighlightText,
                WrapMode = DataGridViewTriState.True
            };
            dataGridView.DefaultCellStyle = cellStyle;

            dataGridView.RowsDefaultCellStyle = new DataGridViewCellStyle
            {
                Font = new Font("Microsoft Sans Serif", 10, FontStyle.Regular),
                WrapMode = DataGridViewTriState.True
            };

            CreateColumns(dataGridView);

            foreach (var command in Command_manager.CommandsDictionary[tabName])
            {
                AddRowToDataGridView(dataGridView, command.CmdCode, command.CmdName, command.CmdImage);
            }

            dataGridView.CellClick += (s, e) =>
            {
                table_CellClickRunCommand(s, e, dataGridView);
                table_CellClickDescription(s, e, dataGridView);
            };

            return dataGridView;
        }

        public void CreateColumns(DataGridView dataGridView)
        {
            // Столбец с изображением команды
            var imageColumn = new DataGridViewImageColumn
            {
                Name = " ",
                Width = 50,
                HeaderText = " "
            };
            // Скрытый столбец id
            var idColumn = new DataGridViewTextBoxColumn
            {
                Name = "id",
                HeaderText = "id",
                Visible = false
            };
            // Столбец имени
            var nameColumn = new DataGridViewTextBoxColumn
            {
                Name = "Имя",
                HeaderText = "Имя",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                Width = 200
            };
            // Cтолбец выбора — теперь изображение кнопки запуска
            var buttonColumn = new DataGridViewImageColumn
            {
                Name = "Выбор",
                Width = 50,
                HeaderText = " ",
                Image = Properties.Resources.play32,
                ImageLayout = DataGridViewImageCellLayout.Zoom
            };

            dataGridView.Columns.Add(imageColumn);
            dataGridView.Columns.Add(idColumn);
            dataGridView.Columns.Add(nameColumn);
            dataGridView.Columns.Add(buttonColumn);
        }

        private void AddRowToDataGridView(DataGridView dataGridView, string code, string name, Image image)
        {
            int rowIndex = dataGridView.Rows.Add();
            var row = dataGridView.Rows[rowIndex];

            row.Cells["Выбор"].Value = Properties.Resources.play32;
            row.Cells[" "].Value = image;
            row.Cells["id"].Value = code;
            row.Cells["Имя"].Value = name;
        }
    }
}
