using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ExtensionManager.Infrastructure;
using ExtensionManager.Model;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using static ExtensionManager.Model.Const;

namespace ExtensionManager.ViewModel
{
    /// <summary>
    /// Управляет загрузкой, обнаружением и выполнением команд Revit из DLL-файлов.
    /// Сканирует папки с плагинами, создает словарь команд по вкладкам и обеспечивает их выполнение.
    /// </summary>
    public class CommandManager
    {
        /// <summary>Все загруженные типы команд из сборок</summary>
        public List<Type> AllTypes = new List<Type>();

        /// <summary>Все найденные команды с метаданными</summary>
        public List<Command> AllCommands = new List<Command>();

        /// <summary>Словарь команд, сгруппированных по названиям вкладок</summary>
        public Dictionary<string, List<Command>> CommandsDictionary = new Dictionary<string, List<Command>>();

        private readonly AssemblyLoader loader;
        internal string FolderPath { get; }
        public ConfigManager ConfigManager { get; }

        private CommandManager(string folderPath, string sharedSource, ConfigManager config)
        {
            loader = new AssemblyLoader(folderPath, config.VersionedFolderDllPath, sharedSource);
            FolderPath = folderPath;
            ConfigManager = config;
        }

        public static Result Load(UIApplication uiApp, out CommandManager manager, ref string message,
            IWin32Window owner = null, bool chooseFolder = false)
        {
            manager = null;
            try
            {
                var settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    UserConfigFile.FolderName, UserConfigFile.Name);
                var config = new ConfigManager(uiApp.Application.VersionNumber, settingsPath);
                var activeFolder = WindowManager.ActiveFolder;
                if (!config.SelectSource(chooseFolder, owner, activeFolder))
                    return Result.Cancelled;

                var folder = TempFiles.CreateTemp(config.VersionedFolderDllPath, owner, out var sharedSource);
                if (folder == null)
                    return Result.Cancelled;
                config.GetDllSettings(folder);

                var candidate = new CommandManager(folder, sharedSource, config);
                var errors = candidate.DiscoverCommands(out bool inspectedAnyCommand);
                if (errors.Count > 0)
                {
                    var details = string.Join(Environment.NewLine, errors.Distinct());
                    if (!inspectedAnyCommand)
                        throw new InvalidDataException(details);
                    MessageBox.Show(owner, details, "Часть плагинов не загружена",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }

                if (chooseFolder || activeFolder == null)
                    config.CommitFolder();
                manager = candidate;
                try
                {
                    PluginStatisticsService.Initialize(config.FolderDllPath, config.TotalLogPluginWorkToDb && config.LogPluginWorkToDb);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(owner, ex.Message, "Плагины загружены. Статистика недоступна",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = $"Не удалось загрузить папку плагинов. {ex.Message}";
                return Result.Failed;
            }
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

        public void RunCommand(UIApplication app, string commandCode)
        {
            // ExternalEvent supplies a UIApplication, while IExternalCommand requires ExternalCommandData.
            using var data = (ExternalCommandData)Activator.CreateInstance(typeof(ExternalCommandData), nonPublic: true);
            data.Application = app;
            data.View = app.ActiveUIDocument?.ActiveView;
            data.JournalData = new Dictionary<string, string>();
            using var elements = new ElementSet();
            string message = string.Empty;
            var result = RunCommand(commandCode, data, ref message, elements);
            if (result == Result.Failed)
                TaskDialog.Show("Ошибка", string.IsNullOrWhiteSpace(message) ? "Плагин сообщил об ошибке." : message);
            else if (result == Result.Cancelled && !string.IsNullOrWhiteSpace(message))
                TaskDialog.Show("Команда отменена", message);
        }

        internal Result RunCommand(string commandCode, ExternalCommandData data, ref string message, ElementSet elements)
        {
            var commandInfo = FindCommand(commandCode);
            if (commandInfo == null)
            {
                message = $"Команда с кодом '{commandCode}' не найдена.";
                return Result.Failed;
            }

            // Создаем экземпляр IExternalCommand по типу
            var commandType = AllTypes.FirstOrDefault(x => x.FullName == commandCode);
            if (commandType == null)
            {
                message = $"Тип команды '{commandCode}' не найден.";
                return Result.Failed;
            }

            var commandInstance = (IExternalCommand)Activator.CreateInstance(commandType);

            return commandInstance.Execute(data, ref message, elements);
        }

        /// <summary>
        /// Загружает все команды IExternalCommand из DLL-файлов в указанной папке и подпапках.
        /// </summary>
        private List<string> DiscoverCommands(out bool inspectedAnyCommand)
        {
            inspectedAnyCommand = false;
            var errors = new List<string>();
            var directories = new[] { FolderPath }.Concat(Directory.GetDirectories(FolderPath));
            foreach (var directory in directories)
            {
                foreach (var file in Directory.GetFiles(directory, "*.dll"))
                {
                    var name = file.Substring(FolderPath.Length + 1);
                    try
                    {
                        var assembly = loader.LoadPlugin(file);
                        if (assembly == null)
                            continue;
                        Type[] types;
                        try
                        {
                            types = assembly.GetTypes();
                        }
                        catch (ReflectionTypeLoadException ex)
                        {
                            types = ex.Types;
                            foreach (var error in ex.LoaderExceptions.Where(error => error != null))
                                errors.Add($"{name}: {error.Message}");
                        }
                        foreach (var type in types.Where(t => t != null && !t.IsAbstract && typeof(IExternalCommand).IsAssignableFrom(t)))
                        {
                            AllTypes.Add(type);
                            try
                            {
                                FillCommandsDictionaryAndList(type, assembly);
                                // Команды без вкладки также доступны в списке для настройки config.xml.
                                inspectedAnyCommand = true;
                            }
                            catch (Exception ex)
                            {
                                errors.Add($"{name} ({type.FullName}): {ex.GetBaseException().Message}");
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"{name}: {ex.GetBaseException().Message}");
                    }
                }
            }
            SortCommandsDictionary();
            return errors;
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
            if (!string.IsNullOrWhiteSpace(commandImage) && ConfigManager.CommamdConfigDictionary.ContainsKey(type.FullName))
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
            else if (!string.IsNullOrWhiteSpace(commandImage))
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
            foreach (var tab in tabName.Split('|').Select(name => name.Trim()).Where(name => name.Length > 0).Distinct())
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
