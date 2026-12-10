using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace ExtensionManager.Infrastructure
{
    internal static class LogicLoader
    {
        private const string LogicName = "ExtensionManager.Logic";
        private static readonly Assembly Host = typeof(LogicLoader).Assembly;
        private static readonly string Folder = Path.GetDirectoryName(Host.Location);
        private static readonly string Source = Path.Combine(Folder, LogicName + ".dll");
        private static readonly Dictionary<string, Generation> Generations = new();
        private static readonly Dictionary<string, Assembly> Images = new();
        private static readonly HashSet<Assembly> Owners = new();
        private static readonly string[] Commands = { "ExtensionManager", "RepeatLastCommand", "AllCommandsInFolder" };
        private static string activeHash;

        static LogicLoader() => AppDomain.CurrentDomain.AssemblyResolve += Resolve;

        internal static Version InstalledVersion()
        {
            try { return AssemblyName.GetAssemblyName(Source).Version; }
            catch (Exception ex) { Trace.WriteLine(ex); return Host.GetName().Version; }
        }

        private sealed class Generation
        {
            internal Assembly Assembly;
            internal readonly Dictionary<string, ConstructorInfo> Entries = new();
        }

        // Byte-loaded Logic has no Location. Keep SQLite on disk for native SQLite.Interop.dll.
        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            lock (Owners)
                if (args.RequestingAssembly == null || !Owners.Contains(args.RequestingAssembly)) return null;
            var reference = new AssemblyName(args.Name);
            if (reference.FullName == Host.FullName) return Host;
            if (reference.Name != "System.Data.SQLite") return null;
            return LoadDependency(reference);
        }

        private static Assembly LoadDependency(AssemblyName reference)
        {
            var path = Path.Combine(Folder, reference.Name + ".dll");
            if (AssemblyName.GetAssemblyName(path).FullName != reference.FullName)
                throw new FileLoadException("Версия зависимости отличается. Установите полный пакет и перезапустите Revit.", path);
            return Assembly.LoadFrom(path);
        }

        private static Generation Inspect(string hash, byte[] image)
        {
            // CLR cannot unload individual assemblies. Revalidate the same image on retry.
            if (!Images.TryGetValue(hash, out var assembly))
            {
                assembly = Assembly.Load(image);
                Images.Add(hash, assembly);
            }
            if (assembly.GetName().Name != LogicName)
                throw new InvalidDataException("Неверное имя сборки логики.");
            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                if (reference.Name == Host.GetName().Name && reference.FullName != Host.FullName)
                    throw new FileLoadException("Для этой сборки логики нужен другой загрузчик. Установите полный пакет.");
                if (reference.Name == "System.Data.SQLite") LoadDependency(reference);
            }
            lock (Owners) Owners.Add(assembly);
            try
            {
                var generation = new Generation { Assembly = assembly };
                foreach (var command in Commands)
                {
                    var type = assembly.GetType(LogicName + ".Commands." + command, true);
                    if (type.IsAbstract || !typeof(IExternalCommand).IsAssignableFrom(type))
                        throw new TypeLoadException(type.FullName);
                    generation.Entries.Add(command, type.GetConstructor(Type.EmptyTypes) ?? throw new MissingMethodException(type.FullName, ".ctor()"));
                }
                return generation;
            }
            catch { lock (Owners) Owners.Remove(assembly); throw; }
        }

        internal static Result Execute(string name, ExternalCommandData data, ref string message, ElementSet elements)
        {
            IExternalCommand command;
            try
            {
                byte[] image;
                using (var stream = new FileStream(Source, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                using (var buffer = new MemoryStream())
                {
                    stream.CopyTo(buffer);
                    image = buffer.ToArray();
                }
                using var sha = SHA256.Create();
                var hash = BitConverter.ToString(sha.ComputeHash(image)).Replace("-", "");
                if (hash != activeHash && HostSession.IsBusy)
                {
                    message = "Завершите команду и закройте окна менеджера перед обновлением.";
                    return Result.Cancelled;
                }
                if (!Generations.TryGetValue(hash, out var generation))
                {
                    generation = Inspect(hash, image);
                    Generations.Add(hash, generation);
                }
                command = (IExternalCommand)generation.Entries[name].Invoke(null);
                if (hash != activeHash)
                {
                    var domain = AppDomain.CurrentDomain;
                    var version = generation.Assembly.GetName().Version;
                    domain.SetData(LogicName + ".Path", Source);
                    domain.SetData(LogicName + ".MVID", generation.Assembly.ManifestModule.ModuleVersionId.ToString());
                    domain.SetData(LogicName + ".Version", version.ToString());
                    domain.SetData(LogicName + ".SHA256", hash);
                    activeHash = hash;
                    try { App.ShowVersion(version); }
                    catch (Exception ex) { Trace.WriteLine(ex); }
                }
            }
            catch (Exception ex)
            {
                message = "Не удалось загрузить логику менеджера: " + ex.GetBaseException().Message;
                return Result.Failed;
            }
            // Delegate once. A command may already have modified the document when it reports failure.
            using (HostSession.HoldLogic()) return command.Execute(data, ref message, elements);
        }

        internal static void Shutdown() => AppDomain.CurrentDomain.AssemblyResolve -= Resolve;
    }
}
