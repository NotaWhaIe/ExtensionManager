using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ExtensionManager.Model;
using System;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;
using AW = Autodesk.Windows;
using RevUI = Autodesk.Revit.UI;

namespace ExtensionManager.Infrastructure
{
    public class App : IExternalApplication
    {
        public static class AppProperties
        {
            public const string ButtonNameExtensionManager = "Менеджер \nплагинов";
            public const string AssemblyNameExtensionManager = "ExtensionManager.Model.Commands.ExtensionManager";
            public const string LargeImageExtensionManager = "ExtensionManager.View.Resources.robot32.png";
            public const string SmallImageExtensionManager = "ExtensionManager.View.Resources.robot16.png";
            public const string ToolTipExtensionManager = "Запустить менеджер плагинов";

            public const string ButtonNameRepeatLastCommand = "Запуск последнего плагина";
            public const string AssemblyNameRepeatLastCommand = "ExtensionManager.Model.Commands.RepeatLastCommand";
            public const string LargeImageRepeatLastCommand = "ExtensionManager.View.Resources.replay32.png";
            public const string ToolTipRepeatLastCommand = "Повторный запуск последнего запущенного плагина";

        }
        private static RevUI.RibbonPanel panel;
        private static AW.RibbonPanel modifyPanel;

        internal static void ShowVersion(Version version)
        {
            if (panel == null || version == null) return;
            var title = "v" + version.ToString(3);
            panel.Title = title;
            if (modifyPanel?.Source != null) modifyPanel.Source.Title = title;
        }

        public Result OnShutdown(
            RevUI.UIControlledApplication application)
        {
            LogicLoader.Shutdown();
            HostSession.Shutdown();
            return Result.Succeeded;
        }

        public Result OnStartup(
            RevUI.UIControlledApplication application)
        {
            // 1. Создаем панель в Add-Ins
            panel = application.CreateRibbonPanel("ExtensionManager");
            ShowVersion(LogicLoader.InstalledVersion());
            string assemblyPath =
                Assembly.GetExecutingAssembly().Location;

            // 2. Создаем SplitButton с двумя командами
            RevUI.SplitButton split =
                panel.AddItem(new RevUI.SplitButtonData(
                    "SplitCmdGroup",
                    AppProperties.ButtonNameExtensionManager
                )) as RevUI.SplitButton;

            RevUI.PushButtonData mainData =
                new RevUI.PushButtonData(
                    AppProperties.ButtonNameExtensionManager,
                    AppProperties.ButtonNameExtensionManager,
                    assemblyPath,
                    AppProperties.AssemblyNameExtensionManager
                )
                {
                    LargeImage =
                        GetImageFromResources(
                            AppProperties.LargeImageExtensionManager),
                    Image =
                        GetImageFromResources(
                            AppProperties.SmallImageExtensionManager),
                    ToolTip =
                        AppProperties.ToolTipExtensionManager
                };
            RevUI.PushButton mainBtn =
                split.AddPushButton(mainData);

            RevUI.PushButtonData repeatData =
                new RevUI.PushButtonData(
                    AppProperties.ButtonNameRepeatLastCommand,
                    AppProperties.ButtonNameRepeatLastCommand,
                    assemblyPath,
                    AppProperties.AssemblyNameRepeatLastCommand
                )
                {
                    LargeImage =
                        GetImageFromResources(
                            AppProperties.LargeImageRepeatLastCommand),
                    ToolTip =
                        AppProperties.ToolTipRepeatLastCommand
                };
            split.AddPushButton(repeatData);

            split.CurrentButton = mainBtn;
            split.IsSynchronizedWithCurrentItem = false;

            // 3. Добавляем ту же панель во вкладку Modify
            try
            {
                // Извлекаем внутреннюю WPF-панель из Revit RibbonPanel
                FieldInfo fi =
                    typeof(RevUI.RibbonPanel)
                        .GetField("m_RibbonPanel",
                                  BindingFlags.Instance |
                                  BindingFlags.NonPublic);
                AW.RibbonPanel sourcePanel =
                    fi.GetValue(panel) as AW.RibbonPanel;

                // Находим вкладку Modify
                AW.RibbonControl ribbonControl =
                    AW.ComponentManager.Ribbon;
                AW.RibbonTab modifyTab =
                    ribbonControl.FindTab("Modify");

                if (modifyTab != null && sourcePanel != null)
                {
                    // Копируем панель и добавляем
                    AW.RibbonPanel copyPanel =
                        new AW.RibbonPanel();
                    copyPanel.CopyFrom(sourcePanel);
                    modifyTab.Panels.Add(copyPanel);
                    modifyPanel = copyPanel;
                }
            }
            catch (Exception ex)
            {
                RevUI.TaskDialog.Show(
                    "Extension Manager",
                    $"Не удалось добавить панель в Modify: {ex.Message}"
                );
            }

            return Result.Succeeded;
        }

        public BitmapImage GetImageFromResources(
            string resourceName)
        {
            Assembly assembly =
                Assembly.GetExecutingAssembly();

            using (Stream stream =
                   assembly.GetManifestResourceStream(resourceName))
            {
                if (stream is null)
                {
                    throw new ArgumentException(
                        $"Ресурс '{resourceName}' не найден.");
                }

                BitmapImage bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.StreamSource = stream;
                bitmap.CacheOption =
                    BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
        }
    }
}
