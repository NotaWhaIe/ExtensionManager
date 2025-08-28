using System;
using System.Drawing;
using System.IO;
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
        /// <summary>Данные команды Revit для выполнения плагинов</summary>
        public ExternalCommandData CommandData { get; }

        /// <summary>Менеджер команд для управления плагинами</summary>
        public CommandManager CommandManager { get; }

        /// <summary>Менеджер конфигурации для настроек приложения</summary>
        public ConfigManager ConfigManager { get; }

        /// <summary>Управление временными файлами плагинов</summary>
        public TempFiles TempFiles { get; }

        /// <summary>Приложение Revit</summary>
        public UIApplication UiApp { get; }

        /// <summary>Главная форма приложения</summary>
        public ExtensionManagerForm Window { get; }

        /// <summary>Внешнее событие для выполнения команд в контексте Revit</summary>
        public ExternalEvent ExternalEvent => CommandManager.ExternalEvent;

        /// <summary>
        /// Инициализирует менеджер окон и создает пользовательский интерфейс.
        /// </summary>
        /// <param name="commandData">Данные команды Revit</param>
        /// <param name="commandManager">Менеджер команд плагинов</param>
        /// <param name="configManager">Менеджер конфигурации</param>
        /// <param name="tempFiles">Управление временными файлами</param>
        /// <param name="uiApp">Приложение Revit</param>
        public WindowManager(
            ExternalCommandData commandData,
            CommandManager commandManager,
            ConfigManager configManager,
            TempFiles tempFiles,
            UIApplication uiApp)
        {
            CommandData = commandData;
            CommandManager = commandManager;
            ConfigManager = configManager;
            TempFiles = tempFiles;
            UiApp = uiApp;

            // Подписка на изменение настроек для обновления UI
            ConfigManager.SettingsChanged += OnSettingsChanged;

            // Создание формы и её инициализация
            Window = new ExtensionManagerForm();
            InitializeWindow();
            CreateTabs();
            Window.ShowDialog();
        }

        /// <summary>
        /// Инициализирует элементы управления главного окна и настраивает обработчики событий.
        /// </summary>
        private void InitializeWindow()
        {
            // Настройка заголовка окна с версией приложения
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            Window.Text = $"{AppProperties.ButtonNameExtensionManager} v{version.Major}.{version.Minor}.{version.Build}";
            Window.groupBox1.Text = "Информация о плагине";
            Window.tabControl.Font = new Font("Microsoft Sans Serif", 10, FontStyle.Regular);

            // Настройка кнопок панели инструментов
            Window.toolStripButton1.Click += (s, e) => SelectPluginFolder();
            Window.toolStripButton1.Text = "Выбрать папку с плагинами";

            Window.toolStripButton2.Click += (s, e) => OpenGitHub();
            Window.toolStripButton2.Text = "Инструкция";

            Window.toolStripButton3.Click += (s, e) => RefreshPlugins();
            Window.toolStripButton3.Text = "Обновить";

            Window.toolStripButton4.Click += (s, e) => ShowCommandsList();
            Window.toolStripButton4.Text = "Список плагинов в папке";

            Window.toolStripButton5.Click += (s, e) => ShowTabList();
            Window.toolStripButton5.Text = "Настроить вкладки";

            // Обработка кликов по ссылкам в описании плагинов
            Window.richTextBox1.LinkClicked += RichTextBox1_LinkClicked;
        }

        /// <summary>
        /// Отображает диалог для настройки видимости вкладок.
        /// Позволяет пользователю скрывать/показывать вкладки с плагинами.
        /// </summary>
        private void ShowTabList()
        {
            // Собираем все имена вклад
            var allTabs = CommandManager.CommandsDictionary.Keys.ToList();

            // Получаем список скрытых из конфига
            var hiddenTabs = (ConfigManager.ExceptionTabs ?? string.Empty)
                .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .ToList();

            // Для выбора передаём только те вкладки, что НЕ содержат '#'
            var selectableTabs = allTabs
                .Where(name => !name.Contains('#'))
                .ToList();

            using var form = new TabsSelectionForm(selectableTabs, hiddenTabs) { TopMost = true };
            form.ShowDialog();

            // Скрытые вкладки среди selectableTabs: те, что пользователь снял
            var newlyHidden = selectableTabs
                .Where(tab => !form.SelectedTabs.Contains(tab))
                .ToList();

            // Обновляем ExceptionTabs только списком вновь скрытых (без #)
            ConfigManager.ExceptionTabs = string.Join(";", newlyHidden);
            ConfigManager.SaveUserConfig();
            OnSettingsChanged();
        }

        /// <summary>
        /// Обрабатывает изменение настроек - пересоздает вкладки интерфейса.
        /// </summary>
        private void OnSettingsChanged()
        {
            Window.tabControl.TabPages.Clear();
            CreateTabs();
        }

        /// <summary>
        /// Открывает диалог выбора папки с плагинами и обновляет интерфейс.
        /// </summary>
        private void SelectPluginFolder()
        {
            if (ConfigManager.SetPathToUserConfigFileDialog())
                ReloadPluginsAndTabs();
        }

        /// <summary>
        /// Перезагружает плагины из папки и пересоздает вкладки интерфейса.
        /// Обновляет временные файлы, настройки команд и UI.
        /// </summary>
        private void ReloadPluginsAndTabs()
        {
            TempFiles.CreateTemp(Path.Combine(ConfigManager.FolderDllPath, Const.UiApplication.Application.VersionNumber));
            ConfigManager.GetDllSettings(TempFiles.TempDirectory);
            CommandManager.Refresh(TempFiles.TempDirectory);
            Window.tabControl.TabPages.Clear();
            CreateTabs();
        }

        /// <summary>
        /// Обновляет список плагинов из текущей папки.
        /// </summary>
        private void RefreshPlugins()
        {
            ConfigManager.ReloadUserSettings();
            ReloadPluginsAndTabs();
        }

        /// <summary>
        /// Показывает окно со списком всех команд в папке плагинов.
        /// </summary>
        private void ShowCommandsList()
        {
            var cmd = new Model.Commands.AllCommandsInFolder();
            string message = null;
            var elements = new Autodesk.Revit.DB.ElementSet();
            var result = cmd.Execute(CommandData, ref message, elements);
            if (result != Result.Succeeded)
            {
                MessageBox.Show(
                    $"Команда AllCommandsInFolder завершилась с ошибкой:{Environment.NewLine}{message}",
                    "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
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
        public void CreateTabs()
        {
            if (CommandManager.CommandsDictionary == null)
                return;

            foreach (var tab in CommandManager.CommandsDictionary)
            {
                // Определяем видимость вкладки на основе настроек и прав пользователя
                bool include = string.Equals(ConfigManager.Post, UserConfigFile.ManagerPost, StringComparison.InvariantCultureIgnoreCase)
                               ? !ConfigManager.ExceptionTabs.Contains(tab.Key)
                               : !ConfigManager.ExceptionTabs.Contains(tab.Key) && !tab.Key.Contains('#');

                if (include)
                    CreateNewTab(tab.Key);
            }
        }

        /// <summary>
        /// Создает новую вкладку с таблицей команд для указанного имени вкладки.
        /// </summary>
        /// <param name="tabName">Название вкладки для создания</param>
        private void CreateNewTab(string tabName)
        {
            var tabPage = new TabPage { Text = tabName };
            var dgv = CreateDataGrid(tabName);
            tabPage.Controls.Add(dgv);
            Window.tabControl.TabPages.Add(tabPage);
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
        /// Запускает выбранную команду и закрывает окно.
        /// </summary>
        private void Table_CellClickRunCommand(object sender, DataGridViewCellEventArgs e, DataGridView dgv)
        {
            // Проверяем что клик по кнопке "Выбор"
            if (e.RowIndex < 0 || e.ColumnIndex != dgv.Columns["Выбор"].Index)
                return;

            // Устанавливаем глобальное имя команды и запускаем её
            GlobComandName.Name = dgv["id", e.RowIndex].Value.ToString();
            ExternalEvent.Raise();
            Window.Close();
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
