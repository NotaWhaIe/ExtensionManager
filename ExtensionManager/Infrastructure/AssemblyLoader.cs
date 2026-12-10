using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

namespace ExtensionManager.Infrastructure
{
    public sealed class AssemblyLoader
    {
        public const string SharedDirectoryName = "shared";
        private static readonly Dictionary<Assembly, AssemblyLoader> Loaders = new();
        private static readonly object Sync = new();
        private readonly string pluginFolder;
        private readonly string versionFolder;
        private readonly string sharedFolder;
        private readonly string sharedSource;

        static AssemblyLoader()
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolveDependency;
        }

        public AssemblyLoader(string pluginFolder, string versionFolder, string sharedSource)
        {
            this.pluginFolder = pluginFolder;
            this.versionFolder = versionFolder;
            this.sharedSource = sharedSource;
            sharedFolder = Path.Combine(Path.GetDirectoryName(pluginFolder), SharedDirectoryName);
        }

        public Assembly LoadPlugin(string dllFile)
        {
            const int assemblyManifestExpected = unchecked((int)0x80131018);
            AssemblyName identity;
            try
            {
                identity = AssemblyName.GetAssemblyName(dllFile);
            }
            catch (BadImageFormatException ex) when (ex.HResult == assemblyManifestExpected)
            {
                return null; // Нативный модуль без манифеста .NET.
            }

            // У уже запущенного .addin команды должны видеть статические поля, заполненные в OnStartup.
            var original = Path.Combine(versionFolder, dllFile.Substring(pluginFolder.Length + 1));
            var host = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => !a.IsDynamic &&
                a.GetName().FullName == identity.FullName && string.Equals(a.Location, original, StringComparison.OrdinalIgnoreCase));
            if (host != null && SameFileContents(original, dllFile))
                return host;
            return LoadFromSnapshot(dllFile);
        }

        private static bool SameFileContents(string original, string copy)
        {
            try
            {
                using var source = File.OpenRead(original);
                using var snapshot = File.OpenRead(copy);
                if (source.Length != snapshot.Length)
                    return false;
                using var hash = SHA256.Create();
                return hash.ComputeHash(source).SequenceEqual(hash.ComputeHash(snapshot));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return false;
            }
        }

        private Assembly LoadFromSnapshot(string path)
        {
            var assembly = Assembly.LoadFile(path);
            lock (Sync)
                Loaders[assembly] = this;
            return assembly;
        }

        private static Assembly ResolveDependency(object sender, ResolveEventArgs args)
        {
            AssemblyLoader loader;
            lock (Sync)
            {
                if (args.RequestingAssembly == null || !Loaders.TryGetValue(args.RequestingAssembly, out loader))
                    return null;
            }
            return loader.FindDependency(new AssemblyName(args.Name), Path.GetDirectoryName(args.RequestingAssembly.Location));
        }

        private Assembly FindDependency(AssemblyName requested, string requestingFolder)
        {
            var fileName = requested.Name + ".dll";
            var directories = new[] { requestingFolder, pluginFolder, sharedFolder };
            foreach (var directory in directories.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var path = Path.Combine(directory, fileName);
                try
                {
                    if (File.Exists(path) && Matches(requested, AssemblyName.GetAssemblyName(path)))
                        return LoadFromSnapshot(path);
                }
                catch (Exception ex) when (ex is BadImageFormatException || ex is IOException || ex is UnauthorizedAccessException)
                {
                    // Одноимённый неподходящий файл не исключает исправную DLL в другом каталоге копии.
                }
            }

            // Корень с правом на чтение по известному имени может быть недоступен для перечисления.
            if (sharedSource == null)
                return null;
            var source = Path.Combine(sharedSource, fileName);
            if (!File.Exists(source) || !Matches(requested, AssemblyName.GetAssemblyName(source)))
                return null;
            var local = Path.Combine(sharedFolder, fileName);
            lock (this)
            {
                Directory.CreateDirectory(sharedFolder);
                if (!File.Exists(local))
                {
                    var partial = Path.Combine(sharedFolder, Path.GetRandomFileName());
                    try
                    {
                        using (var input = File.OpenRead(source))
                        using (var output = File.Create(partial))
                            input.CopyTo(output);
                        if (!Matches(requested, AssemblyName.GetAssemblyName(partial)))
                            return null;
                        File.Move(partial, local);
                    }
                    finally { File.Delete(partial); }
                }
            }
            return Matches(requested, AssemblyName.GetAssemblyName(local)) ? LoadFromSnapshot(local) : null;
        }

        private static bool Matches(AssemblyName requested, AssemblyName candidate)
        {
            if (!string.Equals(requested.Name, candidate.Name, StringComparison.OrdinalIgnoreCase))
                return false;
            if (requested.Version != null && requested.Version != candidate.Version)
                return false;
            if (requested.CultureName != null && !string.Equals(requested.CultureName, candidate.CultureName, StringComparison.OrdinalIgnoreCase))
                return false;
            var token = requested.GetPublicKeyToken();
            return token == null || token.SequenceEqual(candidate.GetPublicKeyToken() ?? Array.Empty<byte>());
        }
    }
}
