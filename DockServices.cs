using System;
using System.Threading.Tasks;
using RightDock.Data;
using RightDock.Modules;
using RightDock.Modules.QuickAdd;
using RightDock.Modules.ScreenText;
using RightDock.Services;

namespace RightDock
{
    internal sealed class DockServices : IDisposable
    {
        private const string BackupKey = "backup:daily";

        private bool _disposed;
        private bool _backingUp;
        private QuickAddWindow _quickAdd;

        internal DockServices()
        {
            Settings = SettingsStore.Load();
            ModuleAccent.Use(Settings);
            Data = new Database(Database.DefaultPath);
            Data.Initialize();
            Backup = new DataBackupService(Data);
            Scheduler = new Scheduler();
            Notifications = new NotificationService(Settings);
            Sounds = new SoundService(Settings);
            Modules = new ModuleManager(Data, Scheduler, Notifications, Sounds, Settings);
            Shortcuts = new ShortcutService();
            ScreenText = new ScreenTextTool(Modules.FindActive, Notifications);
            Modules.Context.CaptureScreenText = ScreenText.Start;
        }

        internal AppSettings Settings { get; }

        internal Database Data { get; }

        internal DataBackupService Backup { get; }

        internal Scheduler Scheduler { get; }

        internal NotificationService Notifications { get; }

        internal SoundService Sounds { get; }

        internal ModuleManager Modules { get; }

        internal ShortcutService Shortcuts { get; }

        internal ScreenTextTool ScreenText { get; }

        /// <summary>The clipboard module, for its pill switch in Settings; null when not registered.</summary>
        internal Modules.SmartClipboard.SmartClipboardModule Clipboard =>
            Modules.Find("smart-clipboard")?.Module as Modules.SmartClipboard.SmartClipboardModule;

        internal void Start()
        {
            Modules.Start();
            Scheduler.Reconcile();
            ScheduleBackups();
            ApplyShortcuts();
        }

        internal void ApplyShortcuts()
        {
            Shortcuts.Set(ShortcutService.QuickAdd,
                ShortcutService.Find(ShortcutService.QuickAddOptions, Settings.QuickAddShortcut), ToggleQuickAdd);
            Shortcuts.Set(ShortcutService.ScreenText,
                ShortcutService.Find(ShortcutService.ScreenTextOptions, Settings.ScreenTextShortcut), ScreenText.Start);
        }

        internal void ToggleQuickAdd()
        {
            if (_quickAdd != null)
            {
                _quickAdd.Close();
                return;
            }

            var window = new QuickAddWindow(Modules.FindActive);
            window.Closed += (_, __) =>
            {
                if (ReferenceEquals(_quickAdd, window)) _quickAdd = null;
            };
            _quickAdd = window;
            window.Present();
        }

        /// <summary>Raised after an automatic backup ran, so an open Settings page can show it.</summary>
        internal event Action<AutoBackupResult> BackupRan;

        /// <summary>
        /// Looks once an hour whether today's backup exists, which also covers a computer that
        /// slept through midnight. The first look waits a little so starting up stays quick.
        /// </summary>
        internal void ScheduleBackups()
        {
            if (!Settings.AutoBackupEnabled)
            {
                Scheduler.Cancel(BackupKey);
                return;
            }

            Scheduler.Schedule(BackupKey, DateTime.UtcNow.AddSeconds(45), RunBackup, TimeSpan.FromHours(1));
        }

        internal async void RunBackup()
        {
            if (_backingUp || _disposed || !Data.IsAvailable) return;
            _backingUp = true;

            try
            {
                string folder = Settings.AutoBackupFolder;
                AutoBackupResult result = await Task.Run(() => Backup.RunAutomatic(folder));
                BackupRan?.Invoke(result);
            }
            catch (Exception ex)
            {
                Log.Error("The automatic backup could not run.", ex);
            }
            finally
            {
                _backingUp = false;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            Shortcuts.Dispose();
            ScreenText.Dispose();
            _quickAdd?.Close();
            Modules.Dispose();
            Scheduler.Dispose();
            Notifications.Dispose();
            Sounds.Dispose();
            Data.Dispose();
        }
    }
}
