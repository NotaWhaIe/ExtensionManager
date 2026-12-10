namespace ExtensionManager.Model
{
    public static class Const
    {
        public static class DllFields
        {
            public static string Name = "IS_NAME";
            public static string TabName = "IS_TAB_NAME";
            public static string Description = "IS_DESCRIPTION";
            public static string Image = "IS_IMAGE";
        }
        public static class UserConfigFile
          {
            public static string FolderName = "ExtensionManager";
            public static string Name = "userConfig.xml";
            public static string XmlSettings = "Settings";
            public static string XmlFolderPath = "FolderPath";
            public static string XmlExceptionTabs = "ExceptionTabs";
            public static string XmlPost = "Post";// Прописываем права доступа:
            public static string DefaultPost = "user";// Устанавливается по умолчанию для всех пользователей при установке
            public static string ManagerPost = "admin";
            public static string XmlLogPluginWorkToDb = "LogPluginWorkToDb";  // Управление логированием запуска плагина в BD
            public static bool DefaultLogPluginWorkToDb = true;// Устанавливается по умолчанию для всех пользователей при установке
            public static string NotLogPluginWorkToDb = "false";// Нужно самостоятельно в userConfig.xml поменять, чтоб информация о запущенных плагинах не записывалась в BD
            public static string DefaultFolderDllPath = @"\\krost.local\files\Файлообмен\Никифоров\Revit_PlugIns";
        }
        public static class CmdConfigFile
        {
            public static string ImageFolderName = "img";
            public static string Name = "config.xml";
            public static string XmlRoot = "Commands";
            public static string XmlCommand = "Command";
            public static string[] XmlCode = { "CmdCode",  "Имя проекта.Имя класса"};
            public static string[] XmlTab = { "CmdTab", "Название вкладки" };
            public static string[] XmlName = { "CmdName", "Имя для отображения" };
            public static string[] XmlDescription = { "CmdDescription", "Описание команды" };
            public static string[] XmlImage = { "CmdImage", "image.png" };
            public static string XmlLogPluginWorkToDb = "LogPluginWorkToDb";  // Управление логированием запуска плагина в BD
        }
        public static class Ui
        {
            public const string PluginsList = "Список плагинов в папке:";
            public const string ConfigureTabs = "Настроить вкладки";
            public const string OK = "OK";
        }
    }
}
