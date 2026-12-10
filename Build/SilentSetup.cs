using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

namespace ExtensionManager.Setup
{
    internal static class SilentSetup
    {
        private static int Main(string[] args)
        {
            if (args.Length != 0) return 1639; // ERROR_INVALID_COMMAND_LINE

            var log = Path.Combine(Path.GetTempPath(), "ExtensionManager-Setup-" + Guid.NewGuid().ToString("N") + ".log");
            try
            {
                var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ExtensionManager", "InstallerCache", Package.Sha256);
                Directory.CreateDirectory(cache);
                var path = Path.Combine(cache, "Extension Manager.msi");

                // Keep the verified source readable and locked against writes for the whole install.
                // A stable source path also lets Windows Installer repair the product later.
                using (OpenPackage(path))
                using (var installer = Process.Start(new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, "msiexec.exe"),
                    WorkingDirectory = Environment.SystemDirectory,
                    Arguments = "/i \"" + path + "\" /qn /norestart MSIRESTARTMANAGERCONTROL=DisableShutdown /L*v \"" + log + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                }))
                {
                    installer.WaitForExit();
                    return installer.ExitCode;
                }
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(log, Environment.NewLine + ex.ToString()); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                return 1603; // ERROR_INSTALL_FAILURE
            }
        }

        private static FileStream OpenVerified(string path)
        {
            var file = File.OpenRead(path);
            try
            {
                using (var sha = SHA256.Create())
                {
                    var hash = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
                    if (hash == Package.Sha256) return file;
                }
                throw new InvalidDataException("Cached MSI checksum mismatch.");
            }
            catch { file.Dispose(); throw; }
        }

        private static FileStream OpenPackage(string path)
        {
            try { return OpenVerified(path); }
            catch (FileNotFoundException) { }
            catch (InvalidDataException) { }

            var stage = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("setup.msi"))
                    source.CopyTo(output);

                try
                {
                    if (File.Exists(path)) File.Replace(stage, path, null);
                    else File.Move(stage, path);
                }
                catch (IOException)
                {
                    // A concurrent setup may already have published and locked the same MSI.
                    if (!File.Exists(path)) throw;
                }
                return OpenVerified(path);
            }
            finally { File.Delete(stage); }
        }
    }
}
