using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using RightDock.Data;

namespace RightDock.Modules.Reminders
{
    /// <summary>Reminder rows and header text shared by the small and the full reminder panel.</summary>
    internal static class ReminderUi
    {
        internal static FrameworkElement Row(FrameworkElement host, ReminderItem item, bool selected,
            Action onComplete, Action<int> onSnooze, Action onOpen)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            grid.Children.Add(TimeBlock(item));

            var text = new StackPanel { Margin = new Thickness(11, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(PanelUi.Title(item.Title));
            text.Children.Add(PanelUi.Meta(Meta(item), item.IsOverdue ? Palette.Danger : null));
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            Button snooze = null;
            snooze = PanelUi.IconButton(host, PanelUi.GlyphClock, "Snooze", "Snooze " + item.Title,
                () => OpenSnoozeMenu(snooze, onSnooze));
            snooze.Margin = new Thickness(0, 0, 5, 0);
            Grid.SetColumn(snooze, 2);
            grid.Children.Add(snooze);

            var check = new ToggleButton
            {
                Style = (Style)host.FindResource("MdRoundCheck"),
                IsChecked = false,
                ToolTip = "Mark as done",
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(check, "Complete reminder " + item.Title);
            check.Checked += (_, __) => onComplete();
            Grid.SetColumn(check, 3);
            grid.Children.Add(check);

            Button card = PanelUi.RowCard(host, grid, "Edit reminder " + item.Title, onOpen, selected);
            card.Padding = new Thickness(7, 7, 11, 7);
            return card;
        }

        /// <summary>The time in a tinted block: the clock when it is close, the date when it is not.</summary>
        private static FrameworkElement TimeBlock(ReminderItem item)
        {
            DateTime due = item.EffectiveDueUtc.ToLocalTime();
            DateTime today = DateTime.Today;
            string big;
            string small;
            if (due.Date == today || due.Date == today.AddDays(1))
            {
                big = due.ToString("HH:mm");
                small = due.Date == today ? "Today" : "Tomorrow";
            }
            else
            {
                big = due.ToString("MMM d");
                small = due.ToString("ddd HH:mm");
            }

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var time = new TextBlock
            {
                Text = big,
                FontFamily = PanelUi.Display,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            var day = new TextBlock
            {
                Text = small,
                FontSize = 10.5,
                Foreground = Palette.TextSecondary,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            stack.Children.Add(time);
            stack.Children.Add(day);

            var block = new Border
            {
                Width = 66,
                Height = 44,
                CornerRadius = new CornerRadius(9),
                Child = stack,
            };
            if (item.IsOverdue)
            {
                time.Foreground = Palette.Danger;
                block.Background = Palette.DangerSoft;
            }
            else
            {
                PanelUi.UseAccent(time);
                block.SetResourceReference(Border.BackgroundProperty, PanelUi.AccentSoftKey);
            }

            return block;
        }

        internal static string Meta(ReminderItem item)
        {
            bool repeats = !string.IsNullOrWhiteSpace(item.Recurrence) && item.Recurrence != "none";
            var parts = new List<string>();
            if (item.IsOverdue) parts.Add("Overdue");
            else if (item.SnoozeUntilUtc.HasValue) parts.Add("Snoozed");
            if (repeats) parts.Add(ModuleUtil.RecurrenceLabel(item.Recurrence));
            return parts.Count == 0 ? "Once" : string.Join(", ", parts);
        }

        internal static string Headline(IReadOnlyCollection<ReminderItem> active)
        {
            int overdue = active.Count(item => item.IsOverdue);
            if (overdue > 0) return overdue + " overdue";

            ReminderItem next = Next(active);
            return next == null ? "Nothing scheduled" : "Next: " + ModuleUtil.FormatDue(next.EffectiveDueUtc);
        }

        internal static string HeadlineDetail(IReadOnlyCollection<ReminderItem> active)
        {
            ReminderItem next = active.Where(item => item.IsOverdue).OrderBy(item => item.EffectiveDueUtc).FirstOrDefault()
                ?? Next(active);
            return next == null ? "Add a reminder and Right Dock will ring when it is due." : next.Title;
        }

        private static ReminderItem Next(IEnumerable<ReminderItem> active)
        {
            return active.OrderBy(item => item.EffectiveDueUtc).FirstOrDefault();
        }

        private static void OpenSnoozeMenu(FrameworkElement anchor, Action<int> onSnooze)
        {
            var menu = new ContextMenu();
            foreach ((string label, int minutes) in new[]
                { ("5 minutes", 5), ("10 minutes", 10), ("30 minutes", 30), ("1 hour", 60) })
            {
                var entry = new MenuItem { Header = label };
                entry.Click += (_, __) => onSnooze(minutes);
                menu.Items.Add(entry);
            }

            menu.PlacementTarget = anchor;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }
}
