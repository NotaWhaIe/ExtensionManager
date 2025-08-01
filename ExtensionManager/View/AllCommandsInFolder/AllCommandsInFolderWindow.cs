using System.Data;
using ExtensionManager.Model;

namespace ExtensionManager
{
    /// <summary>
    /// Статический класс для отображения и хранения списка плагинов из папки в виде таблицы.
    /// Позволяет накапливать данные, показывать окно с таблицей и очищать его после закрытия.
    /// </summary>
    public static class AllCommandsInFolderWindow
    {
        /// <summary>
        /// Таблица данных для хранения информации о списке плагинов в папке.
        /// Колонки и строки таблицы используются для отображения в UI.
        /// </summary>
        public static DataTable DtSheets { get; set; }

        /// <summary>
        /// Статический конструктор инициализирует таблицу, создавая нужный столбец.
        /// Вызывается автоматически при первом доступе к классу.
        /// </summary>
        static AllCommandsInFolderWindow()
        {
            DtSheets = new DataTable();
            DtSheets.Columns.Add(Const.Ui.PluginsList);
        }

        /// <summary>
        /// Отображает окно со списком плагинов.
        /// Если в таблице есть строки, привязывает её к DataSource таблицы окна.
        /// При закрытии окна очищает таблицу.
        /// </summary>
        /// <param name="windowName">Заголовок окна (опционально)</param>
        public static void Show(string windowName = null)
        {
            AllCommandsInFolder debugger = new AllCommandsInFolder();
            debugger.Text = windowName;
            if (DtSheets.Rows.Count > 0)
            {
                debugger.debugTable.DataSource = DtSheets;

                // При закрытии окна очищаем накопленные данные
                debugger.FormClosing += (s, e) => { DtSheets.Clear(); };

                debugger.Show();
            }
        }

        /// <summary>
        /// Добавляет строку с информацией о плагине в таблицу.
        /// </summary>
        /// <param name="str">Строка с названием или описанием плагина</param>
        public static void AddRow(string str)
        {
            DtSheets.Rows.Add(str);
        }
    }
}
