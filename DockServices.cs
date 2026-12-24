using System;
using RightDock.Data;
using RightDock.Modules;
using RightDock.Services;

namespace RightDock
{
    internal sealed class DockServices : IDisposable
    {
        private bool _disposed;

        internal DockServices()
        {
            Settings = SettingsStore.Load();
            Data = new Database(Database.DefaultPath);
            Data.Initialize();
            Backup = new DataBackupService(Data);
            Scheduler = new Scheduler();
            Notifications = new NotificationService(Settings);
            Sounds = new SoundService(Settings);
            Modules = new ModuleManager(Data, Scheduler, Notifications, Sounds, Settings);
        }

        internal AppSettings Settings { get; }

        internal Database Data { get; }

        internal DataBackupService Backup { get; }

        internal Scheduler Scheduler { get; }

        internal NotificationService Notifications { get; }

        internal SoundService Sounds { get; }

        internal ModuleManager Modules { get; }

        /// <summary>The clipboard module, for its pill switch in Settings; null when not registered.</summary>
        internal Modules.SmartClipboard.SmartClipboardModule Clipboard =>
            Modules.Find("smart-clipboard")?.Module as Modules.SmartClipboard.SmartClipboardModule;

        internal void Start()
        {
            Modules.Start();
            Scheduler.Reconcile();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            Modules.Dispose();
            Scheduler.Dispose();
            Notifications.Dispose();
            Sounds.Dispose();
            Data.Dispose();
        }
    }
}
