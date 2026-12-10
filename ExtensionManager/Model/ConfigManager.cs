using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Linq;
using static ExtensionManager.Model.Const;

namespace ExtensionManager.Model
{
    public class ConfigManager
    {
        private readonly string version;
        private readonly string userConfigPath;
        private readonly string savedFolder;
        private bool folderPicked;
        public string FolderDllPath { get; private set; }
        public string VersionedFolderDllPath => GetVersionFolder(FolderDllPath);
        public string Post { get; private set; }
        public bool IsAdministrator => string.Equals(Post, UserConfigFile.ManagerPost, StringComparison.OrdinalIgnoreCase);
        public bool LogPluginWorkToDb { get; }
        public bool TotalLogPluginWorkToDb { get; private set; }
        public HashSet<string> HiddenTabs { get; private set; }
        public Dictionary<string, Dictionary<string, string>> CommamdConfigDictionary { get; } = new();

        public ConfigManager(string version, string userConfigPath)
        {
            this.version = version;
            this.userConfigPath = userConfigPath;
            var settings = File.Exists(userConfigPath)
                ? XDocument.Load(userConfigPath).Element(UserConfigFile.XmlSettings)
                    ?? throw new InvalidDataException($"Некорректный файл настроек: {userConfigPath}")
                : new XElement(UserConfigFile.XmlSettings);

            savedFolder = (string)settings.Element(UserConfigFile.XmlFolderPath);
            FolderDllPath = string.IsNullOrWhiteSpace(savedFolder) ? UserConfigFile.DefaultFolderDllPath : savedFolder;
            Post = (string)settings.Element(UserConfigFile.XmlPost) ?? UserConfigFile.DefaultPost;
            LogPluginWorkToDb = bool.TryParse((string)settings.Element(UserConfigFile.XmlLogPluginWorkToDb), out var log)
                ? log : UserConfigFile.DefaultLogPluginWorkToDb;
            var hidden = (string)settings.Element(UserConfigFile.XmlExceptionTabs) ?? string.Empty;
            HiddenTabs = ParseHiddenTabs(hidden);
        }

        private static HashSet<string> ParseHiddenTabs(string value) =>
            new HashSet<string>((value ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(name => name.Trim()), StringComparer.Ordinal);

        public bool IsTabAvailable(string name) => IsAdministrator ||
            !(name.Contains("#") || string.Equals(name, "BIM", StringComparison.OrdinalIgnoreCase));

        // Старые файлы настроек также могут содержать путь с годом.
        internal static string ResolveBaseFolder(string selectedPath, string version)
        {
            var directory = new DirectoryInfo(selectedPath);
            return directory.Name == version && directory.Parent != null
                ? directory.Parent.FullName : directory.FullName;
        }

        private string GetVersionFolder(string root)
        {
            var directory = new DirectoryInfo(root);
            // Сетевой ресурс может сам называться годом и не иметь доступной родительской папки.
            if (directory.Parent == null && directory.Name == version)
                return directory.FullName.TrimEnd(Path.DirectorySeparatorChar);
            return Path.Combine(directory.FullName, version);
        }

        public bool SelectSource(bool chooseFolder, IWin32Window owner)
            => SelectSource(chooseFolder, owner, null);

        internal bool SelectSource(bool chooseFolder, IWin32Window owner, string activeFolder)
        {
            if (!chooseFolder && activeFolder != null)
            {
                FolderDllPath = activeFolder;
                if (!Directory.Exists(VersionedFolderDllPath))
                    throw new DirectoryNotFoundException($"Папка для Revit {version} недоступна: {VersionedFolderDllPath}");
                return true;
            }

            // Недоступный или некорректный сохранённый путь можно заменить через диалог.
            if (!chooseFolder)
            {
                try
                {
                    var root = ResolveBaseFolder(FolderDllPath, version);
                    if (Directory.Exists(GetVersionFolder(root)))
                    {
                        FolderDllPath = root;
                        return true;
                    }
                }
                catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
                {
                    // Некорректный сохранённый путь пользователь может заменить в диалоге.
                }
            }

            var selected = activeFolder ?? FolderDllPath;
            while ((selected = PluginFolderPicker.Choose(owner, selected, version)) != null)
            {
                var root = ResolveBaseFolder(selected, version);
                var source = GetVersionFolder(root);
                if (Directory.Exists(source))
                {
                    FolderDllPath = root;
                    folderPicked = true;
                    return true;
                }
                MessageBox.Show(owner, $"Папка для Revit {version} недоступна:\n{source}",
                    "Выбор папки плагинов", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            return false;
        }

        public void CommitFolder()
        {
            if (folderPicked || !string.Equals(savedFolder, FolderDllPath, StringComparison.OrdinalIgnoreCase))
                SaveUserSetting(UserConfigFile.XmlFolderPath, _ => FolderDllPath, onlyIfFolderUnchanged: !folderPicked);
        }

        public void SetTabVisible(string name, bool visible)
        {
            // Сохраняем одну галочку с учётом изменений из другого сеанса Revit.
            string value = SaveUserSetting(UserConfigFile.XmlExceptionTabs, current =>
            {
                var hidden = ParseHiddenTabs(current);
                if (visible) hidden.Remove(name);
                else hidden.Add(name);
                return string.Join(";", hidden.OrderBy(tab => tab, StringComparer.Ordinal));
            });
            HiddenTabs = ParseHiddenTabs(value);
        }

        public void SetAdministrator(bool enabled)
        {
            Post = SaveUserSetting(UserConfigFile.XmlPost, _ => enabled ? UserConfigFile.ManagerPost : UserConfigFile.DefaultPost);
        }

        private string SaveUserSetting(string name, Func<string, string> change, bool onlyIfFolderUnchanged = false)
        {
            // Несколько версий Revit используют один XML. Меняем только подтверждённое поле.
            using var mutex = new Mutex(false, @"Local\ExtensionManager.UserConfig");
            try { mutex.WaitOne(); }
            catch (AbandonedMutexException) { } // Предыдущий процесс завершился. Блокировка получена.
            var temporary = userConfigPath + "." + Guid.NewGuid() + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(userConfigPath));
                var exists = File.Exists(userConfigPath);
                var settings = exists ? XElement.Load(userConfigPath) : new XElement(UserConfigFile.XmlSettings,
                    new XElement(UserConfigFile.XmlFolderPath, FolderDllPath),
                    new XElement(UserConfigFile.XmlExceptionTabs, string.Empty),
                    new XElement(UserConfigFile.XmlPost, Post),
                    new XElement(UserConfigFile.XmlLogPluginWorkToDb, LogPluginWorkToDb));
                string current = (string)settings.Element(name);
                if (exists && onlyIfFolderUnchanged && !string.Equals(current, savedFolder, StringComparison.OrdinalIgnoreCase))
                    return current;
                string value = change(current);
                if (exists && current == value)
                    return value;
                settings.SetElementValue(name, value);
                new XDocument(settings).Save(temporary);
                if (exists)
                    File.Replace(temporary, userConfigPath, null);
                else
                    File.Move(temporary, userConfigPath);
                return value;
            }
            finally
            {
                mutex.ReleaseMutex();
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }

        public void GetDllSettings(string pluginFolder)
        {
            var path = Path.Combine(pluginFolder, CmdConfigFile.Name);
            if (!File.Exists(path))
                return;
            var xml = XDocument.Load(path);
            TotalLogPluginWorkToDb = bool.TryParse((string)xml.Root?.Element(CmdConfigFile.XmlLogPluginWorkToDb), out var log) && log;
            foreach (var cmd in xml.Descendants(CmdConfigFile.XmlCommand))
            {
                var code = (string)cmd.Element(CmdConfigFile.XmlCode[0]);
                if (string.IsNullOrEmpty(code))
                    continue;
                CommamdConfigDictionary[code] = new Dictionary<string, string>
                {
                    [CmdConfigFile.XmlTab[0]] = (string)cmd.Element(CmdConfigFile.XmlTab[0]),
                    [CmdConfigFile.XmlName[0]] = (string)cmd.Element(CmdConfigFile.XmlName[0]),
                    [CmdConfigFile.XmlDescription[0]] = (string)cmd.Element(CmdConfigFile.XmlDescription[0]),
                    [CmdConfigFile.XmlImage[0]] = (string)cmd.Element(CmdConfigFile.XmlImage[0])
                };
            }
        }
    }
}
