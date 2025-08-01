using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ExtensionManager.Infrastructure;
using ExtensionManager.Model;
using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using static ExtensionManager.Model.Const;

namespace ExtensionManager.ViewModel
{
    /// <summary>
    /// Управляет загрузкой, обнаружением и выполнением команд Revit из DLL-файлов.
    /// Сканирует папки с плагинами, создает словарь команд по вкладкам и обеспечивает их выполнение.
    /// </summary>
    public class CommandManager
    {
        /// <summary>Приложение Revit для выполнения команд</summary>
        public UIApplication UiApp { get; set; }

        /// <summary>Все загруженные типы команд из сборок</summary>
        public List<Type> AllTypes = new List<Type>();

        /// <summary>Все найденные команды с метаданными</summary>
        public List<Command> AllCommands = new List<Command>();

        /// <summary>Словарь команд, сгруппированных по названиям вкладок</summary>
        public Dictionary<string, List<Command>> CommandsDictionary = new Dictionary<string, List<Command>>();

        /// <summary>Путь к папке с DLL-файлами плагинов</summary>
        public string FolderDllPath { get; set; }

        /// <summary>Текущий путь к обрабатываемой папке</summary>
        public string FolderPath { get; set; }

        /// <summary>Внешнее событие для выполнения команд в контексте Revit</summary>
        public ExternalEvent ExternalEvent { get; set; }

        /// <summary>Менеджер конфигурации для получения настроек команд</summary>
        public ConfigManager ConfigManager { get; set; }

        /// <summary>
        /// Инициализирует менеджер команд и загружает команды из указанной папки.
        /// </summary>
        /// <param name="uiApp">Приложение Revit</param>
        /// <param name="folderDllPath">Путь к папке с DLL</param>
        /// <param name="folderPath">Путь к обрабатываемой папке</param>
        /// <param name="commandConfigManager">Менеджер конфигурации</param>
        public CommandManager(UIApplication uiApp, string folderDllPath, string folderPath, ConfigManager commandConfigManager)
        {
            UiApp = uiApp;
            FolderDllPath = folderDllPath;
            FolderPath = folderPath;
            ConfigManager = commandConfigManager;

            // Загружаем команды из сборок
            GetExternalCommandsFromAssembly(FolderDllPath, FolderPath);

            // Создаем обработчик внешних событий
            var eventHandler = new Handler(this);
            ExternalEvent = ExternalEvent.Create(eventHandler);
        }

        /// <summary>
        /// Обновляет список команд из указанной папки.
        /// Очищает все существующие данные и загружает заново.
        /// </summary>
        /// <param name="folderPath">Новый путь к папке для сканирования</param>
        public void Refresh(string folderPath)
        {
            // Очищаем все коллекции
            AllTypes.Clear();
            AllCommands.Clear();
            CommandsDictionary.Clear();
            FolderPath = folderPath;

            // Заново загружаем команды
            GetExternalCommandsFromAssembly(FolderDllPath, FolderPath);

            // Пересоздаем обработчик событий
            var eventHandler = new Handler(this);
            ExternalEvent = ExternalEvent.Create(eventHandler);
        }

        /// <summary>
        /// Находит команду по её коду (FullName типа) среди всех загруженных команд.
        /// </summary>
        public Command FindCommand(string commandCode)
        {
            if (string.IsNullOrEmpty(commandCode))
                return null;

            return AllCommands
                .FirstOrDefault(c => string.Equals(c.CmdCode, commandCode, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Выполняет команду по её коду.
        /// Находит тип команды, создает экземпляр и запускает выполнение.
        /// </summary>
        /// <param name="commandCode">Код команды (FullName типа)</param>
        public void RunCommand(string commandCode)
        {
            // Находим модель команды
            var commandInfo = FindCommand(commandCode);
            if (commandInfo == null)
            {
                TaskDialog.Show("Ошибка", $"Команда с кодом '{commandCode}' не найдена.");
                return;
            }

            // Создаем экземпляр IExternalCommand по типу
            var commandType = AllTypes.FirstOrDefault(x => x.FullName == commandCode);
            if (commandType == null)
            {
                TaskDialog.Show("Ошибка", $"Тип команды '{commandCode}' не найден.");
                return;
            }

            var commandInstance = (IExternalCommand)Activator.CreateInstance(commandType);

            // Подготовка данных и выполнений команды
            ExternalCommandData commandData = Create(UiApp);
            string message = string.Empty;
            ElementSet elements = null;

            // Выполняем команду и обрабатываем результат
            Result result = commandInstance.Execute(commandData, ref message, elements);
            if (result != Result.Succeeded)
            {
                TaskDialog.Show("Ошибка", message);
            }
        }

        /// <summary>
        /// Создает экземпляр ExternalCommandData используя рефлексию для доступа к непубличному конструктору.
        /// </summary>
        /// <param name="uiApplication">Приложение Revit для привязки к данным команды</param>
        /// <returns>Настроенный экземпляр ExternalCommandData</returns>
        public ExternalCommandData Create(UIApplication uiApplication)
        {
            // Находим тип ExternalCommandData и его непубличный конструктор
            Type externalCommandDataType = typeof(ExternalCommandData);
            ConstructorInfo constructor = externalCommandDataType
                .GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault();

            if (constructor is null)
                throw new InvalidOperationException("Не удалось найти конструктор ExternalCommandData.");

            // Создаем и настраиваем ExternalCommandData
            var data = (ExternalCommandData)constructor.Invoke(null);
            PropertyInfo applicationProperty = externalCommandDataType.GetProperty(
                PropertyNames.Application,
                BindingFlags.Public | BindingFlags.Instance);

            if (applicationProperty == null || !applicationProperty.CanWrite)
                throw new InvalidOperationException("Не удалось установить свойство Application.");

            applicationProperty.SetValue(data, uiApplication);
            return data;
        }

        /// <summary>
        /// Загружает все команды IExternalCommand из DLL-файлов в указанной папке и подпапках.
        /// </summary>
        /// <param name="folderDllPath">Базовый путь к папке с DLL</param>
        /// <param name="folderPath">Путь к сканируемой папке</param>
        private void GetExternalCommandsFromAssembly(string folderDllPath, string folderPath)
        {
            try
            {
                // Собираем все DLL-файлы из папки и подпапок
                var dllFiles = Directory.GetFiles(folderPath, "*.dll");
                var subFolders = Directory.GetDirectories(folderPath);
                foreach (var sub in subFolders)
                {
                    dllFiles = dllFiles.Concat(Directory.GetFiles(sub, "*.dll")).ToArray();
                }

                // Обрабатываем каждый DLL-файл
                foreach (var dllFile in dllFiles)
                {
                    var assembly = new AssemblyLoader().LoadAssemblyWithDependencies(folderDllPath, dllFile);
                    var externalCommands = assembly.GetTypes()
                        .Where(t => typeof(IExternalCommand).IsAssignableFrom(t) && !t.IsAbstract);

                    AllTypes.AddRange(externalCommands);

                    // Заполняем словарь команд для каждого найденного типа
                    foreach (var type in externalCommands)
                        FillCommandsDictionaryAndList(type, assembly);
                }

                // Сортируем словарь команд
                SortCommandsDictionary();
            }
            catch
            {
                // Игнорируем ошибки загрузки
            }
        }

        /// <summary>
        /// Создает объект Command из типа и добавляет его в словарь команд по вкладкам.
        /// Получает метаданные из конфигурации или статических свойств типа.
        /// </summary>
        /// <param name="type">Тип команды для обработки</param>
        /// <param name="assembly">Сборка содержащая тип команды</param>
        private void FillCommandsDictionaryAndList(Type type, Assembly assembly)
        {
            string commandName, tabName, commandDescription, commandImage;

            // Получаем метаданные из конфигурации или статических свойств
            if (ConfigManager.CommamdConfigDictionary.TryGetValue(type.FullName, out var cfg))
            {
                commandName = cfg[CmdConfigFile.XmlName[0]];
                tabName = cfg[CmdConfigFile.XmlTab[0]];
                commandDescription = cfg[CmdConfigFile.XmlDescription[0]];
                commandImage = cfg[CmdConfigFile.XmlImage[0]];
            }
            else
            {
                commandName = type.GetProperty(DllFields.Name, BindingFlags.Public | BindingFlags.Static)
                    ?.GetValue(null)?.ToString();
                tabName = type.GetProperty(DllFields.TabName, BindingFlags.Public | BindingFlags.Static)
                    ?.GetValue(null)?.ToString();
                commandDescription = type.GetProperty(DllFields.Description, BindingFlags.Public | BindingFlags.Static)
                    ?.GetValue(null)?.ToString();
                commandImage = type.GetProperty(DllFields.Image, BindingFlags.Public | BindingFlags.Static)
                    ?.GetValue(null)?.ToString();
            }

            // Пропускаем команды без указания вкладки
            if (string.IsNullOrEmpty(tabName))
                return;

            // Загружаем изображение команды
            Image image = Properties.Resources.imgPlaceholder;
            if (ConfigManager.CommamdConfigDictionary.ContainsKey(type.FullName))
            {
                // Загружаем изображение из файла конфигурации
                var path = Path.Combine(FolderPath, CmdConfigFile.ImageFolderName, commandImage);
                if (File.Exists(path))
                {
                    try
                    {
                        using var ms = new MemoryStream(File.ReadAllBytes(path));
                        image = Image.FromStream(ms);
                    }
                    catch { }
                }
            }
            else if (!string.IsNullOrEmpty(commandImage))
            {
                // Загружаем изображение из ресурсов сборки
                using var stream = assembly.GetManifestResourceStream(commandImage);
                if (stream != null)
                    image = Image.FromStream(stream);
            }

            // Создаем объект команды и добавляем в коллекции
            var command = new Command(type.FullName, commandName, commandDescription, image);
            AllCommands.Add(command);

            // Добавляем команду во все указанные вкладки (разделенные символом |)
            foreach (var tab in tabName.Split('|'))
            {
                if (!CommandsDictionary.ContainsKey(tab))
                    CommandsDictionary[tab] = new List<Command>();
                CommandsDictionary[tab].Add(command);
            }
        }

        /// <summary>
        /// Сортирует словарь команд по названиям вкладок и команд внутри каждой вкладки по алфавиту.
        /// </summary>
        private void SortCommandsDictionary()
        {
            CommandsDictionary = CommandsDictionary
                .OrderBy(p => p.Key)
                .ToDictionary(p => p.Key, p => p.Value.OrderBy(c => c.CmdName).ToList());
        }
    }
}
