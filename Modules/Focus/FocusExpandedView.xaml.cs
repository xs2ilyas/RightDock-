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
    public partial class FocusExpandedView : UserControl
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

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _module.Changed += Refresh;
            Refresh();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _module.Changed -= Refresh;
        }

        private void Refresh()
        {
            _syncing = true;
            try
            {
                bool isBreak = _module.Phase == FocusPhase.Break;
                PhaseText.Text = isBreak ? "BREAK" : "FOCUS";
                StateText.Text = _module.IsRunning ? (isBreak ? "On a break" : "Focusing")
                    : _module.IsPaused ? "Paused" : "Ready";

                ClockText.Text = ModuleUtil.FormatClock(_module.RemainingSeconds);
                Ring.RingBrush = isBreak ? Palette.Info : Palette.Accent;
                Ring.Value = _module.RemainingFraction;

                PlanText.Text = _module.FocusMinutes + " min focus · " + _module.BreakMinutes + " min break";
                TaskText.Text = string.IsNullOrWhiteSpace(_module.TaskTitle)
                    ? "No task linked"
                    : "Working on " + _module.TaskTitle;

                PrimaryButton.Content = _module.IsRunning ? "Pause"
                    : _module.IsPaused ? "Resume"
                    : isBreak ? "Start break" : "Start focus";

                int sessions = _module.Stats.TodaySessions;
                TodayValue.Text = ModuleUtil.FormatMinutes(_module.Stats.TodaySeconds);
                TodayMeta.Text = sessions + (sessions == 1 ? " session" : " sessions");

                int[] week = _module.Stats.DailySecondsOldestFirst;
                int weekTotal = week.Sum();
                WeekValue.Text = ModuleUtil.FormatMinutes(weekTotal);
                WeekMeta.Text = "Avg " + ModuleUtil.FormatMinutes(weekTotal / 7) + " a day";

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
                    Background = value > 0 ? (today ? Palette.Accent : Palette.AccentSoftStrong) : Brushes.Transparent,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    ToolTip = value > 0 ? ModuleUtil.FormatMinutes(value) : "No focus",
                });
                barHost.Children.Add(new TextBlock
                {
                    Text = value > 0 ? (value / 60) + "m" : string.Empty,
                    FontSize = 9.5,
                    Foreground = Palette.TextMuted,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                });

                var column = new StackPanel { Margin = new Thickness(3, 0, 3, 0) };
                column.Children.Add(barHost);
                column.Children.Add(new TextBlock
                {
                    Text = ModuleUtil.FormatDay(DateTime.Today.AddDays(i - 6)),
                    FontSize = 10.5,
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
            HistorySummary.Text = items.Count == 0 ? string.Empty : items.Count + " shown";

            for (int index = 0; index < items.Count; index++)
            {
                FocusSessionItem session = items[index];

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var dot = new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(9),
                    Background = session.IsCompleted ? Palette.AccentSoft : Palette.WarningSoft,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = session.IsCompleted ? "" : "",
                        FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                        FontSize = 12,
                        Foreground = session.IsCompleted ? Palette.Accent : Palette.Warning,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                };

                var text = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(session.TaskTitle) ? "Focus session" : session.TaskTitle,
                    Foreground = Palette.Text,
                    FontSize = 12.5,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
                text.Children.Add(new TextBlock
                {
                    Text = ModuleUtil.FormatHistoryTime(session.StartedUtc) + "  ·  "
                        + ModuleUtil.FormatMinutes(session.ActualSeconds) + " of "
                        + ModuleUtil.FormatMinutes(session.PlannedSeconds),
                    Foreground = Palette.TextMuted,
                    FontSize = 10.5,
                    Margin = new Thickness(0, 2, 0, 0),
                });
                Grid.SetColumn(text, 1);

                var status = new Border
                {
                    Background = session.IsCompleted ? Palette.AccentSoft : Palette.WarningSoft,
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(9, 3, 9, 3),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = session.IsCompleted ? "Completed" : "Ended early",
                        Foreground = session.IsCompleted ? Palette.Accent : Palette.Warning,
                        FontSize = 10.5,
                        FontWeight = FontWeights.SemiBold,
                    },
                };
                Grid.SetColumn(status, 2);

                grid.Children.Add(dot);
                grid.Children.Add(text);
                grid.Children.Add(status);

                HistoryPanel.Children.Add(new Border
                {
                    BorderBrush = Palette.Divider,
                    BorderThickness = new Thickness(0, 0, 0, index == items.Count - 1 ? 0 : 1),
                    Padding = new Thickness(0, 10, 0, 10),
                    Child = grid,
                });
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
