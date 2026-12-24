using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace RightDock.Modules
{
    /// <summary>Small builders shared by the module panels, so every list looks and behaves alike.</summary>
    internal static class PanelUi
    {
        internal const string AccentKey = "Rd.Accent";
        internal const string AccentSoftKey = "Rd.AccentSoft";
        internal const string AccentLineKey = "Rd.AccentLine";
        internal const string OnAccentKey = "Rd.OnAccent";

        internal static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        internal static readonly FontFamily Display = new FontFamily("Segoe UI Variable Display, Segoe UI");

        // Glyphs that exist in both Segoe Fluent Icons (Windows 11) and Segoe MDL2 Assets (Windows 10).
        internal const string GlyphPin = "\uE718";
        internal const string GlyphUnpin = "\uE77A";
        internal const string GlyphEdit = "\uE70F";
        internal const string GlyphDelete = "\uE74D";
        internal const string GlyphSave = "\uE74E";
        internal const string GlyphClock = "\uE823";
        internal const string GlyphDuplicate = "\uE8C8";
        internal const string GlyphMore = "\uE70D";
        internal const string GlyphLess = "\uE70E";
        internal const string GlyphPlay = "\uE768";
        internal const string GlyphPause = "\uE769";

        /// <summary>Paints text in the colour of the panel it sits in.</summary>
        internal static void UseAccent(TextBlock text)
        {
            text.SetResourceReference(TextBlock.ForegroundProperty, AccentKey);
        }

        /// <summary>A result line under a form: module colour when it worked, red when it did not.</summary>
        internal static void SetStatus(TextBlock block, string text, bool error = false)
        {
            block.Text = text ?? string.Empty;
            if (error) block.Foreground = Palette.Danger;
            else UseAccent(block);
        }

        internal static TextBlock Glyph(string glyph, double size = 13)
        {
            return new TextBlock
            {
                Text = glyph,
                FontFamily = Icons,
                FontSize = size,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }

        internal static TextBlock Title(string text, bool done = false)
        {
            var block = new TextBlock
            {
                Text = text,
                FontSize = 13,
                Foreground = done ? Palette.TextMuted : Palette.Text,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            if (done) block.TextDecorations = TextDecorations.Strikethrough;
            return block;
        }

        internal static TextBlock Meta(string text, Brush brush = null)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11,
                Foreground = brush ?? Palette.TextMuted,
                Margin = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 0, 0, 1),
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
        }

        /// <summary>Small icon-only action; the tooltip and the accessible name say what it does.</summary>
        internal static Button IconButton(FrameworkElement host, string glyph, string tip, string name, Action onClick,
            bool active = false)
        {
            var button = new Button
            {
                Style = (Style)host.FindResource("MdIconButton"),
                Width = 28,
                Height = 28,
                Content = Glyph(glyph),
                ToolTip = tip,
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (active) button.SetResourceReference(Control.ForegroundProperty, AccentKey);
            AutomationProperties.SetName(button, name);
            button.Click += (_, __) => onClick?.Invoke();
            return button;
        }

        /// <summary>Tinted text action inside a card, such as Copy or Type.</summary>
        internal static Button SoftButton(FrameworkElement host, string text, string tip, string name, Action onClick)
        {
            var button = new Button
            {
                Style = (Style)host.FindResource("MdSoftButton"),
                Content = text,
                ToolTip = tip,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(button, name);
            button.Click += (_, __) => onClick?.Invoke();
            return button;
        }

        /// <summary>A list entry drawn as a card that opens something when clicked.</summary>
        internal static Button RowCard(FrameworkElement host, UIElement content, string name, Action onClick,
            bool selected = false)
        {
            var button = new Button
            {
                Style = (Style)host.FindResource("MdRowCard"),
                Content = content,
                Tag = selected ? "selected" : null,
            };
            AutomationProperties.SetName(button, name);

            // Clicks on buttons inside the card bubble up to it; those must not open it as well.
            button.Click += (_, e) =>
            {
                if (ReferenceEquals(e.OriginalSource, button)) onClick?.Invoke();
            };
            return button;
        }

        /// <summary>A list entry that carries its own buttons, so the card itself is not clickable.</summary>
        internal static Border Card(UIElement content, bool tinted = false)
        {
            var card = new Border
            {
                Background = Palette.Card,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 10, 10, 9),
                Margin = new Thickness(0, 0, 0, 6),
                Child = content,
            };
            if (tinted) card.SetResourceReference(Border.BackgroundProperty, AccentSoftKey);
            return card;
        }

        /// <summary>Delete in two steps: a bin icon first, then a red "Confirm delete".</summary>
        internal static Button DeleteButton(FrameworkElement host, bool armed, string subject, Action onClick)
        {
            if (!armed) return IconButton(host, GlyphDelete, "Delete", "Delete " + subject, onClick);

            var confirm = new Button
            {
                Style = (Style)host.FindResource("MdDangerButton"),
                Content = "Confirm delete",
                Margin = new Thickness(6, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(confirm, "Confirm delete of " + subject);
            confirm.Click += (_, __) => onClick?.Invoke();
            return confirm;
        }

        internal static TextBlock Empty(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 12,
                Foreground = Palette.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(1, 4, 0, 6),
            };
        }
    }
}
