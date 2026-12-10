using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using ExtensionManager.Infrastructure;
using ExtensionManager.Model;
using System;

namespace ExtensionManager.ViewModel
{
    // The form and all Revit callbacks share Revit's main UI thread.
    internal sealed class Handler : IExternalEventHandler
    {
        private readonly UIApplication eventSource;
        private readonly ExternalEvent externalEvent;
        private readonly IDisposable logic;
        private readonly Action closeWindow;
        private readonly Action requestFinished;
        private Action<UIApplication> pending;
        private Document activeDocument;
        private bool executing;
        private bool closed;
        private bool released;

        internal bool IsBusy => pending != null;

        internal Handler(UIApplication app, Action closeWindow, Action requestFinished)
        {
            eventSource = app;
            this.closeWindow = closeWindow;
            this.requestFinished = requestFinished;
            activeDocument = app.ActiveUIDocument?.Document;
            externalEvent = ExternalEvent.Create(this);
            logic = HostSession.HoldLogic();
            try
            {
                app.Idling += OnIdling;
                app.ViewActivated += OnViewActivated;
                app.ApplicationClosing += OnApplicationClosing;
            }
            catch
            {
                Release();
                throw;
            }
        }

        internal Action<UIApplication> CommandRequest(CommandManager manager, string code)
        {
            var expected = activeDocument;
            return app =>
            {
                var doc = app.ActiveUIDocument?.Document;
                activeDocument = doc;
                if (doc == null)
                {
                    TaskDialog.Show("Менеджер плагинов", "Для запуска команды откройте документ.");
                    return;
                }
                if (expected == null || !expected.IsValidObject || !doc.Equals(expected))
                {
                    TaskDialog.Show("Менеджер плагинов", "Активный документ изменился. Выберите команду ещё раз.");
                    return;
                }
                var command = manager.FindCommand(code);
                GlobComandName.Name = code;
                PluginStatisticsService.Log(code, command.CmdName, app.Application.VersionNumber);
                UserSettings.Default.LastCommandCode = code;
                UserSettings.Default.Save();
                manager.RunCommand(app, code);
            };
        }

        internal bool Raise(Action<UIApplication> request)
        {
            if (closed || IsBusy) return false;
            pending = request;
            try
            {
                if (externalEvent.Raise() == ExternalEventRequest.Accepted) return true;
            }
            catch
            {
                pending = null;
                throw;
            }
            pending = null;
            return false;
        }

        // A form can be disposed outside API context or inside a plugin's modal loop.
        internal void Close() => closed = true;

        private void OnIdling(object sender, IdlingEventArgs args)
        {
            if (closed && !executing) Release();
        }

        private void OnViewActivated(object sender, ViewActivatedEventArgs args)
        {
            if (!closed) activeDocument = eventSource.ActiveUIDocument?.Document;
        }

        private void OnApplicationClosing(object sender, ApplicationClosingEventArgs args)
        {
            closed = true;
            try { closeWindow(); }
            finally { if (!executing) Release(); }
        }

        public void Execute(UIApplication app)
        {
            executing = true;
            try
            {
                if (!closed) pending?.Invoke(app);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                // Esc during interactive selection is a normal end of the command.
            }
            catch (Exception ex)
            {
                TaskDialog.Show("Ошибка запуска плагина", ex.GetBaseException().Message);
            }
            finally
            {
                pending = null;
                executing = false;
                if (closed) Release();
                else requestFinished();
            }
        }

        private void Release()
        {
            if (released) return;
            released = true;
            pending = null;
            activeDocument = null;
            try
            {
                eventSource.Idling -= OnIdling;
                eventSource.ViewActivated -= OnViewActivated;
                eventSource.ApplicationClosing -= OnApplicationClosing;
            }
            finally
            {
                try { externalEvent.Dispose(); }
                finally { logic.Dispose(); }
            }
        }

        public string GetName() => "Менеджер плагинов";
    }
}
