using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Autodesk.Revit.UI;
using ExtensionManager.Model;
using static ExtensionManager.Model.Const;

namespace ExtensionManager.ViewModel
{
    /// <summary>
    /// Управляет пользовательским интерфейсом Extension Manager.
    /// Создает главное окно, вкладки с командами плагинов и обрабатывает взаимодействие с пользователем.
    /// </summary>
    public class WindowManager
    {
        private static WindowManager active;
        internal static string ActiveFolder => active?.ConfigManager.FolderDllPath;
        private readonly Handler handler;
        private CommandManager CommandManager { get; set; }
        private ConfigManager ConfigManager => CommandManager.ConfigManager;
        private ExtensionManagerForm Window { get; }
        public static bool TryActivate()
        {
            if (active == null) return false;
            var form = active.Window;
            if (form.WindowState == FormWindowState.Minimized)
                form.WindowState = FormWindowState.Normal;
            form.Activate();
            return true;
        }

        private sealed class RevitWindow : IWin32Window
        {
            public IntPtr Handle { get; }
            public RevitWindow(IntPtr handle) => Handle = handle;
        }

        public WindowManager(UIApplication app, CommandManager commandManager)
        {
            CommandManager = commandManager;
            Window = new ExtensionManagerForm();
            try
            {
                handler = new Handler(app, Window.Dispose, () => SetControlsEnabled(true));
                Window.Disposed += (s, e) =>
                {
                    if (active == this) active = null;
                    handler.Close();
                };
                InitializeWindow();
                CreateTabs();
                active = this;
                Window.Show(new RevitWindow(app.MainWindowHandle));
                AllCommandsInFolderWindow.RefreshOpenLists(commandManager.AllTypes);
            }
            catch
            {
                Window.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Инициализирует элементы управления главного окна и настраивает обработчики событий.
        /// </summary>
        private void InitializeWindow()
        {
            UpdateFolderDisplay();
            Window.groupBox1.Text = "Информация о плагине";
            Window.tabControl.Font = new Font("Microsoft Sans Serif", 10, FontStyle.Regular);

            // Настройка кнопок панели инструментов
            Window.toolStripButton1.Click += (s, e) => Submit(app => ReloadPlugins(app, true));
            Window.toolStripButton1.Text = "Выбрать папку с плагинами";

            Window.toolStripButton2.Click += (s, e) => OpenGitHub();
            Window.toolStripButton2.Text = "Инструкция";

            Window.toolStripButton3.Click += (s, e) => Submit(app => ReloadPlugins(app, false));
            Window.toolStripButton3.Text = "Обновить";

            Window.toolStripButton4.Click += (s, e) => ShowCommandsList();
            Window.toolStripButton4.Text = "Список плагинов в папке";

            Window.toolStripButton5.Click += (s, e) =>
            {
                if (!Window.SettingsPanel.Visible) DisplaySettings();
                Window.ToggleSettings();
            };
            Window.toolStripButton5.Text = Ui.ConfigureTabs;
            Window.SettingsPanel.Tabs.ItemCheck += OnTabCheck;
            Window.SettingsPanel.Administrator.CheckedChanged += OnRoleChanged;

            // Обработка кликов по ссылкам в описании плагинов
            Window.richTextBox1.LinkClicked += RichTextBox1_LinkClicked;
        }

        private IEnumerable<string> AvailableTabs => CommandManager.CommandsDictionary.Keys.Where(ConfigManager.IsTabAvailable);

        private void DisplaySettings() =>
            Window.SettingsPanel.Display(ConfigManager.IsAdministrator, AvailableTabs, ConfigManager.HiddenTabs);

        private void OnTabCheck(object sender, ItemCheckEventArgs e)
        {
            if (Window.SettingsPanel.IsUpdating) return;
            var name = (string)Window.SettingsPanel.Tabs.Items[e.Index];
            try { ConfigManager.SetTabVisible(name, e.NewValue == CheckState.Checked); }
            catch (Exception ex)
            {
                e.NewValue = e.CurrentValue;
                ShowSettingsError(ex);
                return;
            }
            Window.SettingsPanel.SyncOtherChecks(e.Index, ConfigManager.HiddenTabs);
            SyncVisibleTabs();
        }

        private void OnRoleChanged(object sender, EventArgs e)
        {
            if (Window.SettingsPanel.IsUpdating) return;
            try
            {
                ConfigManager.SetAdministrator(Window.SettingsPanel.Administrator.Checked);
            }
            catch (Exception ex)
            {
                ShowSettingsError(ex);
            }
            Window.SetRole(ConfigManager.IsAdministrator);
            DisplaySettings();
            SyncVisibleTabs();
        }

        private void ShowSettingsError(Exception ex) =>
            MessageBox.Show(Window, ex.Message, "Не удалось сохранить настройки",
                MessageBoxButtons.OK, MessageBoxIcon.Error);

        private void RebuildTabs()
        {
            var selected = Window.tabControl.SelectedTab?.Text;
            while (Window.tabControl.TabCount > 0)
            {
                var page = Window.tabControl.TabPages[0];
                Window.tabControl.TabPages.Remove(page);
                page.Dispose();
            }
            Window.richTextBox1.Clear();
            CreateTabs();
            var restored = Window.tabControl.TabPages.Cast<TabPage>().FirstOrDefault(page => page.Text == selected);
            if (restored != null)
                Window.tabControl.SelectedTab = restored;
        }

        private void Submit(Action<UIApplication> request)
        {
            if (handler.IsBusy) return;
            try
            {
                if (handler.Raise(request))
                    SetControlsEnabled(false);
                else
                    MessageBox.Show(Window, "Revit занят. Повторите действие.", "Менеджер плагинов");
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window, ex.Message, "Менеджер плагинов");
            }
        }

        private void SetControlsEnabled(bool enabled)
        {
            Window.tabControl.Enabled = enabled;
            Window.toolStrip1.Enabled = enabled;
            Window.SettingsPanel.Enabled = enabled;
        }

        private void ReloadPlugins(UIApplication app, bool chooseFolder)
        {
            string message = null;
            var result = CommandManager.Load(app, out var candidate, ref message, Window, chooseFolder);
            if (Window.IsDisposed) return;
            if (result == Result.Failed)
                MessageBox.Show(Window, message, "Загрузка плагинов", MessageBoxButtons.OK, MessageBoxIcon.Error);
            if (result != Result.Succeeded)
                return;

            UpdateOpenWindows(candidate, refreshMainWindow: true);
        }

        internal static void UpdateOpenWindows(CommandManager candidate, bool refreshMainWindow = false)
        {
            if (active != null && (refreshMainWindow ||
                !string.Equals(active.CommandManager.FolderPath, candidate.FolderPath, StringComparison.OrdinalIgnoreCase)))
            {
                active.CommandManager = candidate;
                active.UpdateFolderDisplay();
                active.DisplaySettings();
                active.RebuildTabs();
            }
            AllCommandsInFolderWindow.RefreshOpenLists(candidate.AllTypes);
        }

        private void UpdateFolderDisplay()
        {
            Window.SetRole(ConfigManager.IsAdministrator);
            var version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
            Window.Text = $"Менеджер плагинов v{version} — {ConfigManager.VersionedFolderDllPath}";
            Window.toolStripButton1.ToolTipText = $"Выбрать папку с плагинами\n{ConfigManager.VersionedFolderDllPath}";
        }

        private void ShowCommandsList()
        {
            AllCommandsInFolderWindow.ShowCommands(CommandManager.AllTypes, Window);
        }

        /// <summary>
        /// Обрабатывает клик по ссылке в описании плагина - открывает ссылку в браузере.
        /// </summary>
        private void RichTextBox1_LinkClicked(object sender, LinkClickedEventArgs e)
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.LinkText)
            {
                UseShellExecute = true
            });
        }

        /// <summary>
        /// Открывает GitHub репозиторий проекта в браузере и закрывает окно.
        /// </summary>
        private void OpenGitHub()
        {
            System.Diagnostics.Process.Start("https://github.com/NotaWhaIe/ExtensionManager");
            Window.Close();
        }

        /// <summary>
        /// Создает вкладки с командами плагинов на основе словаря команд.
        /// Учитывает настройки видимости вкладок и права доступа пользователя.
        /// </summary>
        public void CreateTabs() => SyncVisibleTabs();

        private void SyncVisibleTabs()
        {
            var visible = AvailableTabs.Where(name => !ConfigManager.HiddenTabs.Contains(name)).ToList();
            var pages = Window.tabControl.TabPages;
            var selected = pages.Count == 0 ? null : Window.tabControl.SelectedTab;
            foreach (var page in pages.Cast<TabPage>().Where(p => !visible.Contains(p.Text)).ToArray())
            {
                pages.Remove(page);
                page.Dispose();
            }
            for (int i = 0; i < visible.Count; i++)
                if (i >= pages.Count || pages[i].Text != visible[i])
                    CreateNewTab(visible[i], i);
            if (selected != null && !selected.IsDisposed)
                Window.tabControl.SelectedTab = selected;
            else
                Window.richTextBox1.Clear();
        }

        /// <summary>
        /// Создает новую вкладку с таблицей команд для указанного имени вкладки.
        /// </summary>
        /// <param name="tabName">Название вкладки для создания</param>
        private void CreateNewTab(string tabName, int index)
        {
            var tabPage = new TabPage { Text = tabName };
            var dgv = CreateDataGrid(tabName);
            tabPage.Controls.Add(dgv);
            var pages = Window.tabControl.TabPages;
            if (index == pages.Count)
                pages.Add(tabPage);
            else
                pages.Insert(index, tabPage);
        }

        /// <summary>
        /// Создает и настраивает DataGridView для отображения команд указанной вкладки.
        /// Настраивает внешний вид, столбцы и заполняет данными команд.
        /// </summary>
        /// <param name="tabName">Название вкладки для которой создается таблица</param>
        /// <returns>Настроенный DataGridView с командами</returns>
        public DataGridView CreateDataGrid(string tabName)
        {
            // Создание и настройка DataGridView
            var dgv = new DataGridView
            {
                AllowUserToResizeColumns = false,
                AllowUserToResizeRows = false,
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                MultiSelect = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.CellSelect,
                RowTemplate = { Height = 50 }
            };

            // Стиль заголовков столбцов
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
            dgv.ColumnHeadersDefaultCellStyle = headerStyle;
            dgv.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;

            // Стиль обычных ячеек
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
            dgv.DefaultCellStyle = cellStyle;

            // Создание столбцов и заполнение данными
            CreateColumns(dgv);
            foreach (var cmd in CommandManager.CommandsDictionary[tabName].OrderBy(cmd => cmd.CmdName))
                AddRowToDataGridView(dgv, cmd.CmdCode, cmd.CmdName, cmd.CmdImage);


            // Обработчики событий для выполнения команд и отображения описания
            dgv.CellClick += (s, e) =>
            {
                Table_CellClickRunCommand(s, e, dgv);
                Table_CellClickDescription(s, e, dgv);
            };

            return dgv;
        }

        /// <summary>
        /// Создает столбцы в DataGridView для отображения информации о командах.
        /// </summary>
        /// <param name="dgv">DataGridView для настройки столбцов</param>
        private void CreateColumns(DataGridView dgv)
        {
            // Столбец с иконкой команды
            dgv.Columns.Add(new DataGridViewImageColumn
            {
                Name = " ",
                Width = 50,
                HeaderText = " "
            });

            // Скрытый столбец с ID команды
            dgv.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "id",
                HeaderText = "id",
                Visible = false
            });

            // Столбец с названием команды
            dgv.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Имя",
                HeaderText = "Имя",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                Width = 200
            });

            // Столбец с кнопкой выполнения команды
            dgv.Columns.Add(new DataGridViewImageColumn
            {
                Name = "Выбор",
                Width = 50,
                HeaderText = " ",
                Image = Properties.Resources.play32,
                ImageLayout = DataGridViewImageCellLayout.Zoom
            });
        }

        /// <summary>
        /// Добавляет строку с информацией о команде в DataGridView.
        /// </summary>
        /// <param name="dgv">DataGridView для добавления строки</param>
        /// <param name="code">Код команды</param>
        /// <param name="name">Название команды</param>
        /// <param name="image">Иконка команды</param>
        private void AddRowToDataGridView(DataGridView dgv, string code, string name, Image image)
        {
            int idx = dgv.Rows.Add();
            var row = dgv.Rows[idx];
            row.Cells["Выбор"].Value = Properties.Resources.play32;
            row.Cells[" "].Value = image;
            row.Cells["id"].Value = code;
            row.Cells["Имя"].Value = name;
        }

        /// <summary>
        /// Обрабатывает клик по кнопке выполнения команды.
        /// Запоминает команду и документ до обработки запроса в Revit.
        /// </summary>
        private void Table_CellClickRunCommand(object sender, DataGridViewCellEventArgs e, DataGridView dgv)
        {
            // Проверяем что клик по кнопке "Выбор"
            if (e.RowIndex < 0 || e.ColumnIndex != dgv.Columns["Выбор"].Index)
                return;

            var code = dgv["id", e.RowIndex].Value.ToString();
            var manager = CommandManager;
            var run = handler.CommandRequest(manager, code);
            Submit(app =>
            {
                if (ReferenceEquals(manager, CommandManager))
                    run(app);
            });
        }

        /// <summary>
        /// Обрабатывает клик по строке таблицы для отображения описания команды.
        /// </summary>
        private void Table_CellClickDescription(object sender, DataGridViewCellEventArgs e, DataGridView dgv)
        {
            if (e.RowIndex < 0)
                return;

            // Получаем код команды и находим её описание
            string code = dgv["id", e.RowIndex].Value.ToString();
            var cmd = CommandManager.AllCommands.FirstOrDefault(c => c.CmdCode == code);
            Window.richTextBox1.Text = cmd.CmdDescription;
        }
    }
}
