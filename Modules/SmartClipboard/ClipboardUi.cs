using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RightDock.Modules.SmartClipboard
{
    /// <summary>The clip card shared by the small panel and the full manager.</summary>
    internal static class ClipboardUi
    {
        internal static Button PinButton(FrameworkElement host, bool pinned, string item, Action onClick)
        {
            return PanelUi.IconButton(host, pinned ? PanelUi.GlyphUnpin : PanelUi.GlyphPin,
                pinned ? "Unpin" : "Pin to the top", (pinned ? "Unpin " : "Pin ") + item, onClick, active: pinned);
        }

        /// <summary>A clip: the text, when it was copied, Copy and Type on the left, the rest as icons.</summary>
        internal static Border Card(FrameworkElement host, string title, string content, bool expanded, string meta, bool pinned, string item,
            Action onCopy, Action onType, List<UIElement> icons)
        {
            var stack = new StackPanel();
            if (!string.IsNullOrEmpty(title))
            {
                TextBlock heading = PanelUi.Title(title);
                heading.FontWeight = FontWeights.SemiBold;
                heading.Margin = new Thickness(0, 0, 0, 2);
                stack.Children.Add(heading);
            }

            if (expanded)
            {
                stack.Children.Add(new TextBox
                {
                    Text = content,
                    IsReadOnly = true,
                    IsReadOnlyCaretVisible = false,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = Palette.Text,
                    FontSize = 12.5,
                    TextWrapping = TextWrapping.Wrap,
                    MaxHeight = 180,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Padding = new Thickness(0),
                });
            }
            else if (!string.IsNullOrEmpty(content))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = SmartClipboardModule.Preview(content, 220),
                    Foreground = title == null ? Palette.Text : Palette.TextSecondary,
                    FontSize = title == null ? 12.5 : 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxHeight = 34,
                });
            }

            if (!string.IsNullOrEmpty(meta)) stack.Children.Add(PanelUi.Meta(meta));

            var actions = new Grid { Margin = new Thickness(0, 7, 0, 0) };
            var main = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            main.Children.Add(PanelUi.SoftButton(host, "Copy", "Put it back on the clipboard", "Copy " + item, onCopy));
            main.Children.Add(PanelUi.SoftButton(host, "Type", "Type it into the last app you used", "Type " + item, onType));
            actions.Children.Add(main);

            var side = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            foreach (UIElement icon in icons) side.Children.Add(icon);
            actions.Children.Add(side);
            stack.Children.Add(actions);

            return PanelUi.Card(stack, tinted: pinned);
        }
    }
}
