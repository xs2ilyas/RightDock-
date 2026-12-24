using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using RightDock.Data;

namespace RightDock.Modules.Focus
{
    public partial class FocusExpandedView : UserControl, IPanelHeadline
    {
        private readonly FocusModule _module;
        private bool _syncing;
        private string _taskKey;
        private string _statsKey;
        private string _historyKey;

        internal FocusExpandedView(FocusModule module)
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
            ModuleAccent.Changed += Repaint;
            Refresh();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _module.Changed -= Refresh;
            ModuleAccent.Changed -= Repaint;
        }

        private void Repaint()
        {
            _statsKey = null;
            _historyKey = null;
            Refresh();
        }

        private void Refresh()
        {
            _syncing = true;
            try
            {
                bool isBreak = _module.Phase == FocusPhase.Break;
                StateText.Text = _module.IsRunning ? (isBreak ? "On a break" : "Focusing")
                    : _module.IsPaused ? "Paused" : isBreak ? "Break is ready" : "Ready";

                ClockText.Text = ModuleUtil.FormatClock(_module.RemainingSeconds);
                Ring.RingBrush = (isBreak ? ModuleAccent.Break : ModuleAccent.Focus).Brush;
                Ring.Value = _module.RemainingFraction;

                PlanText.Text = _module.FocusMinutes + " min focus, " + _module.BreakMinutes + " min break";
                TaskText.Text = string.IsNullOrWhiteSpace(_module.TaskTitle)
                    ? "No task linked"
                    : "Working on " + _module.TaskTitle;

                PrimaryButton.Content = _module.IsRunning ? "Pause"
                    : _module.IsPaused ? "Resume"
                    : isBreak ? "Start break" : "Start focus";

                ShowScreenBreaks();

                int sessions = _module.Stats.TodaySessions;
                int[] week = _module.Stats.DailySecondsOldestFirst;
                SetHeadline(_module.Stats.TodaySeconds <= 0
                        ? "Ready to focus"
                        : ModuleUtil.FormatMinutes(_module.Stats.TodaySeconds) + " today",
                    sessions == 0
                        ? "No sessions yet today"
                        : sessions + (sessions == 1 ? " session" : " sessions") + ", "
                            + ModuleUtil.FormatMinutes(week.Sum() / 7) + " a day on average this week");

                string taskKey = (_module.IsActive ? "1" : "0") + "|" + (_module.SelectedTaskId ?? string.Empty);
                if (taskKey != _taskKey)
                {
                    _taskKey = taskKey;
                    BuildTasks();
                }

                string statsKey = string.Join(",", week);
                if (statsKey != _statsKey)
                {
                    _statsKey = statsKey;
                    BuildStats();
                }

                string historyKey = _module.History.Count == 0
                    ? "0"
                    : _module.History.Count + ":" + _module.History[0].Id + ":" + _module.History[0].EndedUtc;
                if (historyKey != _historyKey)
                {
                    _historyKey = historyKey;
                    BuildHistory();
                }
            }
            finally
            {
                _syncing = false;
            }
        }

        private void ShowScreenBreaks()
        {
            ScreenBreaks breaks = _module.Breaks;
            ScreenBreakToggle.IsChecked = breaks.Enabled;
            ScreenBreakText.Text = breaks.Status;
            ScreenBreakHint.Text = "A reminder to rest your eyes and stretch. It is left out during a focus break.";
            foreach (ToggleButton chip in new[] { Minutes15, Minutes30, Minutes45, Minutes60 })
            {
                chip.IsChecked = (string)chip.Tag == breaks.Minutes.ToString();
            }

            if (!BreakMinutesInput.IsKeyboardFocused) BreakMinutesInput.Text = breaks.Minutes.ToString();
        }

        private void ScreenBreak_Click(object sender, RoutedEventArgs e)
        {
            _module.Breaks.SetEnabled(ScreenBreakToggle.IsChecked == true);
        }

        private void BreakMinutes_Click(object sender, RoutedEventArgs e)
        {
            _module.Breaks.SetMinutes(int.Parse((string)((ToggleButton)sender).Tag));
        }

        private void ApplyBreakMinutes_Click(object sender, RoutedEventArgs e)
        {
            if (int.TryParse(BreakMinutesInput.Text.Trim(), out int minutes) && minutes >= 1 && minutes <= 240)
            {
                _module.Breaks.SetMinutes(minutes);
                return;
            }

            ScreenBreakHint.Text = "Enter a whole number between 1 and 240 minutes.";
        }

        private void RemindNow_Click(object sender, RoutedEventArgs e)
        {
            _module.Breaks.RemindNow();
        }

        private void BuildTasks()
        {
            TaskPanel.Children.Clear();

            List<TaskItem> tasks = _module.GetActiveTasks();
            bool locked = _module.IsActive && _module.Phase == FocusPhase.Focus;

            TaskHint.Text = locked
                ? "The linked task is locked while a focus session runs."
                : tasks.Count == 0
                    ? "No open tasks yet. Add tasks in the Tasks module."
                    : "Pick a task to record it with the session.";

            TaskPanel.Children.Add(CreateTaskChip(null, "No task", _module.SelectedTaskId == null, locked));
            foreach (TaskItem task in tasks)
            {
                TaskPanel.Children.Add(CreateTaskChip(task.Id, task.Title, _module.SelectedTaskId == task.Id, locked));
            }
        }

        private FrameworkElement CreateTaskChip(string taskId, string title, bool selected, bool locked)
        {
            var chip = new ToggleButton
            {
                Style = (Style)FindResource("MdChip"),
                Content = title.Length > 30 ? title.Substring(0, 29) + "…" : title,
                IsChecked = selected,
                IsEnabled = !locked,
                Tag = taskId,
                ToolTip = title,
            };
            AutomationProperties.SetName(chip, "Focus task " + title);

            chip.Click += (_, __) =>
            {
                if (_syncing) return;
                _module.SetTask(taskId, taskId == null ? null : title);
            };

            return chip;
        }

        private void BuildStats()
        {
            StatsGrid.Children.Clear();

            int[] values = _module.Stats.DailySecondsOldestFirst;
            int max = values.Length == 0 ? 0 : values.Max();
            int total = values.Sum();

            WeekTotal.Text = total > 0 ? ModuleUtil.FormatMinutes(total) + " total" : "No focus time yet";

            for (int i = 0; i < values.Length; i++)
            {
                int value = values[i];
                bool today = i == values.Length - 1;
                double height = max <= 0 ? 4 : Math.Max(4, 86.0 * value / max);

                var barHost = new Grid { Height = 104, VerticalAlignment = VerticalAlignment.Bottom };
                barHost.Children.Add(new Border
                {
                    Height = 90,
                    Width = 26,
                    CornerRadius = new CornerRadius(7),
                    Background = Palette.Track,
                    VerticalAlignment = VerticalAlignment.Bottom,
                });
                barHost.Children.Add(new Border
                {
                    Height = height,
                    Width = 26,
                    CornerRadius = new CornerRadius(7),
                    Background = value > 0 ? (today ? ModuleAccent.Focus.Brush : ModuleAccent.Focus.Line) : Brushes.Transparent,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    ToolTip = value > 0 ? ModuleUtil.FormatMinutes(value) : "No focus",
                });
                barHost.Children.Add(new TextBlock
                {
                    Text = value > 0 ? (value / 60) + "m" : string.Empty,
                    FontSize = 10.5,
                    Foreground = Palette.TextMuted,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                });

                var column = new StackPanel { Margin = new Thickness(3, 0, 3, 0) };
                column.Children.Add(barHost);
                column.Children.Add(new TextBlock
                {
                    Text = ModuleUtil.FormatDay(DateTime.Today.AddDays(i - 6)),
                    FontSize = 11.5,
                    FontWeight = today ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = today ? Palette.Text : Palette.TextMuted,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 7, 0, 0),
                });

                StatsGrid.Children.Add(column);
            }
        }

        private void BuildHistory()
        {
            HistoryPanel.Children.Clear();

            List<FocusSessionItem> items = _module.History.ToList();
            EmptyHistory.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            foreach (FocusSessionItem session in items)
            {
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var dot = new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(9),
                    Background = session.IsCompleted ? ModuleAccent.Focus.Soft : Palette.WarningSoft,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = session.IsCompleted ? "" : "",
                        FontFamily = PanelUi.Icons,
                        FontSize = 12,
                        Foreground = session.IsCompleted ? ModuleAccent.Focus.Brush : Palette.Warning,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                };

                var text = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(PanelUi.Title(string.IsNullOrWhiteSpace(session.TaskTitle)
                    ? "Focus session"
                    : session.TaskTitle));
                text.Children.Add(PanelUi.Meta(ModuleUtil.FormatHistoryTime(session.StartedUtc) + ", "
                    + ModuleUtil.FormatMinutes(session.ActualSeconds) + " of "
                    + ModuleUtil.FormatMinutes(session.PlannedSeconds)));
                Grid.SetColumn(text, 1);

                var status = new Border
                {
                    Background = session.IsCompleted ? ModuleAccent.Focus.Soft : Palette.WarningSoft,
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(9, 3, 9, 3),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = session.IsCompleted ? "Completed" : "Ended early",
                        Foreground = session.IsCompleted ? ModuleAccent.Focus.Brush : Palette.Warning,
                        FontSize = 11,
                        FontWeight = FontWeights.SemiBold,
                    },
                };
                Grid.SetColumn(status, 2);

                grid.Children.Add(dot);
                grid.Children.Add(text);
                grid.Children.Add(status);

                HistoryPanel.Children.Add(PanelUi.Card(grid));
            }
        }

        private void Primary_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            _module.Toggle();
        }

        private void OpenTimer_Click(object sender, RoutedEventArgs e)
        {
            _module.ShowWindow();
        }
    }
}
