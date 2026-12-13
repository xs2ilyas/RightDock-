using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Threading;
using RightDock.Data;

namespace RightDock.Modules.Focus
{
    internal enum FocusPhase
    {
        Focus,
        Break,
    }

    /// <summary>
    /// Focus and break timer. A focus session counts down, rings three times and hands over to
    /// a break (started automatically if enabled); the break rings three times and hands back.
    /// The timer lives in its own window with a full panel and a compact bar.
    /// </summary>
    internal sealed class FocusModule : ProductivityModule, ICustomSurfaceModule
    {
        /// <summary>Sessions shorter than this are discarded instead of saved when stopped early.</summary>
        private const int MinimumRecordedSeconds = 60;

        private ModuleContext _context;
        private FocusStore _store;
        private TaskStore _tasks;
        private DispatcherTimer _timer;
        private FocusWindow _window;

        private FocusPhase _phase = FocusPhase.Focus;
        private string _sessionId;
        private int _plannedSeconds = 25 * 60;
        private int _elapsedSeconds;
        private DateTime _segmentStartUtc;
        private bool _running;
        private bool _paused;
        private int _lastShownRemaining = -1;
        private string _taskId;
        private string _taskTitle;

        private FocusStats _stats = new FocusStats();
        private List<FocusSessionItem> _history = new List<FocusSessionItem>();

        internal event Action Changed;

        public event Action SurfaceChanged;

        public override string Id => "focus";

        public override string Name => "Focus";

        public override string Description => "Focus and break timer with ringtones, a compact bar and session history.";

        public override string IconKey => "lucide:timer";

        internal AppSettings Settings => _context?.Settings;

        internal FocusPhase Phase => _phase;

        internal bool IsRunning => _running;

        internal bool IsPaused => _paused;

        internal bool IsActive => _running || _paused;

        internal bool IsRinging => _context?.Sounds?.IsRinging == true;

        internal int PlannedSeconds => _plannedSeconds;

        internal int FocusMinutes => Settings?.FocusMinutes ?? 25;

        internal int BreakMinutes => Settings?.BreakMinutes ?? 5;

        internal string TaskTitle => _taskTitle;

        internal string SelectedTaskId => _taskId;

        internal FocusStats Stats => _stats;

        internal IReadOnlyList<FocusSessionItem> History => _history;

        internal int ElapsedSeconds
        {
            get
            {
                double seconds = _elapsedSeconds;
                if (_running) seconds += (DateTime.UtcNow - _segmentStartUtc).TotalSeconds;
                if (seconds < 0) seconds = 0;
                if (seconds > _plannedSeconds) seconds = _plannedSeconds;
                return (int)seconds;
            }
        }

        internal int RemainingSeconds => Math.Max(0, _plannedSeconds - ElapsedSeconds);

        /// <summary>Exact fraction of the phase left, for the ring (1 = full, 0 = done).</summary>
        internal double RemainingFraction
        {
            get
            {
                if (_plannedSeconds <= 0) return 1;

                double seconds = _elapsedSeconds;
                if (_running) seconds += (DateTime.UtcNow - _segmentStartUtc).TotalSeconds;
                seconds = Math.Max(0, Math.Min(_plannedSeconds, seconds));
                return 1 - seconds / _plannedSeconds;
            }
        }

        /// <summary>Legacy progress (0..1 elapsed) for the dashboard.</summary>
        internal double Progress => 1 - RemainingFraction;

        public bool IsSurfaceOpen => (_window != null && _window.IsVisible) || IsActive;

        public override void Initialize(ModuleContext context)
        {
            _context = context;
            _store = new FocusStore(context.Database);
            _tasks = new TaskStore(context.Database);
            _plannedSeconds = FocusMinutes * 60;

            _timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(200) };
            _timer.Tick += OnTick;

            if (context.Sounds != null) context.Sounds.RingingChanged += () => Changed?.Invoke();
        }

        public override void Activate()
        {
            _store?.FinalizeStaleSessions();
            RefreshData();
        }

        public override void Deactivate()
        {
            CloseSurface();
            _timer?.Stop();
            _context?.Sounds?.StopRinging();
            EndFocusSession(completed: false);

            _running = false;
            _paused = false;
            _elapsedSeconds = 0;
            _phase = FocusPhase.Focus;
            _plannedSeconds = FocusMinutes * 60;
            RefreshData();
            SurfaceChanged?.Invoke();
        }

        public override FrameworkElement CreateCompactView()
        {
            // The focus timer opens in its own window instead (see ToggleSurface).
            return null;
        }

        public override FrameworkElement CreateExpandedView()
        {
            return new FocusExpandedView(this);
        }

        // ---- Window ----------------------------------------------------------------------

        public void ToggleSurface(FrameworkElement anchor)
        {
            if (_window != null && _window.IsVisible)
            {
                if (_window.IsCompact)
                {
                    _window.SetCompact(false);
                    _window.Activate();
                    return;
                }

                if (_window.Topmost || _window.IsActive)
                {
                    HideWindow();
                    return;
                }

                _window.Activate();
                return;
            }

            ShowWindow(compact: false, anchor: anchor);
        }

        public void CloseSurface()
        {
            HideWindow();
        }

        internal void ShowWindow(bool compact = false, FrameworkElement anchor = null)
        {
            AppSettings settings = Settings;
            if (settings == null) return;

            if (_window == null)
            {
                var window = new FocusWindow(this);
                window.IsVisibleChanged += (_, __) => SurfaceChanged?.Invoke();
                window.Closed += (_, __) =>
                {
                    if (ReferenceEquals(_window, window)) _window = null;
                    SurfaceChanged?.Invoke();
                };
                _window = window;
            }

            _window.Present(compact, anchor);
        }

        internal void HideWindow()
        {
            _window?.Hide();
        }

        internal void OpenHistory()
        {
            _context?.OpenExpanded?.Invoke(Id);
        }

        // ---- Settings --------------------------------------------------------------------

        internal void SetFocusMinutes(int minutes)
        {
            AppSettings settings = Settings;
            if (settings == null || Array.IndexOf(AppSettings.FocusMinuteOptions, minutes) < 0) return;
            if (settings.FocusMinutes == minutes) return;

            settings.FocusMinutes = minutes;
            SaveSettings();

            if (_phase == FocusPhase.Focus && !IsActive) _plannedSeconds = minutes * 60;
            RaiseChanged();
        }

        internal void SetBreakMinutes(int minutes)
        {
            AppSettings settings = Settings;
            if (settings == null || Array.IndexOf(AppSettings.BreakMinuteOptions, minutes) < 0) return;
            if (settings.BreakMinutes == minutes) return;

            settings.BreakMinutes = minutes;
            SaveSettings();

            if (_phase == FocusPhase.Break && !IsActive) _plannedSeconds = minutes * 60;
            RaiseChanged();
        }

        internal void SetAutoStartBreak(bool enabled)
        {
            if (Settings == null || Settings.AutoStartBreak == enabled) return;
            Settings.AutoStartBreak = enabled;
            SaveSettings();
            RaiseChanged();
        }

        internal void SetAutoStartFocus(bool enabled)
        {
            if (Settings == null || Settings.AutoStartFocus == enabled) return;
            Settings.AutoStartFocus = enabled;
            SaveSettings();
            RaiseChanged();
        }

        internal void SetRingtone(string key)
        {
            if (Settings == null || string.IsNullOrWhiteSpace(key) || Settings.FocusSound == key) return;
            Settings.FocusSound = key;
            SaveSettings();
            RaiseChanged();
        }

        internal void PreviewRingtone(string key)
        {
            _context?.Sounds?.PreviewRingtone(key);
        }

        internal void SetPinned(bool pinned)
        {
            if (Settings == null) return;
            Settings.MiniTimerPinned = pinned;
            SaveSettings();
        }

        internal void SetClockFont(string font)
        {
            if (Settings == null) return;
            string value = font == AppSettings.ClockFontDigital ? AppSettings.ClockFontDigital : AppSettings.ClockFontModern;
            if (Settings.FocusClockFont == value) return;
            Settings.FocusClockFont = value;
            SaveSettings();
            RaiseChanged();
        }

        internal void SetClockColor(string color)
        {
            if (Settings == null || !AppSettings.IsHexColor(color)) return;
            if (string.Equals(Settings.FocusClockColor, color, StringComparison.OrdinalIgnoreCase)) return;
            Settings.FocusClockColor = color.ToUpperInvariant();
            SaveSettings();
            RaiseChanged();
        }

        internal void SetCompactVertical(bool vertical)
        {
            if (Settings == null || Settings.FocusCompactVertical == vertical) return;
            Settings.FocusCompactVertical = vertical;
            SaveSettings();
            RaiseChanged();
        }

        internal void SaveSettings()
        {
            if (Settings != null) SettingsStore.Save(Settings);
        }

        // ---- Controls --------------------------------------------------------------------

        /// <summary>Play / pause / resume, the main button.</summary>
        internal void Toggle()
        {
            SilenceRingtone();

            if (_running) Pause();
            else if (_paused) Resume();
            else Start();
        }

        internal void Start()
        {
            SilenceRingtone();
            StartPhase();
        }

        internal void Pause()
        {
            if (!_running) return;

            _elapsedSeconds = ElapsedSeconds;
            _running = false;
            _paused = true;
            _timer.Stop();

            RaiseChanged();
        }

        internal void Resume()
        {
            if (!_paused) return;

            SilenceRingtone();
            _segmentStartUtc = DateTime.UtcNow;
            _running = true;
            _paused = false;
            _timer.Start();

            RaiseChanged();
        }

        /// <summary>Stops the timer and returns to a fresh focus session.</summary>
        internal void Stop()
        {
            SilenceRingtone();
            _timer?.Stop();
            EndFocusSession(completed: false);

            _running = false;
            _paused = false;
            _elapsedSeconds = 0;
            _phase = FocusPhase.Focus;
            _plannedSeconds = FocusMinutes * 60;

            RefreshData();
            SurfaceChanged?.Invoke();
        }

        /// <summary>Ends the current phase early and moves to the next one, keeping the run state.</summary>
        internal void Skip()
        {
            SilenceRingtone();
            bool keepRunning = _running;

            _timer?.Stop();
            EndFocusSession(completed: false);

            _running = false;
            _paused = false;
            _elapsedSeconds = 0;
            SwitchPhase(_phase == FocusPhase.Focus ? FocusPhase.Break : FocusPhase.Focus);

            if (keepRunning) StartPhase();
            else
            {
                RefreshData();
                SurfaceChanged?.Invoke();
            }
        }

        internal void SilenceRingtone()
        {
            _context?.Sounds?.StopRinging();
        }

        internal void SetTask(string taskId, string title)
        {
            if (IsActive && _phase == FocusPhase.Focus) return;

            _taskId = string.IsNullOrWhiteSpace(taskId) ? null : taskId;
            _taskTitle = _taskId == null ? null : title;
            RaiseChanged();
        }

        internal List<TaskItem> GetActiveTasks()
        {
            return _tasks?.ActiveForFocus(8) ?? new List<TaskItem>();
        }

        internal void RefreshData()
        {
            if (_store != null)
            {
                _stats = _store.GetStats();
                _history = _store.Recent(20);
            }

            RaiseChanged();
        }

        // ---- Internals -------------------------------------------------------------------

        private void StartPhase()
        {
            if (IsActive || _store == null) return;

            DateTime now = DateTime.UtcNow;
            _plannedSeconds = (_phase == FocusPhase.Focus ? FocusMinutes : BreakMinutes) * 60;
            _sessionId = _phase == FocusPhase.Focus ? _store.Start(now, _plannedSeconds, _taskId) : null;
            _elapsedSeconds = 0;
            _segmentStartUtc = now;
            _running = true;
            _paused = false;

            _timer.Start();
            RaiseChanged();
            SurfaceChanged?.Invoke();
        }

        private void SwitchPhase(FocusPhase phase)
        {
            _phase = phase;
            _plannedSeconds = (phase == FocusPhase.Focus ? FocusMinutes : BreakMinutes) * 60;
            _lastShownRemaining = -1;
        }

        private void EndFocusSession(bool completed)
        {
            if (_sessionId == null) return;

            int elapsed = completed ? _plannedSeconds : ElapsedSeconds;
            if (completed || elapsed >= MinimumRecordedSeconds)
            {
                _store?.Finish(_sessionId, DateTime.UtcNow, elapsed, completed);
            }
            else
            {
                _store?.Discard(_sessionId);
            }

            _sessionId = null;
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (_running && ElapsedSeconds >= _plannedSeconds)
            {
                CompletePhase();
                return;
            }

            int remaining = RemainingSeconds;
            if (remaining != _lastShownRemaining)
            {
                _lastShownRemaining = remaining;
                Changed?.Invoke();
            }
        }

        private void CompletePhase()
        {
            _timer.Stop();
            _running = false;
            _paused = false;
            _elapsedSeconds = 0;

            AppSettings settings = Settings;
            bool autoStart;

            if (_phase == FocusPhase.Focus)
            {
                string task = _taskTitle;
                int focusMinutes = FocusMinutes;
                EndFocusSession(completed: true);

                _context?.Sounds?.PlayFocusComplete();

                int breakMinutes = BreakMinutes;
                string done = string.IsNullOrWhiteSpace(task)
                    ? Minutes(focusMinutes) + " of focus done."
                    : Minutes(focusMinutes) + " on \"" + task + "\" done.";
                autoStart = settings?.AutoStartBreak == true;
                string next = autoStart
                    ? " Your " + breakMinutes + "-minute break has started."
                    : " Time for a " + breakMinutes + "-minute break.";

                _context?.Notifications?.Show("Focus complete", done + next, () => ShowWindow());
                SwitchPhase(FocusPhase.Break);
            }
            else
            {
                _context?.Sounds?.PlayBreakComplete();

                autoStart = settings?.AutoStartFocus == true;
                string message = autoStart
                    ? "Back to work: your " + FocusMinutes + "-minute focus session has started."
                    : "Ready for your next " + FocusMinutes + "-minute focus session?";

                _context?.Notifications?.Show("Break is over", message, () => ShowWindow());
                SwitchPhase(FocusPhase.Focus);
            }

            if (autoStart) StartPhase();

            RefreshData();
            SurfaceChanged?.Invoke();
        }

        private void RaiseChanged()
        {
            _lastShownRemaining = RemainingSeconds;
            Changed?.Invoke();
        }

        private static string Minutes(int minutes)
        {
            return minutes == 1 ? "1 minute" : minutes + " minutes";
        }
    }
}
