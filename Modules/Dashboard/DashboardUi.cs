using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using RightDock.Data;

namespace RightDock.Modules.Dashboard
{
    /// <summary>Small builders shared by the compact and full dashboard views.</summary>
    internal static class DashboardUi
    {
        /// <summary>A stat tile painted in the colour of the module it opens.</summary>
        internal static Button StatTile(FrameworkElement host, string iconKey, ModuleAccent accent,
            string value, string label, string detail, Action onClick, double valueSize = 24)
        {
            var top = new Grid();
            top.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12,
                Foreground = Palette.TextSecondary,
                Margin = new Thickness(0, 0, 24, 0),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            FrameworkElement icon = IconRepository.CreateIconElement(iconKey, 17, accent.Brush);
            if (icon != null)
            {
                icon.HorizontalAlignment = HorizontalAlignment.Right;
                icon.VerticalAlignment = VerticalAlignment.Center;
                top.Children.Add(icon);
            }

            var stack = new StackPanel();
            stack.Children.Add(top);
            // A long value such as "12 h 40 min" gets smaller on a narrow tile, never cut off.
            stack.Children.Add(new Viewbox
            {
                Height = Math.Ceiling(valueSize * 1.36),
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 5, 0, 0),
                Child = new TextBlock
                {
                    Text = value,
                    FontFamily = PanelUi.Display,
                    FontSize = valueSize,
                    FontWeight = FontWeights.Bold,
                    Foreground = accent.Brush,
                },
            });
            if (!string.IsNullOrEmpty(detail)) stack.Children.Add(PanelUi.Meta(detail, Palette.TextSecondary));

            var button = new Button
            {
                Style = (Style)host.FindResource("MdTileButton"),
                Background = accent.Soft,
                Content = stack,
                Margin = new Thickness(4),
            };
            AutomationProperties.SetName(button, label + ": " + value);
            button.Click += (_, __) => onClick?.Invoke();
            return button;
        }

        /// <summary>A list row with a colour bar, title, meta line and an optional trailing badge.</summary>
        internal static FrameworkElement Row(FrameworkElement host, string title, string meta, Brush markBrush,
            string badge, Brush badgeBrush, Brush badgeBackground, Action onClick, bool strike = false,
            Brush metaBrush = null)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            grid.Children.Add(new Border
            {
                Width = 4,
                CornerRadius = new CornerRadius(2),
                Background = markBrush ?? Palette.Accent,
                Margin = new Thickness(0, 2, 0, 2),
            });

            var text = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(PanelUi.Title(title, strike));
            if (!string.IsNullOrEmpty(meta)) text.Children.Add(PanelUi.Meta(meta, metaBrush));
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            if (!string.IsNullOrEmpty(badge))
            {
                Border pill = Badge(badge, badgeBrush ?? Palette.TextSecondary, badgeBackground ?? Palette.Control);
                Grid.SetColumn(pill, 2);
                grid.Children.Add(pill);
            }

            return PanelUi.RowCard(host, grid, title, onClick);
        }

        internal static Border Badge(string text, Brush foreground, Brush background)
        {
            return new Border
            {
                Background = background,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 2, 8, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = foreground,
                },
            };
        }

        internal static string TaskMeta(TaskItem task)
        {
            if (task.IsCompleted) return "Done";
            if (task.IsOverdue) return "Overdue since " + ModuleUtil.FormatDue(task.DueUtc);
            if (task.DueUtc.HasValue) return ModuleUtil.FormatDue(task.DueUtc);
            return string.IsNullOrWhiteSpace(task.CategoryName) ? "No due time" : task.CategoryName;
        }

        internal static string Plural(int count, string one, string many)
        {
            return count + " " + (count == 1 ? one : many);
        }

        /// <summary>"2 tasks due, 1 reminder" for the panel header.</summary>
        internal static string DaySummary(DashboardSnapshot snapshot)
        {
            string tasks = snapshot.Tasks.DueToday == 0
                ? "No tasks due"
                : Plural(snapshot.Tasks.DueToday, "task", "tasks") + " due";
            string reminders = snapshot.RemindersActive == 0
                ? "no reminders"
                : Plural(snapshot.RemindersActive, "reminder", "reminders");
            return tasks + " and " + reminders;
        }
    }
}
