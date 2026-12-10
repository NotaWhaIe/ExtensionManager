using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ExtensionManager;
using WixSharp;

namespace Build
{
    class Installer
    {
        static void Main(string[] args)
        {
            var buildDirectory = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\.."));
            var addin_file = Path.Combine(buildDirectory, Properties.AddinPath);
            var source_dll_folder = Path.GetFullPath(Path.Combine(buildDirectory, Properties.DllFolder));
            var subfolder_name = Properties.SubfolderName;

            var feature21 = new Feature("2021")
            {
                Condition = new FeatureCondition("PROP1 = 1", level: 1)
            };

            var feature22 = new Feature("2022")
            {
                Condition = new FeatureCondition("PROP1 = 1", level: 1)
            };

            var feature23 = new Feature("2023")
            {
                Condition = new FeatureCondition("PROP1 = 1", level: 1)
            };

            var feature24 = new Feature("2024")
            {
                Condition = new FeatureCondition("PROP1 = 1", level: 1)
            };

            var project = new Project(Properties.ProjectName,
                new Dir(@"%AppDataFolder%",
                    new Dir("Autodesk",
                        new Dir("Revit",
                            new Dir("Addins",
                                new Dir("2024",
                                    new WixSharp.File(feature24, addin_file),
                                    CreateDirWithAllFiles(new Id("SUBFOLDER24"), subfolder_name, source_dll_folder, feature24)
                                ),
                                new Dir("2023",
                                    new WixSharp.File(feature23, addin_file),
                                    CreateDirWithAllFiles(new Id("SUBFOLDER23"), subfolder_name, source_dll_folder, feature23)
                                ),
                                new Dir("2022",
                                    new WixSharp.File(feature22, addin_file),
                                    CreateDirWithAllFiles(new Id("SUBFOLDER22"), subfolder_name, source_dll_folder, feature22)
                                ),
                                new Dir("2021",
                                    new WixSharp.File(feature21, addin_file),
                                    CreateDirWithAllFiles(new Id("SUBFOLDER21"), subfolder_name, source_dll_folder, feature21)
                                )
                            )
                        )
                    )
                )
            );

            project.GUID = new Guid(Properties.Guid);
            project.OutFileName = Properties.ProjectName;
            var version = AssemblyName.GetAssemblyName(Path.Combine(source_dll_folder, "ExtensionManager.Logic.dll")).Version;
            project.Version = new Version(version.Major, version.Minor, version.Build);
            project.UI = WUI.WixUI_FeatureTree;
            project.OutDir = Path.GetFullPath(Path.Combine(buildDirectory, Properties.OutputDir));
            project.InstallPrivileges = InstallPrivileges.limited;

            try
            {
                Compiler.BuildMsi(project);
                Console.WriteLine("MSI file created successfully.");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Error creating MSI: {ex.Message}");
                Environment.ExitCode = 1;
            }
        }

        private static string GetRelativePath(string basePath, string fullPath)
        {
            Uri baseUri = new Uri(basePath.EndsWith("\\") ? basePath : basePath + "\\");
            Uri fullUri = new Uri(fullPath);
            return Uri.UnescapeDataString(baseUri.MakeRelativeUri(fullUri).ToString().Replace('/', '\\'));
        }

        private static Dir CreateDirWithAllFiles(Id id, string dirName, string sourcePath, Feature feature)
        {
            var items = new List<WixEntity>();

            // Получаем все файлы рекурсивно
            var allFiles = Directory.GetFiles(sourcePath, "*", SearchOption.AllDirectories);

            // Группируем файлы по папкам
            var filesByDirectory = new Dictionary<string, List<string>>();

            foreach (var file in allFiles)
            {
                var relativePath = GetRelativePath(sourcePath, file);
                var dirPath = Path.GetDirectoryName(relativePath) ?? "";

                if (!filesByDirectory.ContainsKey(dirPath))
                    filesByDirectory[dirPath] = new List<string>();

                filesByDirectory[dirPath].Add(file);
            }

            // Создаем структуру папок и файлов
            foreach (var kvp in filesByDirectory)
            {
                if (string.IsNullOrEmpty(kvp.Key))
                {
                    // Файлы в корне
                    foreach (var file in kvp.Value)
                    {
                        items.Add(new WixSharp.File(feature, file));
                    }
                }
                else
                {
                    // Файлы в подпапках
                    var subDirItems = new List<WixEntity>();
                    foreach (var file in kvp.Value)
                    {
                        subDirItems.Add(new WixSharp.File(feature, file));
                    }

                    // Создаем вложенную структуру папок
                    var pathParts = kvp.Key.Split(Path.DirectorySeparatorChar);
                    WixEntity currentDir = CreateNestedDirs(pathParts, subDirItems.ToArray(), 0);
                    items.Add(currentDir);
                }
            }

            return new Dir(id, dirName, items.ToArray());
        }

        private static Dir CreateNestedDirs(string[] pathParts, WixEntity[] files, int index)
        {
            if (index == pathParts.Length - 1)
            {
                return new Dir(pathParts[index], files);
            }
            else
            {
                var nestedDir = CreateNestedDirs(pathParts, files, index + 1);
                return new Dir(pathParts[index], nestedDir);
            }
        }
    }
}
