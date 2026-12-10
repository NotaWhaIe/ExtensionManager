using System;
using System.IO;
using ExtensionManager.Infrastructure;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace ExtensionManager.Model
{
    internal static class TempFiles
    {
        // Загруженным DLL может потребоваться их копия и после переключения папки.
        internal const string Plugins = "plugins";
        internal const string Shared = AssemblyLoader.SharedDirectoryName;

        private static FileStream OpenSession()
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Const.UserConfigFile.FolderName, "temp");
            Directory.CreateDirectory(root);
            foreach (var directory in Directory.GetDirectories(root, "session-*"))
            {
                try
                {
                    using (File.Open(Path.Combine(directory, ".lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                    Directory.Delete(directory, true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            var session = Directory.CreateDirectory(Path.Combine(root, "session-" + Path.GetRandomFileName()));
            return File.Open(Path.Combine(session.FullName, ".lock"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        }

        public static string CreateTemp(string versionFolder, IWin32Window owner, out string sharedSource)
        {
            sharedSource = null;
            var files = new DirectoryInfo(versionFolder).GetFiles("*", SearchOption.AllDirectories)
                .Select(file => (File: file, Relative: Path.Combine(Plugins, file.FullName.Substring(versionFolder.Length + 1)), Shared: false)).ToList();
            var parent = Directory.GetParent(versionFolder);
            if (parent != null)
            {
                try
                {
                    files.AddRange(parent.GetFiles("*.dll").Select(file => (file, Path.Combine(Shared, file.Name), true)));
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // При праве на проход без просмотра каталога запрашиваем зависимость по имени.
                    sharedSource = parent.FullName;
                }
            }
            var size = files.Sum(file => file.File.Length);
            if (size > 50L * 1024 * 1024 && MessageBox.Show(owner,
                $"Размер папки {size / 1048576.0:F1} МБ. Загрузить плагины?", "Подтверждение",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return null;

            var session = HostSession.GetCacheDirectory(OpenSession);
            var staging = Directory.CreateDirectory(Path.Combine(session, Path.GetRandomFileName())).FullName;
            try
            {
                // Повторная загрузка тех же файлов использует тот же путь в AppDomain.
                using var hash = SHA256.Create();
                using var manifest = new MemoryStream();
                using var writer = new BinaryWriter(manifest, Encoding.UTF8, true);
                writer.Write(versionFolder.ToUpperInvariant());
                Directory.CreateDirectory(Path.Combine(staging, Plugins));
                foreach (var directory in Directory.GetDirectories(versionFolder, "*", SearchOption.AllDirectories)
                    .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
                {
                    var relative = directory.Substring(versionFolder.Length + 1);
                    writer.Write(relative);
                    Directory.CreateDirectory(Path.Combine(staging, Plugins, relative));
                }
                foreach (var file in files.OrderBy(f => f.Relative, StringComparer.OrdinalIgnoreCase))
                {
                    var destination = Path.Combine(staging, file.Relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    try
                    {
                        using var input = File.OpenRead(file.File.FullName);
                        using var output = File.Create(destination);
                        input.CopyTo(output);
                    }
                    catch (Exception ex) when (file.Shared && (ex is IOException || ex is UnauthorizedAccessException))
                    {
                        File.Delete(destination);
                        sharedSource = parent.FullName;
                        continue;
                    }
                    writer.Write(file.Relative);
                    using var stream = File.OpenRead(destination);
                    writer.Write(hash.ComputeHash(stream));
                }
                // При неполной копии общих DLL содержимое зависимостей между загрузками может измениться.
                if (sharedSource != null)
                    writer.Write(Guid.NewGuid().ToByteArray());
                writer.Flush();
                manifest.Position = 0;
                var key = Convert.ToBase64String(hash.ComputeHash(manifest)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                var snapshot = Path.Combine(session, key);
                if (!Directory.Exists(snapshot))
                {
                    try { Directory.Move(staging, snapshot); }
                    catch (IOException) when (Directory.Exists(snapshot)) { }
                }
                return Path.Combine(snapshot, Plugins);
            }
            finally
            {
                if (Directory.Exists(staging))
                    Directory.Delete(staging, true);
            }
        }
    }
}
