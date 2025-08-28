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
    internal class App : IExternalApplication
    {
        private static AddInId addinId =
            new AddInId(new Guid(Const.AppProperties.Guid));

        public Result OnShutdown(
            RevUI.UIControlledApplication application)
        {
            return Result.Succeeded;
        }

        public Result OnStartup(
            RevUI.UIControlledApplication application)
        {
            // 1. Создаем панель в Add-Ins
            RevUI.RibbonPanel panel =
                application.CreateRibbonPanel(Const.AppProperties.PanelName);
            string assemblyPath =
                Assembly.GetExecutingAssembly().Location;

            // 2. Создаем SplitButton с двумя командами
            RevUI.SplitButton split =
                panel.AddItem(new RevUI.SplitButtonData(
                    "SplitCmdGroup",
                    Const.AppProperties.ButtonNameExtensionManager
                )) as RevUI.SplitButton;

            RevUI.PushButtonData mainData =
                new RevUI.PushButtonData(
                    Const.AppProperties.ButtonNameExtensionManager,
                    Const.AppProperties.ButtonNameExtensionManager,
                    assemblyPath,
                    Const.AppProperties.AssemblyNameExtensionManager
                )
                {
                    LargeImage =
                        GetImageFromResources(
                            Const.AppProperties.LargeImageExtensionManager),
                    Image =
                        GetImageFromResources(
                            Const.AppProperties.SmallImageExtensionManager),
                    ToolTip =
                        Const.AppProperties.ToolTipExtensionManager
                };
            RevUI.PushButton mainBtn =
                split.AddPushButton(mainData);

            RevUI.PushButtonData repeatData =
                new RevUI.PushButtonData(
                    Const.AppProperties.ButtonNameRepeatLastCommand,
                    Const.AppProperties.ButtonNameRepeatLastCommand,
                    assemblyPath,
                    Const.AppProperties.AssemblyNameRepeatLastCommand
                )
                {
                    LargeImage =
                        GetImageFromResources(
                            Const.AppProperties.LargeImageRepeatLastCommand),
                    ToolTip =
                        Const.AppProperties.ToolTipRepeatLastCommand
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
