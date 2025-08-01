using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ExtensionManager.Model;
using System;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;

namespace ExtensionManager.Infrastructure
{
    internal class App : IExternalApplication
    {
        private static AddInId addinId = new AddInId(new Guid(Const.AppProperties.Guid));

        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }

        public Result OnStartup(UIControlledApplication application)
        {
            var panel = application.CreateRibbonPanel(Const.AppProperties.PanelName);
            var assemblyPath = Assembly.GetExecutingAssembly().Location;

            // Создаем SplitButton с двумя командами
            var split = panel.AddItem(new SplitButtonData(
                "SplitCmdGroup", Const.AppProperties.ButtonNameExtensionManager)) as SplitButton;

            // Основная команда
            var mainBtn = split.AddPushButton(
                new PushButtonData(
                    Const.AppProperties.ButtonNameExtensionManager,
                    Const.AppProperties.ButtonNameExtensionManager,// Название кнопки в Revit-Менеджер плагинов.
                    assemblyPath,
                    Const.AppProperties.AssemblyNameExtensionManager
                )
                {
                    LargeImage = GetImageFromResources(Const.AppProperties.LargeImageExtensionManager),
                    Image = GetImageFromResources(Const.AppProperties.SmallImageExtensionManager),
                    ToolTip = Const.AppProperties.ToolTipExtensionManager// Отображается, когда мышка наводится на кнопку.
                }
            );

            split.AddPushButton(
                new PushButtonData(
                    Const.AppProperties.ButtonNameRepeatLastCommand,
                    Const.AppProperties.ButtonNameRepeatLastCommand,// Название кнопки в Revit-Запуск последнего плагина.
                    assemblyPath,
                    Const.AppProperties.AssemblyNameRepeatLastCommand
                )
                {
                    LargeImage = GetImageFromResources(Const.AppProperties.LargeImageRepeatLastCommand),
                    ToolTip = Const.AppProperties.ToolTipRepeatLastCommand// Отображается, когда мышка наводится на кнопку.
                }
            );

            // Фиксируем основную кнопку
            split.CurrentButton = mainBtn;
            split.IsSynchronizedWithCurrentItem = false;

            return Result.Succeeded;
        }

        public BitmapImage GetImageFromResources(string resourceName)
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            using (Stream stream = assembly.GetManifestResourceStream($"{resourceName}"))
            {
                if (stream is null)
                {
                    throw new ArgumentException($"Ресурс '{resourceName}' не найден.");
                }

                var bitmap = new BitmapImage();

                bitmap.BeginInit();
                bitmap.StreamSource = stream;
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();

                return bitmap;
            }
        }
    }
}

