using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using RightDock.Data;

namespace RightDock.Modules.QuickTools
{
    public partial class QuickToolsExpandedView : UserControl, IPanelHeadline
    {
        private readonly QuickToolsModule _module;
        private readonly List<ToggleButton> _patternChips = new List<ToggleButton>();
        private int _cycles = 5;
        private bool _syncing;

        internal QuickToolsExpandedView(QuickToolsModule module)
        {
            _module = module;
            InitializeComponent();

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        public string Headline { get; private set; }

        public string HeadlineDetail { get; private set; }

        public event Action HeadlineChanged;

        private void SetHeadline(string headline, string detail)
        {
            Headline = headline;
            HeadlineDetail = detail;
            HeadlineChanged?.Invoke();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _module.Changed += Refresh;
            _module.BreathingTick += UpdateBreathUi;
            Refresh();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _module.Changed -= Refresh;
            _module.BreathingTick -= UpdateBreathUi;
        }

        private void Refresh()
        {
            _syncing = true;
            try
            {
                SetHeadline(_module.PanelHeadline, _module.PanelDetail);
                BuildNotes();
                BuildPatterns();
                BuildSessions();
                UpdateBreathStats();
                UpdateBreathUi();
                UpdateScreenBreakUi();
                UpdateCycleChips();
            }
            finally
            {
                _syncing = false;
            }
        }

        private void BuildNotes()
        {
            List<NoteItem> notes = _module.RecentNotes(8);
            EmptyNotesText.Visibility = notes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            NotePanel.Children.Clear();
            foreach (NoteItem note in notes)
            {
                string meta = ModuleUtil.FormatHistoryTime(note.UpdatedUtc);
                if (!string.IsNullOrWhiteSpace(note.Category)) meta += ", " + note.Category;

                var text = new StackPanel();
                text.Children.Add(PanelUi.Title(note.DisplayTitle));
                text.Children.Add(PanelUi.Meta(meta));
                NotePanel.Children.Add(PanelUi.RowCard(this, text, "Open note " + note.DisplayTitle,
                    () => _module.OpenNotes()));
            }
        }

        private void BuildPatterns()
        {
            PatternPanel.Children.Clear();
            _patternChips.Clear();

            foreach (BreathingPattern pattern in _module.Patterns)
            {
                string key = pattern.Key;
                var chip = new ToggleButton
                {
                    Style = (Style)FindResource("MdChip"),
                    Content = pattern.Name,
                    ToolTip = pattern.Detail,
                    IsChecked = string.Equals(key, _module.SelectedPattern.Key, StringComparison.Ordinal),
                    Tag = key,
                };
                AutomationProperties.SetName(chip, "Breathing pattern " + pattern.Name);
                chip.Click += (_, __) =>
                {
                    if (!_syncing) _module.SelectPattern(key);
                };

                _patternChips.Add(chip);
                PatternPanel.Children.Add(chip);
            }
        }

        private void BuildSessions()
        {
            List<BreathingSessionItem> sessions = _module.RecentBreathingSessions(4);
            EmptySessionsText.Visibility = sessions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            SessionPanel.Children.Clear();
            foreach (BreathingSessionItem session in sessions)
            {
                var grid = new Grid();
                grid.Children.Add(PanelUi.Title(session.PatternName + ", " + session.Cycles
                    + (session.Cycles == 1 ? " cycle" : " cycles")));
                TextBlock when = PanelUi.Meta(ModuleUtil.FormatHistoryTime(session.StartedUtc) + ", "
                    + ModuleUtil.FormatDuration(session.DurationSeconds));
                when.HorizontalAlignment = HorizontalAlignment.Right;
                when.VerticalAlignment = VerticalAlignment.Center;
                grid.Children.Add(when);
                SessionPanel.Children.Add(PanelUi.Card(grid));
            }
        }

        private void UpdateBreathStats()
        {
            BreathingStats stats = _module.BreathingStatistics();
            SessionSummaryText.Text = stats.TotalSessions == 0
                ? string.Empty
                : stats.TotalSessions + " in total, " + ModuleUtil.FormatDuration(stats.TotalSeconds);
        }

        private void UpdateBreathUi()
        {
            bool active = _module.IsBreathing;

            if (active)
            {
                PhaseTitleText.Text = _module.IsPaused ? "Paused" : _module.BreathPhaseName;
                PhaseDetailText.Text = _module.SelectedPattern.Name + ", " + _module.SelectedPattern.Detail;
                CycleText.Text = "Cycle " + _module.BreathCycle + " of " + _module.BreathTotalCycles + ", "
                    + ModuleUtil.FormatClock(_module.BreathElapsedSeconds);
            }
            else
            {
                PhaseTitleText.Text = "Guided breathing";
                PhaseDetailText.Text = string.IsNullOrWhiteSpace(_module.BreathStatus)
                    ? _module.SelectedPattern.Detail
                    : _module.BreathStatus;
                CycleText.Text = string.Empty;
            }

            Circle.Update(_module);
            StartButton.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
            PauseButton.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            PauseButton.Content = _module.IsPaused ? "Resume" : "Pause";
            StopButton.Visibility = PauseButton.Visibility;

            foreach (ToggleButton chip in _patternChips)
            {
                chip.IsEnabled = !active;
            }

            UpdateCycleChips();
        }

        private void UpdateCycleChips()
        {
            bool idle = !_module.IsBreathing;

            Cycles3.IsChecked = _cycles == 3;
            Cycles5.IsChecked = _cycles == 5;
            Cycles8.IsChecked = _cycles == 8;

            Cycles3.IsEnabled = idle;
            Cycles5.IsEnabled = idle;
            Cycles8.IsEnabled = idle;
        }

        private void UpdateScreenBreakUi()
        {
            ScreenBreakToggle.IsChecked = _module.ScreenBreakEnabled;
            NextBreakText.Text = _module.NextBreakText;
            ScreenBreakHint.Text = "Look 20 feet away for 20 seconds, then stand up and stretch.";

            int minutes = _module.ScreenBreakMinutes;
            Minutes15.IsChecked = minutes == 15;
            Minutes30.IsChecked = minutes == 30;
            Minutes45.IsChecked = minutes == 45;
            Minutes60.IsChecked = minutes == 60;

            if (!CustomMinutesInput.IsKeyboardFocused)
            {
                CustomMinutesInput.Text = minutes.ToString();
            }
        }

        private void SaveQuickNote_Click(object sender, RoutedEventArgs e)
        {
            SubmitQuickNote();
        }

        private void QuickNote_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                SubmitQuickNote();
            }
        }

        private void SubmitQuickNote()
        {
            string body = QuickNoteInput.Text;
            if (string.IsNullOrWhiteSpace(body)) return;

            if (_module.CaptureNote(body) == null)
            {
                QuickNoteStatus.Text = "Could not save the note.";
                return;
            }

            QuickNoteStatus.Text = "Saved to Notes.";
            QuickNoteInput.Text = string.Empty;
            QuickNoteInput.Focus();
        }

        private void OpenNotes_Click(object sender, RoutedEventArgs e)
        {
            _module.OpenNotes();
        }

        private void Start_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            _module.StartBreathing(_cycles);
        }

        private void Pause_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            _module.TogglePauseBreathing();
        }

        private void Stop_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            _module.StopBreathing(true);
        }

        private void Cycles_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;

            if (sender is ContentControl control
                && int.TryParse(control.Content?.ToString(), out int parsed))
            {
                _cycles = parsed;
            }

            UpdateCycleChips();
        }

        private void ScreenBreak_Changed(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            _module.SetScreenBreakEnabled(ScreenBreakToggle.IsChecked == true);
        }

        private void Minutes_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;

            if (sender is FrameworkElement element && element.Tag is string tag
                && int.TryParse(tag, out int minutes))
            {
                _module.SetScreenBreakMinutes(minutes);
            }
        }

        private void ApplyMinutes_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;

            if (!int.TryParse(CustomMinutesInput.Text.Trim(), out int minutes)
                || minutes < 1 || minutes > 240)
            {
                ScreenBreakHint.Text = "Enter a whole number between 1 and 240 minutes.";
                return;
            }

            _module.SetScreenBreakMinutes(minutes);
        }

        private void RemindNow_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            _module.FireBreakNow();
        }

        private void ResetTimer_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            _module.ResetScreenBreakTimer();
        }
    }
}
