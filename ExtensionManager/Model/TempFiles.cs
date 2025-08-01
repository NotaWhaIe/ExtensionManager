using System;
using System.IO;
using System.Windows.Forms;

namespace ExtensionManager.Model
{
    /// <summary>
    /// Класс для управления временными копиями файлов плагинов.
    /// Создает уникальные временные папки в %AppData% для безопасного копирования DLL-файлов плагинов.
    /// </summary>
    public class TempFiles
    {
        /// <summary>
        /// Корневая папка для всех «временных» копий плагинов:
        /// %AppData%\ExtensionManager\temp
        /// </summary>
        public string RootTempDirectory { get; }

        /// <summary>
        /// Фактическая папка с конкретным плагином, 
        /// например %AppData%\ExtensionManager\temp\Test2022_a25bab5f-ace7-45be-bca4-36a7490a5497
        /// </summary>
        public string TempDirectory { get; private set; }

        /// <summary>
        /// Инициализирует экземпляр TempFiles и создает корневую временную папку если она не существует.
        /// </summary>
        public TempFiles()
        {
            string appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string basePath = Path.Combine(appDataPath, Const.UserConfigFile.FolderName);
            RootTempDirectory = Path.Combine(basePath, "temp");

            // Создаем корневую временную папку если она отсутствует
            if (!Directory.Exists(RootTempDirectory))
                Directory.CreateDirectory(RootTempDirectory);
        }

        /// <summary>
        /// Создает временную копию указанной папки с плагинами.
        /// При размере папки более 50 МБ запрашивает подтверждение пользователя.
        /// </summary>
        /// <param name="sourceDirectory">Путь к исходной папке для копирования</param>
        public void CreateTemp(string sourceDirectory)
        {
            try
            {
                // Считаем размер исходной папки
                double totalBytes = GetDirectorySize(sourceDirectory);

                double totalMb = Math.Round(totalBytes / 1024.0 / 1024.0, 2);
                bool doCopy = true;

                // Запрашиваем подтверждение для больших папок
                if (totalMb > 50)
                {
                    var result = MessageBox.Show(
                        $"Размер папки {totalMb} MB. Загружать?",
                        "Подтверждение",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question
                    );
                    doCopy = result == DialogResult.Yes;
                }

                if (!doCopy)
                    return;

                // Генерируем новую подпапку с GUID для уникальности
                string plugName = new DirectoryInfo(sourceDirectory).Name;
                string newFolder = $"{plugName}_{Guid.NewGuid()}";
                string targetDir = Path.Combine(RootTempDirectory, newFolder);

                // Удаляем целевую папку если она уже существует
                if (Directory.Exists(targetDir))
                    Directory.Delete(targetDir, recursive: true);

                // Копируем всю структуру папок
                CopyDirectory(sourceDirectory, targetDir);

                TempDirectory = targetDir;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка создания временной папки: {ex.Message}");
            }
        }

        /// <summary>
        /// Рекурсивно копирует содержимое папки включая все подпапки и файлы.
        /// </summary>
        /// <param name="sourceDir">Исходная папка для копирования</param>
        /// <param name="destinationDir">Целевая папка назначения</param>
        private static void CopyDirectory(string sourceDir, string destinationDir)
        {
            Directory.CreateDirectory(destinationDir);

            // Копируем все файлы в папке
            foreach (var file in Directory.GetFiles(sourceDir))
            {
                string destFile = Path.Combine(destinationDir, Path.GetFileName(file));
                File.Copy(file, destFile, overwrite: true);
            }

            // Рекурсивно копируем все подпапки
            foreach (var dir in Directory.GetDirectories(sourceDir))
            {
                string destSub = Path.Combine(destinationDir, Path.GetFileName(dir));
                CopyDirectory(dir, destSub);
            }
        }

        /// <summary>
        /// Рекурсивно вычисляет общий размер папки в байтах включая все файлы и подпапки.
        /// </summary>
        /// <param name="path">Путь к папке для анализа размера</param>
        /// <returns>Размер папки в байтах</returns>
        private static long GetDirectorySize(string path)
        {
            long size = 0;

            // Суммируем размеры всех файлов в папке
            foreach (var file in Directory.GetFiles(path))
                size += new FileInfo(file).Length;

            // Рекурсивно добавляем размеры подпапок
            foreach (var dir in Directory.GetDirectories(path))
                size += GetDirectorySize(dir);

            return size;
        }
    }
}