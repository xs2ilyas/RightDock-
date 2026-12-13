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
        private static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        private static readonly FontFamily Display = new FontFamily("Segoe UI Variable Display, Segoe UI");

        /// <summary>A clickable stat tile: icon tile, big value, label and a muted detail line.</summary>
        internal static Button StatTile(FrameworkElement host, string iconKey, Brush accent, Brush accentSoft,
            string value, string label, string detail, Action onClick, double valueSize = 22)
        {
            var icon = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(9),
                Background = accentSoft,
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = IconRepository.CreateIconElement(iconKey, 16, accent),
            };
            if (icon.Child is FrameworkElement glyph)
            {
                glyph.HorizontalAlignment = HorizontalAlignment.Center;
                glyph.VerticalAlignment = VerticalAlignment.Center;
            }

            var stack = new StackPanel();
            stack.Children.Add(icon);
            stack.Children.Add(new TextBlock
            {
                Text = value,
                FontFamily = Display,
                FontSize = valueSize,
                FontWeight = FontWeights.SemiBold,
                Foreground = Palette.Text,
                Margin = new Thickness(0, 10, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            stack.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11.5,
                Foreground = Palette.TextSecondary,
                Margin = new Thickness(0, 1, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            if (!string.IsNullOrEmpty(detail))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = detail,
                    FontSize = 10.5,
                    Foreground = Palette.TextMuted,
                    Margin = new Thickness(0, 2, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
            }

            var button = new Button
            {
                Style = (Style)host.FindResource("MdTileButton"),
                Content = stack,
                Margin = new Thickness(4),
            };
            AutomationProperties.SetName(button, label + ": " + value);
            button.Click += (_, __) => onClick?.Invoke();
            return button;
        }

        /// <summary>A list row with a leading dot/glyph, title, meta line and optional trailing badge.</summary>
        internal static FrameworkElement Row(FrameworkElement host, string title, string meta, Brush markBrush,
            string badge, Brush badgeBrush, Brush badgeBackground, Action onClick, bool strike = false,
            Brush metaBrush = null)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var mark = new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = markBrush ?? Palette.Accent,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0),
            };

            var text = new StackPanel { Margin = new Thickness(11, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var titleBlock = new TextBlock
            {
                Text = title,
                FontSize = 12,
                Foreground = strike ? Palette.TextMuted : Palette.Text,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            if (strike) titleBlock.TextDecorations = TextDecorations.Strikethrough;
            text.Children.Add(titleBlock);

            if (!string.IsNullOrEmpty(meta))
            {
                text.Children.Add(new TextBlock
                {
                    Text = meta,
                    FontSize = 10.5,
                    Foreground = metaBrush ?? Palette.TextMuted,
                    Margin = new Thickness(0, 1, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
            }

            Grid.SetColumn(text, 1);
            grid.Children.Add(mark);
            grid.Children.Add(text);

            if (!string.IsNullOrEmpty(badge))
            {
                var pill = Badge(badge, badgeBrush ?? Palette.Accent, badgeBackground ?? Palette.AccentSoft);
                Grid.SetColumn(pill, 2);
                grid.Children.Add(pill);
            }

            var button = new Button
            {
                Style = (Style)host.FindResource("MdRowButton"),
                Content = grid,
                Margin = new Thickness(-6, 0, -6, 0),
            };
            AutomationProperties.SetName(button, title);
            button.Click += (_, __) => onClick?.Invoke();
            return button;
        }

        internal static Border Badge(string text, Brush foreground, Brush background)
        {
            return new Border
            {
                Background = background,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 2, 8, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = foreground,
                },
            };
        }

        internal static TextBlock Empty(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11,
                Foreground = Palette.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(1, 4, 0, 4),
            };
        }

        internal static string TaskMeta(TaskItem task)
        {
            if (task.IsCompleted) return "Done";
            if (task.IsOverdue) return "Overdue · " + ModuleUtil.FormatDue(task.DueUtc);
            if (task.DueUtc.HasValue) return ModuleUtil.FormatDue(task.DueUtc);
            return string.IsNullOrWhiteSpace(task.CategoryName) ? "No due time" : task.CategoryName;
        }

        internal static string Plural(int count, string one, string many)
        {
            return count + " " + (count == 1 ? one : many);
        }

        internal static TextBlock Glyph(string glyph, double size, Brush brush)
        {
            return new TextBlock
            {
                Text = glyph,
                FontFamily = Icons,
                FontSize = size,
                Foreground = brush,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }
    }
}
