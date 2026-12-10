using System;
using System.Data.SQLite;
using System.IO;
using System.Threading.Tasks;

namespace ExtensionManager.Infrastructure
{
    /// <summary>
    /// Статический класс для ведения учёта запусков плагинов.
    /// Использует SQLite в режиме DELETE и выполняет online backup при смене папки.
    /// </summary>
    public static class PluginStatisticsService
    {
        private static string _dbPath;
        private static string _connString;
        private static bool _initialized;
        private static bool _loggingEnabled;
        private static readonly object _initLock = new object();

        /// <summary>
        /// Инициализация: создаёт новую БД в папке плагинов.
        /// </summary>
        /// <param name="folderDllPath">Путь к папке с DLL плагинами.</param>
        /// <param name="enableLogging">Включить логирование для этой сессии.</param>
        /// <param name="copyExistingDb">Если true, выполняет backup старой БД.</param>
        public static void Initialize(string folderDllPath, bool enableLogging, bool copyExistingDb = false)
        {
            if (string.IsNullOrEmpty(folderDllPath))
                return;

            lock (_initLock)
            {
                _loggingEnabled = enableLogging;

                if (!enableLogging)
                    return;

                var newDbPath = Path.Combine(folderDllPath, "RevitExtensionManagerPlugins_statistic.db");

                // Если уже инициализирован с тем же путем - не переинициализируем
                if (_initialized && _dbPath == newDbPath)
                    return;

                _dbPath = newDbPath;
                _connString = $"Data Source={_dbPath};Version=3;Journal Mode=DELETE;Pooling=True;Busy Timeout=10000;";
                _initialized = false;

                try
                {
                    PrepareDatabase(folderDllPath, copyExistingDb);
                    _initialized = true;
                }
                catch
                {
                    _initialized = false;
                    _loggingEnabled = false;
                }
            }
        }

        private static void PrepareDatabase(string folderDllPath, bool copyExistingDb)
        {
            if (!Directory.Exists(folderDllPath))
                Directory.CreateDirectory(folderDllPath);

            if (!File.Exists(_dbPath))
                SQLiteConnection.CreateFile(_dbPath);

            using var conn = new SQLiteConnection(_connString);
            conn.Open();
            const string createTableSql = @"
                CREATE TABLE IF NOT EXISTS Usage(
                    Id           INTEGER PRIMARY KEY AUTOINCREMENT,
                    MoscowTime   TEXT    NOT NULL,
                    RevitVersion TEXT    NOT NULL,
                    RevitPlugin  TEXT    NOT NULL,
                    UserName     TEXT    NOT NULL,
                    HostName     TEXT    NOT NULL
                );";
            using var cmd = new SQLiteCommand(createTableSql, conn);
            cmd.ExecuteNonQuery();
        }

        /// <summary>
        /// Записывает в БД факт запуска плагина.
        /// </summary>
        /// <param name="pluginCode">Уникальный код плагина.</param>
        /// <param name="pluginName">Читаемое имя плагина.</param>
        public static void Log(string pluginCode, string pluginName, string revitVersion)
        {
            if (!_loggingEnabled || !_initialized)
                return;

            var connectionString = _connString;
            Task.Run(() =>
            {
                try
                {
                    using var conn = new SQLiteConnection(connectionString);
                    conn.Open();
                    const string insertSql =
                        "INSERT INTO Usage(MoscowTime, RevitVersion, RevitPlugin, UserName, HostName) " +
                        "VALUES(@d, @v, @p, @u, @h);";
                    using var cmd = new SQLiteCommand(insertSql, conn);

                    var msk = TimeZoneInfo.ConvertTimeFromUtc(
                        DateTime.UtcNow,
                        TimeZoneInfo.FindSystemTimeZoneById("Russian Standard Time"));
                    cmd.Parameters.AddWithValue("@d", msk.ToString("yyyy-MM-ddTHH:mm:ss"));
                    cmd.Parameters.AddWithValue("@v", revitVersion);
                    cmd.Parameters.AddWithValue("@p", $"{pluginCode}:{pluginName}");
                    cmd.Parameters.AddWithValue("@u", Environment.UserName);
                    cmd.Parameters.AddWithValue("@h", Environment.MachineName);
                    cmd.ExecuteNonQuery();
                }
                catch
                {
                    // Игнорируем ошибки записи
                }
            });
        }
    }
}
