using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using RightDock.Data;
using RightDock.Services;

namespace RightDock.Modules.QuickTools
{
    internal sealed class BreathingPattern
    {
        internal BreathingPattern(string key, string name, string detail,
            int inhale, int holdIn, int exhale, int holdOut)
        {
            Key = key;
            Name = name;
            Detail = detail;
            PhaseSeconds = new[] { inhale, holdIn, exhale, holdOut };
        }

        internal string Key { get; }

        internal string Name { get; }

        internal string Detail { get; }

        internal int[] PhaseSeconds { get; }

        internal int CycleSeconds => PhaseSeconds.Sum();
    }

    internal sealed class QuickToolsConfig
    {
        public string BreathPattern { get; set; } = "box";

        /// <summary>Keeps the screen break settings of 2.2 until Focus has taken them over.</summary>
        [System.Text.Json.Serialization.JsonExtensionData]
        public Dictionary<string, JsonElement> Other { get; set; }
    }

    internal sealed class QuickToolsModule : ProductivityModule
    {
        private static readonly BreathingPattern[] PatternList =
        {
            new BreathingPattern("box", "Box", "4-4-4-4, steady", 4, 4, 4, 4),
            new BreathingPattern("478", "4-7-8", "Relaxing, longer exhale", 4, 7, 8, 0),
            new BreathingPattern("calm", "Calm", "4 in, 6 out", 4, 0, 6, 0),
            new BreathingPattern("coherent", "Coherent", "5 in, 5 out", 5, 0, 5, 0),
        };

        private ModuleContext _context;
        private BreathingStore _breathing;
        private QuickToolsConfig _config = new QuickToolsConfig();
        private DispatcherTimer _timer;

        private BreathingPattern _pattern = PatternList[0];
        private DateTime _startedUtc;
        private int _elapsedSeconds;
        private int _cyclesCompleted;
        private int _phaseIndex;
        private int _phaseRemaining;
        private int _cycle;
        private int _totalCycles;
        private bool _active;
        private bool _paused;
        private string _breathStatus = string.Empty;

        internal event Action Changed;

        internal event Action BreathingTick;

        public override string Id => "quicktools";

        public override string Name => "Quick Tools";

        public override string Description => "Copy text from anything on the screen, and guided breathing.";

        public override string IconKey => "lucide:wrench";

        internal IReadOnlyList<BreathingPattern> Patterns => PatternList;

        internal BreathingPattern SelectedPattern => _pattern;

        internal bool IsBreathing => _active;

        internal bool IsPaused => _paused;

        internal string BreathStatus => _breathStatus;

        internal int BreathCycle => _cycle;

        internal int BreathTotalCycles => _totalCycles;

        internal int BreathSecondsLeft => _phaseRemaining;

        internal int BreathPhaseSeconds =>
            _phaseIndex >= 0 && _phaseIndex < 4 ? _pattern.PhaseSeconds[_phaseIndex] : 0;

        internal int BreathElapsedSeconds => _elapsedSeconds;

        internal int BreathPhaseIndex => _phaseIndex;

        internal string BreathPhaseName
        {
            get
            {
                switch (_phaseIndex)
                {
                    case 0: return "Breathe in";
                    case 2: return "Breathe out";
                    default: return "Hold";
                }
            }
        }

        internal double BreathTargetScale => _phaseIndex == 0 || _phaseIndex == 1 ? 1.0 : 0.74;

        internal string PanelHeadline => "Copy text, breathe";

        internal string PanelDetail => TextShortcut.Length == 0
            ? "Two small helpers for the working day"
            : TextShortcut + " copies text from any app";

        /// <summary>The shortcut of the screen text tool, or empty when it is off.</summary>
        internal string TextShortcut
        {
            get
            {
                ShortcutOption option = ShortcutService.Find(ShortcutService.ScreenTextOptions, _context?.Settings?.ScreenTextShortcut);
                return option.IsOff ? string.Empty : option.Label;
            }
        }

        /// <summary>Closes the panel, so it is not in the way, and starts the screen text tool.</summary>
        internal void CopyScreenText()
        {
            _context?.ClosePopup?.Invoke(Id);
            _context?.CaptureScreenText?.Invoke();
        }

        public override void Initialize(ModuleContext context)
        {
            _context = context;
            _breathing = new BreathingStore(context.Database);

            LoadConfig();

            _timer = new DispatcherTimer(DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromSeconds(1),
            };
            _timer.Tick += OnBreathTick;
        }

        public override FrameworkElement CreateCompactView()
        {
            return new QuickToolsCompactView(this);
        }

        public override FrameworkElement CreateExpandedView()
        {
            return new QuickToolsExpandedView(this);
        }

        public override void Activate()
        {
            Changed?.Invoke();
        }

        public override void Deactivate()
        {
            StopBreathing(true);
        }

        internal void OpenExpandedView()
        {
            _context?.OpenExpanded?.Invoke(Id);
        }

        internal void SelectPattern(string key)
        {
            BreathingPattern pattern = PatternList.FirstOrDefault(item =>
                string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase));
            if (pattern == null || _active) return;

            _pattern = pattern;
            _config.BreathPattern = pattern.Key;
            SaveConfig();
            Changed?.Invoke();
        }

        internal void StartBreathing(int cycles)
        {
            if (_active) StopBreathing(true);

            _totalCycles = Math.Max(1, cycles);
            _cycle = 1;
            _cyclesCompleted = 0;
            _elapsedSeconds = 0;
            _startedUtc = DateTime.UtcNow;
            _phaseIndex = FirstPhaseIndex();
            _phaseRemaining = _pattern.PhaseSeconds[_phaseIndex];
            _active = true;
            _paused = false;
            _breathStatus = string.Empty;

            _timer?.Start();
            BreathingTick?.Invoke();
            Changed?.Invoke();
        }

        internal void TogglePauseBreathing()
        {
            if (!_active) return;

            _paused = !_paused;
            BreathingTick?.Invoke();
            Changed?.Invoke();
        }

        internal void StopBreathing(bool save)
        {
            bool wasActive = _active;
            int cycles = _cyclesCompleted;
            int seconds = _elapsedSeconds;
            DateTime started = _startedUtc;
            BreathingPattern pattern = _pattern;

            _timer?.Stop();
            _active = false;
            _paused = false;
            _phaseIndex = 0;
            _phaseRemaining = 0;
            _cycle = 0;
            _elapsedSeconds = 0;
            _cyclesCompleted = 0;

            if (wasActive && save && cycles > 0 && seconds > 0)
            {
                _breathing?.Add(pattern.Key, pattern.Name, cycles, seconds, started, DateTime.UtcNow);
                _breathStatus = "Session saved, " + cycles + (cycles == 1 ? " cycle, " : " cycles, ")
                    + ModuleUtil.FormatDuration(seconds);
            }
            else if (wasActive)
            {
                _breathStatus = "Session ended";
            }

            BreathingTick?.Invoke();
            Changed?.Invoke();
        }

        internal BreathingStats BreathingStatistics()
        {
            return _breathing?.GetStats() ?? new BreathingStats();
        }

        internal List<BreathingSessionItem> RecentBreathingSessions(int limit)
        {
            return _breathing?.Recent(limit) ?? new List<BreathingSessionItem>();
        }

        private void OnBreathTick(object sender, EventArgs e)
        {
            if (!_active || _paused) return;

            _elapsedSeconds++;

            if (_phaseRemaining > 1)
            {
                _phaseRemaining--;
                BreathingTick?.Invoke();
                return;
            }

            AdvancePhase();
            BreathingTick?.Invoke();
        }

        private void AdvancePhase()
        {
            int next = _phaseIndex + 1;
            while (next < 4 && _pattern.PhaseSeconds[next] <= 0) next++;

            if (next >= 4)
            {
                _cyclesCompleted++;

                if (_cycle >= _totalCycles)
                {
                    CompleteBreathing();
                    return;
                }

                _cycle++;
                next = FirstPhaseIndex();
            }

            _phaseIndex = next;
            _phaseRemaining = _pattern.PhaseSeconds[next];
        }

        private void CompleteBreathing()
        {
            int cycles = _cyclesCompleted;
            int seconds = _elapsedSeconds;
            DateTime started = _startedUtc;
            BreathingPattern pattern = _pattern;

            _timer?.Stop();
            _active = false;
            _paused = false;
            _phaseIndex = 0;
            _phaseRemaining = 0;
            _cycle = 0;
            _elapsedSeconds = 0;
            _cyclesCompleted = 0;

            _breathing?.Add(pattern.Key, pattern.Name, cycles, seconds, started, DateTime.UtcNow);
            _breathStatus = "Complete, " + cycles + (cycles == 1 ? " cycle, " : " cycles, ")
                + ModuleUtil.FormatDuration(seconds);

            Changed?.Invoke();
        }

        private int FirstPhaseIndex()
        {
            for (int i = 0; i < 4; i++)
            {
                if (_pattern.PhaseSeconds[i] > 0) return i;
            }

            return 0;
        }

        private void LoadConfig()
        {
            try
            {
                string json = _context?.LoadModuleConfig?.Invoke(Id);
                if (!string.IsNullOrWhiteSpace(json))
                {
                    QuickToolsConfig config = JsonSerializer.Deserialize<QuickToolsConfig>(json);
                    if (config != null) _config = config;
                }
            }
            catch (Exception ex)
            {
                _context?.LogError("Could not load Quick Tools settings; defaults will be used.", ex);
            }

            _pattern = PatternList.FirstOrDefault(item =>
                string.Equals(item.Key, _config.BreathPattern, StringComparison.OrdinalIgnoreCase))
                ?? PatternList[0];
        }

        private void SaveConfig()
        {
            try
            {
                _context?.SaveModuleConfig?.Invoke(Id, JsonSerializer.Serialize(_config));
            }
            catch (Exception ex)
            {
                _context?.LogError("Could not save Quick Tools settings.", ex);
            }
        }
    }
}
