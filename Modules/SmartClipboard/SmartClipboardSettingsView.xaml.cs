using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using RightDock.Services;

namespace RightDock.Modules.SmartClipboard
{
    /// <summary>Clipboard and typing settings. Every change is saved as it is made.</summary>
    public partial class SmartClipboardSettingsView : UserControl
    {
        private const string Sample =
            "Thanks for your message. I checked the order this morning, and it will be ready on Friday.";

        private static readonly int[] HistoryLimits = { 25, 50, 100 };

        private static readonly (string Name, int WordsPerMinute)[] Speeds =
        {
            ("Slow", 30), ("Relaxed", 45), ("Natural", 60), ("Fast", 100), ("Very fast", 160), ("Fastest", 240),
        };

        private static readonly (string Name, string Level)[] MistakeLevels =
        {
            ("None", TypingTiming.MistakesOff), ("A few", TypingTiming.MistakesFew),
            ("Some", TypingTiming.MistakesSome), ("Many", TypingTiming.MistakesMany),
        };

        /// <summary>Null means perfectly even.</summary>
        private static readonly (string Name, string Intensity)[] Rhythms =
        {
            ("Even", null), ("Light", "low"), ("Medium", "medium"), ("Lively", "high"),
        };

        private readonly SmartClipboardModule _module;
        private readonly DispatcherTimer _sampleTimer = new DispatcherTimer(DispatcherPriority.Render);
        private readonly Stopwatch _sampleClock = new Stopwatch();
        private readonly StringBuilder _sampleBuffer = new StringBuilder();
        private List<Keystroke> _samplePlan;
        private int _sampleIndex;
        private long _sampleDue;
        private bool _loading = true;

        internal SmartClipboardSettingsView(SmartClipboardModule module)
        {
            _module = module;
            InitializeComponent();

            foreach (int limit in HistoryLimits) HistoryLimitCombo.Items.Add(limit + " items");
            for (int seconds = 1; seconds <= 5; seconds++)
            {
                DelayCombo.Items.Add(seconds + (seconds == 1 ? " second" : " seconds"));
            }
            foreach ((string name, int speed) in Speeds) SpeedCombo.Items.Add(name + ", " + speed + " words a minute");
            SpeedCombo.Items.Add("Custom…");
            foreach ((string name, _) in MistakeLevels) MistakesCombo.Items.Add(name);
            foreach ((string name, _) in Rhythms) RhythmCombo.Items.Add(name);
            foreach (HotkeyOption option in SmartClipboardDefaults.Hotkeys) HotkeyCombo.Items.Add(option.Label);
            SampleText.Text = Sample;

            _sampleTimer.Tick += OnSampleTick;
            Loaded += (_, __) => LoadFromConfig();
            Unloaded += (_, __) => StopSample();
        }

        private void LoadFromConfig()
        {
            _loading = true;
            SmartClipboardConfig config = _module.Config;

            MonitorToggle.IsChecked = config.MonitoringEnabled;
            HotkeyToggle.IsChecked = config.HotkeyEnabled;
            PunctuationToggle.IsChecked = config.PunctuationPauses;
            ParagraphToggle.IsChecked = config.ParagraphPauses;
            NaturalToggle.IsChecked = config.NaturalPauses;
            PreviewsToggle.IsChecked = config.ShowPreviews;
            TimestampsToggle.IsChecked = config.ShowTimestamps;
            ExclusionsInput.Text = string.Join(Environment.NewLine, config.ExcludedApps ?? new List<string>());

            int limitIndex = Array.IndexOf(HistoryLimits, config.HistoryLimit);
            HistoryLimitCombo.SelectedIndex = limitIndex >= 0 ? limitIndex : HistoryLimits.Length - 1;
            DelayCombo.SelectedIndex = Math.Max(0, Math.Min(DelayCombo.Items.Count - 1, config.StartDelaySeconds - 1));
            HotkeyCombo.SelectedIndex = Array.IndexOf(SmartClipboardDefaults.Hotkeys,
                SmartClipboardDefaults.FindHotkey(config.Hotkey));

            int speedIndex = Array.FindIndex(Speeds,
                speed => TypingTiming.IntervalForSpeed(speed.WordsPerMinute) == config.IntervalMs);
            SpeedCombo.SelectedIndex = speedIndex >= 0 ? speedIndex : Speeds.Length;
            ShowCustomSpeed(speedIndex < 0);

            MistakesCombo.SelectedIndex = Math.Max(0,
                Array.FindIndex(MistakeLevels, level => level.Level == config.TypingMistakes));
            RhythmCombo.SelectedIndex = config.RandomVariation
                ? Math.Max(1, Array.FindIndex(Rhythms, rhythm => rhythm.Intensity == config.VariationIntensity))
                : 0;

            _loading = false;
        }

        // ---- Saving --------------------------------------------------------------------------

        private void Option_Changed(object sender, RoutedEventArgs e)
        {
            Save(_module.Config.IntervalMs);
        }

        private void Exclusions_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            Save(_module.Config.IntervalMs);
        }

        private void Save(int intervalMs)
        {
            if (_loading) return;

            string intensity = Rhythms[Math.Max(0, RhythmCombo.SelectedIndex)].Intensity;
            _module.SaveTypingSettings(
                DelayCombo.SelectedIndex + 1,
                intervalMs,
                intensity != null,
                intensity ?? _module.Config.VariationIntensity,
                PunctuationToggle.IsChecked == true,
                ParagraphToggle.IsChecked == true,
                NaturalToggle.IsChecked == true,
                MistakeLevels[Math.Max(0, MistakesCombo.SelectedIndex)].Level);

            _module.SaveGeneralSettings(
                MonitorToggle.IsChecked == true,
                HistoryLimits[Math.Max(0, HistoryLimitCombo.SelectedIndex)],
                HotkeyToggle.IsChecked == true,
                SmartClipboardDefaults.Hotkeys[Math.Max(0, HotkeyCombo.SelectedIndex)].Key,
                ExclusionsInput.Text);

            _module.SaveInterfaceSettings(PreviewsToggle.IsChecked == true, TimestampsToggle.IsChecked == true);
        }

        // ---- Speed ---------------------------------------------------------------------------

        private void Speed_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || SpeedCombo.SelectedIndex < 0) return;

            // Custom starts from the current speed; the number field takes it from there.
            bool custom = SpeedCombo.SelectedIndex >= Speeds.Length;
            if (!custom) Save(TypingTiming.IntervalForSpeed(Speeds[SpeedCombo.SelectedIndex].WordsPerMinute));
            ShowCustomSpeed(custom);
        }

        private void ShowCustomSpeed(bool show)
        {
            CustomSpeedInput.Text = TypingTiming.SpeedForInterval(_module.Config.IntervalMs)
                .ToString(CultureInfo.InvariantCulture);
            CustomSpeedRow.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Slower_Click(object sender, RoutedEventArgs e)
        {
            StepSpeed(-1);
        }

        private void Faster_Click(object sender, RoutedEventArgs e)
        {
            StepSpeed(1);
        }

        private void StepSpeed(int direction)
        {
            int interval = _module.Config.IntervalMs;
            int speed = TypingTiming.SpeedForInterval(interval);
            int next = TypingTiming.IntervalForSpeed(speed + direction * (speed < 100 ? 5 : 20));

            // At very high speeds one step is less than a millisecond per key.
            if (next == interval) next = TypingTiming.ClampInterval(interval - direction);
            Save(next);
            ShowCustomSpeed(true);
        }

        private void CustomSpeed_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            CommitCustomSpeed();
            e.Handled = true;
        }

        private void CustomSpeed_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            CommitCustomSpeed();
        }

        private void CommitCustomSpeed()
        {
            string typed = CustomSpeedInput.Text?.Trim();
            if (int.TryParse(typed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int speed)
                && speed != TypingTiming.SpeedForInterval(_module.Config.IntervalMs))
            {
                ApplyCustomSpeed(speed);
                return;
            }

            ShowCustomSpeed(true);
        }

        private void ApplyCustomSpeed(int wordsPerMinute)
        {
            Save(TypingTiming.IntervalForSpeed(wordsPerMinute));
            ShowCustomSpeed(true);
        }

        // ---- Try it --------------------------------------------------------------------------

        /// <summary>Plays the plan the typing engine would follow, on this page only.</summary>
        private void Sample_Click(object sender, RoutedEventArgs e)
        {
            if (_samplePlan != null)
            {
                StopSample();
                return;
            }

            _samplePlan = HumanTyping.Plan(Sample, _module.Config.TypingOptions(), new Random());
            _sampleIndex = 0;
            _sampleDue = 0;
            _sampleBuffer.Clear();
            SampleText.Text = string.Empty;
            SampleButton.Content = "Stop";
            _sampleClock.Restart();
            _sampleTimer.Interval = TimeSpan.FromMilliseconds(15);
            _sampleTimer.Start();
        }

        private void OnSampleTick(object sender, EventArgs e)
        {
            while (_sampleIndex < _samplePlan.Count && _sampleClock.ElapsedMilliseconds >= _sampleDue)
            {
                Keystroke stroke = _samplePlan[_sampleIndex++];
                if (stroke.Action == KeyAction.Character) _sampleBuffer.Append(stroke.Character);
                else if (stroke.Action == KeyAction.Backspace && _sampleBuffer.Length > 0) _sampleBuffer.Length--;
                _sampleDue += stroke.DelayMs;
            }

            SampleText.Text = _sampleBuffer.ToString();
            if (_sampleIndex >= _samplePlan.Count) StopSample();
        }

        private void StopSample()
        {
            _sampleTimer.Stop();
            _samplePlan = null;
            SampleText.Text = Sample;
            SampleButton.Content = "Try it";
        }
    }
}
