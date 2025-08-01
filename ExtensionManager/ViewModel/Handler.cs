using Autodesk.Revit.UI;
using ExtensionManager.Model;
using System;

namespace ExtensionManager.ViewModel
{
    /// <summary>
    /// Обработчик внешних событий Revit для выполнения команд плагинов.
    /// Реализует IExternalEventHandler для безопасного выполнения команд в контексте Revit API.
    /// </summary>
    public class Handler : IExternalEventHandler
    {
        /// <summary>Менеджер команд для поиска и выполнения плагинов</summary>
        private readonly CommandManager _command_manager;

        /// <summary>
        /// Инициализирует обработчик с менеджером команд.
        /// </summary>
        /// <param name="command_manager">Менеджер для управления командами плагинов</param>
        public Handler(CommandManager command_manager)
        {
            _command_manager = command_manager;
        }

        /// <summary>
        /// Выполняет команду плагина в контексте Revit API.
        /// Логирует статистику использования и сохраняет последнюю выполненную команду.
        /// </summary>
        /// <param name="app">Приложение Revit для выполнения команды</param>
        public void Execute(UIApplication app)
        {
            try
            {
                // Получаем код команды для выполнения
                var commandCode = GlobComandName.Name;

                // Находим команду для получения информации о ней
                var command = _command_manager.FindCommand(commandCode);

                // Фиксируем использование плагина перед его запуском
                if (command != null)
                {
                    // Логирование статистики
                    Infrastructure.PluginStatisticsService.Log(command.CmdCode, command.CmdName);

                    // Сохранение последнего кода в свойствах пользователя
                    UserSettings.Default.LastCommandCode = command.CmdCode;
                    UserSettings.Default.Save();
                }

                // Запускаем команду
                _command_manager.RunCommand(commandCode);
            }
            catch (Exception ex)
            {
                // Отображаем подробную информацию об ошибке пользователю
                TaskDialog td = new TaskDialog("Ошибка");
                td.MainContent = $"{ex.Message}\n\n[Подробности]\n{ex.GetBaseException()}";
                td.Show();
            }
            finally
            {
                // Освобождаем ресурсы внешнего события после выполнения
                _command_manager.ExternalEvent?.Dispose();
                _command_manager.ExternalEvent = null;
            }
        }

        /// <summary>
        /// Возвращает имя обработчика для идентификации в Revit API.
        /// </summary>
        /// <returns>Строковое имя обработчика внешних событий</returns>
        public string GetName()
        {
            return "My Dynamic External Event Handler";
        }
    }
}
