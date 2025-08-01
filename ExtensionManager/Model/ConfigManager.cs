using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Linq;
using Autodesk.Revit.UI;
using ExtensionManager.Infrastructure;
using static ExtensionManager.Model.Const;

namespace ExtensionManager.Model
{
    /// <summary>
    /// Хранит пользовательские настройки, отвечает за:
    /// 1. Чтение и запись userConfig.xml (путь к плагинам, скрытые вкладки и т.д.).
    /// 2. Создание / очистку временной папки с копиями DLL-файлов.
    /// 3. Загрузку config.xml из папки плагинов и формирование словаря команд.
    /// 4. Инициализацию сервиса статистики <see cref="PluginStatisticsService"/>.
    /// 5. Генерацию события <see cref="SettingsChanged"/> для обновления UI.
    /// 
    /// В конфиг пишется базовый путь без подпапки версии Revit,
    /// а работа с файлами ведётся через <see cref="VersionedFolderDllPath"/>.
    /// </summary>

    public class ConfigManager
    {
        #region Поля / Свойства

        private string DefaultFolderDllPath = UserConfigFile.DefaultFolderDllPath;
        /// <summary>Базовый путь без подпапки версии.</summary>
        public string FolderDllPath { get; private set; }

        /// <summary>Полный путь с подпапкой версии Revit.</summary>
        private string VersionedFolderDllPath =>
            Path.Combine(FolderDllPath, UiApp.Application.VersionNumber);

        public string ExceptionTabs = string.Empty;
        public string Post = UserConfigFile.DefaultPost;
        public bool LogPluginWorkToDb = UserConfigFile.DefaultLogPluginWorkToDb;
        public bool TotalLogPluginWorkToDb { get; private set; }

        /// <summary>Ключ: код команды; Значение: словарь параметров (имя, описание, иконка, вкладка).</summary>
        public Dictionary<string, Dictionary<string, string>> CommamdConfigDictionary { get; private set; }

        public string TempDllFolderPath { get; private set; }
        public string UserConfigPath { get; private set; }

        /// <summary>Событие вызывается при изменении настроек (для перерисовки UI).</summary>
        public event Action SettingsChanged;

        private string _currentTempPluginFolder;
        public TempFiles TempFiles { get; }
        public UIApplication UiApp { get; }

        #endregion

        #region Конструктор / Инициализация

        /// <summary>
        /// Создаёт менеджер, инициализирует пути, читает конфиг и подготавливает плагины.
        /// </summary>
        public ConfigManager(TempFiles tempFiles, UIApplication uiApp)
        {
            TempFiles = tempFiles;
            UiApp = uiApp;

            InitializePaths();
            ReloadUserSettings();
            SetupTempPluginsAndStats();
        }

        /// <summary>Формирует пути внутри %APPDATA% для userConfig.xml, temp-папки и изображений.</summary>
        private void InitializePaths()
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var root = Path.Combine(appData, UserConfigFile.FolderName);

            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, CmdConfigFile.ImageFolderName));

            UserConfigPath = Path.Combine(root, UserConfigFile.Name);
            TempDllFolderPath = Path.Combine(root, "temp");
        }

        #endregion

        #region Работа с userConfig.xml

        ///// <summary>
        ///// Читает userConfig.xml или создаёт его при первом запуске.
        ///// Генерирует событие <see cref="SettingsChanged"/>.
        ///// </summary>
        //public void ReloadUserSettings()
        //{
        //    // ---------- первый запуск ----------
        //    if (!File.Exists(UserConfigPath))
        //    {
        //        FolderDllPath = DefaultFolderDllPath;
        //        SaveUserConfig();
        //    }

        //    // ---------- читаем конфиг ----------
        //    var xml = XDocument.Load(UserConfigPath);
        //    var settings = xml.Element(UserConfigFile.XmlSettings)
        //                   ?? throw new InvalidOperationException("Файл настроек некорректен.");

        //    FolderDllPath = settings.Element(UserConfigFile.XmlFolderPath)?.Value
        //                    ?? DefaultFolderDllPath;

        //    ExceptionTabs = settings.Element(UserConfigFile.XmlExceptionTabs)?.Value ?? string.Empty;
        //    Post = settings.Element(UserConfigFile.XmlPost)?.Value ?? UserConfigFile.DefaultPost;

        //    var logVal = settings.Element(UserConfigFile.XmlLogPluginWorkToDb)?.Value;
        //    LogPluginWorkToDb = bool.TryParse(logVal, out var flag)
        //                        ? flag
        //                        : UserConfigFile.DefaultLogPluginWorkToDb;

        //    // ---------- проверяем доступность пути (+ подпапка версии) ----------
        //    if (!Directory.Exists(VersionedFolderDllPath) && !SetPathToUserConfigFileDialog())
        //    {
        //        FolderDllPath = DefaultFolderDllPath;
        //        SaveUserConfig();
        //    }

        //    SettingsChanged?.Invoke();
        //}
        /// <summary>
        /// Читает userConfig.xml или создаёт его при первом запуске.
        /// Генерирует событие <see cref="SettingsChanged"/>.
        /// </summary>
        public void ReloadUserSettings()
        {
            // ---------- первый запуск ----------
            if (!File.Exists(UserConfigPath))
            {
                FolderDllPath = DefaultFolderDllPath;
                SaveUserConfig();
            }

            // ---------- читаем конфиг ----------
            var xml = XDocument.Load(UserConfigPath);
            var settings = xml.Element(UserConfigFile.XmlSettings)
                           ?? throw new InvalidOperationException("Файл настроек некорректен.");

            FolderDllPath = settings.Element(UserConfigFile.XmlFolderPath)?.Value
                            ?? DefaultFolderDllPath;

            ExceptionTabs = settings.Element(UserConfigFile.XmlExceptionTabs)?.Value ?? string.Empty;
            Post = settings.Element(UserConfigFile.XmlPost)?.Value ?? UserConfigFile.DefaultPost;

            var logVal = settings.Element(UserConfigFile.XmlLogPluginWorkToDb)?.Value;
            LogPluginWorkToDb = bool.TryParse(logVal, out var flag)
                                ? flag
                                : UserConfigFile.DefaultLogPluginWorkToDb;

            // Проверяем доступность пути
            if (!Directory.Exists(VersionedFolderDllPath) && !SetPathToUserConfigFileDialog())
            {
                FolderDllPath = DefaultFolderDllPath;
                SaveUserConfig();
            }

            // Переинициализация статистики при изменении настроек
            if (_currentTempPluginFolder != null)
            {
                bool isLogging = TotalLogPluginWorkToDb && LogPluginWorkToDb;
                PluginStatisticsService.Initialize(
                    folderDllPath: FolderDllPath,
                    enableLogging: isLogging,
                    copyExistingDb: true);
            }

            SettingsChanged?.Invoke();
        }

        /// <summary>
        /// Сохраняет текущие настройки в userConfig.xml (путь без версии).
        /// </summary>
        public void SaveUserConfig()
        {
            var settings = new XElement(UserConfigFile.XmlSettings,
                new XElement(UserConfigFile.XmlFolderPath, FolderDllPath),
                new XElement(UserConfigFile.XmlExceptionTabs, ExceptionTabs),
                new XElement(UserConfigFile.XmlPost, Post),
                new XElement(UserConfigFile.XmlLogPluginWorkToDb,
                             LogPluginWorkToDb.ToString().ToLowerInvariant())
            );
            new XDocument(new XDeclaration("1.0", "utf-8", "yes"), settings)
                .Save(UserConfigPath);
        }

        /// <summary>
        /// Диалог выбора базовой папки плагинов. Возвращает <c>true</c>, если пользователь подтвердил выбор.
        /// </summary>
        public bool SetPathToUserConfigFileDialog()
        {
            using var dlg = new OpenFileDialog
            {
                Title = "Выберите папку с файлами .dll",
                CheckFileExists = false,
                CheckPathExists = true,
                FileName = "Выбор папки",
                Filter = "Все папки|*.*"
            };
            if (dlg.ShowDialog() != DialogResult.OK)
                return false;

            FolderDllPath = Path.GetDirectoryName(dlg.FileName) ?? DefaultFolderDllPath;
            SaveUserConfig();

            ReloadUserSettings();
            SetupTempPluginsAndStats();
            return true;
        }

        #endregion

        #region Копирование DLL-ов во временную папку и статистика

        /// <summary>
        /// Создаёт temp-копию DLL-ов текущей версии, читает config.xml и инициализирует статистику.
        /// </summary>
        public void SetupTempPluginsAndStats()
        {
            try
            {
                TempFiles.CreateTemp(VersionedFolderDllPath);

                _currentTempPluginFolder = Directory
                    .GetDirectories(TempDllFolderPath)
                    .OrderByDescending(Directory.GetCreationTimeUtc)
                    .FirstOrDefault()
                    ?? throw new DirectoryNotFoundException("Не найдена temp-папка.");

                CreateConfigFile(_currentTempPluginFolder);
                CleanOldTempFolders();
                GetDllSettings(_currentTempPluginFolder);

                bool isLogging = TotalLogPluginWorkToDb && LogPluginWorkToDb;

                PluginStatisticsService.Initialize(
                    folderDllPath: FolderDllPath,
                    enableLogging: isLogging,
                    copyExistingDb: true);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Warning: ошибка при настройке temp: {ex.Message}");
            }
        }

        #endregion


        #region Чтение config.xml из папки плагинов, которая скопирована на пк

        /// <summary>
        /// Заполняет <see cref="CommamdConfigDictionary"/> из config.xml выбранных плагинов.
        /// </summary>
        public void GetDllSettings(string currentTempPluginFolder)
        {
            CommamdConfigDictionary = new Dictionary<string, Dictionary<string, string>>();

            var cfgPath = Path.Combine(currentTempPluginFolder, CmdConfigFile.Name);
            if (!File.Exists(cfgPath))
                return;

            try
            {
                var xdoc = XDocument.Load(cfgPath);

                TotalLogPluginWorkToDb = bool.TryParse(
                   xdoc.Element(CmdConfigFile.XmlRoot)?
                       .Element(CmdConfigFile.XmlLogPluginWorkToDb)?
                       .Value,
                   out var flag)
                   && flag;

                foreach (var cmd in xdoc.Descendants(CmdConfigFile.XmlCommand))
                {
                    var code = cmd.Element(CmdConfigFile.XmlCode[0])?.Value;
                    if (string.IsNullOrEmpty(code))
                        continue;

                    var LogPluginWorkToDbFlag = xdoc.Element(CmdConfigFile.XmlRoot)?
                                                   .Element(CmdConfigFile.XmlLogPluginWorkToDb)?
                                                   .Value;

                    CommamdConfigDictionary[code] = new Dictionary<string, string>
                    {
                        { CmdConfigFile.XmlTab[0],         cmd.Element(CmdConfigFile.XmlTab[0])?.Value },
                        { CmdConfigFile.XmlName[0],        cmd.Element(CmdConfigFile.XmlName[0])?.Value },
                        { CmdConfigFile.XmlDescription[0], cmd.Element(CmdConfigFile.XmlDescription[0])?.Value },
                        { CmdConfigFile.XmlImage[0],       cmd.Element(CmdConfigFile.XmlImage[0])?.Value }
                    };
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Warning: ошибка чтения {CmdConfigFile.Name}: {ex.Message}");
            }
        }

        /// <summary>
        /// Создаёт минимальный config.xml в temp-папке, если его нет.
        /// </summary>
        private static void CreateConfigFile(string dllFolderPath)
        {
            if (!Directory.Exists(dllFolderPath))
                Directory.CreateDirectory(dllFolderPath);

            var cfg = Path.Combine(dllFolderPath, CmdConfigFile.Name);
            if (File.Exists(cfg))
                return;

            var root = new XElement(CmdConfigFile.XmlRoot,
                new XElement(CmdConfigFile.XmlCommand,
                    new XElement(CmdConfigFile.XmlCode[0], CmdConfigFile.XmlCode[1]),
                    new XElement(CmdConfigFile.XmlTab[0], CmdConfigFile.XmlTab[1]),
                    new XElement(CmdConfigFile.XmlName[0], CmdConfigFile.XmlName[1]),
                    new XElement(CmdConfigFile.XmlDescription[0], CmdConfigFile.XmlDescription[1]),
                    new XElement(CmdConfigFile.XmlImage[0], CmdConfigFile.XmlImage[1])));

            new XDocument(new XDeclaration("1.0", "utf-8", "yes"), root).Save(cfg);
        }

        #endregion

        #region Очистка устаревших temp-папок

        private void CleanOldTempFolders()
        {
            if (!Directory.Exists(TempDllFolderPath))
                return;

            foreach (var dir in Directory.GetDirectories(TempDllFolderPath)
                                         .Where(d => !d.Equals(_currentTempPluginFolder,
                                                               StringComparison.OrdinalIgnoreCase)))
            {
                TryDeleteDirectory(dir);
            }

            foreach (var file in Directory.GetFiles(TempDllFolderPath))
                TryDeleteFile(file);
        }

        private static void TryDeleteFile(string path)
        {
            try
            { File.Delete(path); }
            catch { /* ignore */ }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            { Directory.Delete(path, true); }
            catch { /* ignore */ }
        }

        #endregion
    }
}
