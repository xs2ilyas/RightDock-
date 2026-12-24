using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using RightDock.Data;

namespace RightDock.Modules.Tasks
{
    /// <summary>Task rows and header text shared by the small and the full task panel.</summary>
    internal static class TaskUi
    {
        internal static FrameworkElement Row(FrameworkElement host, TaskItem task, bool selected,
            TaskFocusState focus, Action<bool> onComplete, Action onFocus, Action onOpen)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // The ring carries the priority colour, so a glance down the list shows what matters.
            var check = new ToggleButton
            {
                Style = (Style)host.FindResource("MdRoundCheck"),
                BorderBrush = ModuleUtil.PriorityBrush(task.Priority),
                IsChecked = task.IsCompleted,
                ToolTip = ModuleUtil.PriorityName(task.Priority) + " priority. Click to "
                    + (task.IsCompleted ? "reopen." : "complete."),
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(check, "Complete " + task.Title);
            check.Checked += (_, __) => onComplete(true);
            check.Unchecked += (_, __) => onComplete(false);

            var text = new StackPanel { Margin = new Thickness(11, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(PanelUi.Title(task.Title, task.IsCompleted));

            string meta = Meta(task, focus);
            if (!string.IsNullOrEmpty(meta))
            {
                text.Children.Add(PanelUi.Meta(meta, task.IsOverdue ? Palette.Danger : null));
            }
            Grid.SetColumn(text, 1);

            grid.Children.Add(check);
            grid.Children.Add(text);

            if (focus != TaskFocusState.Unavailable)
            {
                bool running = focus == TaskFocusState.Running;
                Button play = PanelUi.IconButton(host, running ? PanelUi.GlyphPause : PanelUi.GlyphPlay,
                    running ? "Pause the focus timer" : focus == TaskFocusState.Paused ? "Resume the focus timer" : "Focus on this task",
                    (running ? "Pause focus on " : "Focus on ") + task.Title, onFocus,
                    active: focus != TaskFocusState.Ready);
                Grid.SetColumn(play, 2);
                grid.Children.Add(play);
            }

            return PanelUi.RowCard(host, grid, "Edit task " + task.Title, onOpen, selected);
        }

        internal static string Meta(TaskItem task, TaskFocusState focus = TaskFocusState.Unavailable)
        {
            var parts = new List<string>();

            if (focus == TaskFocusState.Running) parts.Add("Focusing now");
            else if (focus == TaskFocusState.Paused) parts.Add("Focus paused");

            if (task.IsCompleted)
            {
                if (task.CompletedUtc.HasValue)
                {
                    parts.Add("Completed " + ModuleUtil.FormatHistoryTime(task.CompletedUtc.Value));
                }
            }
            else if (task.DueUtc.HasValue)
            {
                parts.Add((task.IsOverdue ? "Overdue since " : string.Empty) + ModuleUtil.FormatDue(task.DueUtc));
            }

            if (!string.IsNullOrWhiteSpace(task.CategoryName)) parts.Add(task.CategoryName);
            if (!string.IsNullOrWhiteSpace(task.ProjectName)) parts.Add(task.ProjectName);
            if (!string.IsNullOrWhiteSpace(task.Recurrence) && task.Recurrence != "none")
            {
                parts.Add(ModuleUtil.RecurrenceLabel(task.Recurrence));
            }

            if (task.FocusSeconds > 0) parts.Add(ModuleUtil.FormatDuration(task.FocusSeconds) + " focused");

            return string.Join(", ", parts);
        }

        internal static string TodayHeadline(IReadOnlyCollection<TaskItem> today)
        {
            int open = today.Count(task => !task.IsCompleted);
            if (open > 0) return open + " to do today";
            return today.Count > 0 ? "All done for today" : "Nothing due today";
        }

        internal static string TodayDetail(IReadOnlyCollection<TaskItem> today)
        {
            string date = DateTime.Today.ToString("dddd, MMMM d");
            int overdue = today.Count(task => task.IsOverdue);
            return overdue > 0 ? date + ". " + overdue + " overdue." : date;
        }
    }
}
