using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using RightDock.Data;

namespace RightDock.Modules.Notes
{
    /// <summary>Sticky-note tiles and header text shared by the small and the full notes panel.</summary>
    internal static class NoteUi
    {
        /// <summary>A note as a sticky tile: pinned notes are solid, the others only tinted.</summary>
        internal static FrameworkElement Tile(FrameworkElement host, NoteItem note, bool selected,
            Action onOpen, Action onTogglePin)
        {
            string ink = note.IsPinned ? PanelUi.OnAccentKey : null;

            var title = new TextBlock
            {
                Text = note.DisplayTitle,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = Palette.Text,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 22, 0),
            };

            var body = new TextBlock
            {
                Text = Snippet(note),
                FontSize = 11.5,
                Foreground = Palette.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Height = 46,
                Margin = new Thickness(0, 4, 0, 0),
            };

            var foot = new TextBlock
            {
                Text = Meta(note),
                FontSize = 11,
                Foreground = Palette.TextSecondary,
                Opacity = 0.8,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 5, 0, 0),
                Padding = new Thickness(0, 0, 0, 1),
            };

            if (ink != null)
            {
                title.SetResourceReference(TextBlock.ForegroundProperty, ink);
                body.SetResourceReference(TextBlock.ForegroundProperty, ink);
                foot.SetResourceReference(TextBlock.ForegroundProperty, ink);
                foot.Opacity = 0.75;
            }

            var stack = new StackPanel();
            stack.Children.Add(title);
            stack.Children.Add(body);
            stack.Children.Add(foot);

            var content = new Grid();
            content.Children.Add(stack);

            if (onTogglePin != null)
            {
                Button pin = PanelUi.IconButton(host, note.IsPinned ? PanelUi.GlyphUnpin : PanelUi.GlyphPin,
                    note.IsPinned ? "Unpin this note" : "Pin this note", "Pin note " + note.DisplayTitle, onTogglePin);
                pin.Width = 24;
                pin.Height = 24;
                pin.HorizontalAlignment = HorizontalAlignment.Right;
                pin.VerticalAlignment = VerticalAlignment.Top;
                pin.Margin = new Thickness(0, -4, -6, 0);
                if (ink != null) pin.SetResourceReference(Control.ForegroundProperty, ink);
                content.Children.Add(pin);
            }

            var button = new Button
            {
                Style = (Style)host.FindResource("MdTileButton"),
                Content = content,
                Margin = new Thickness(4),
                Tag = selected ? "selected" : null,
            };
            button.SetResourceReference(Control.BackgroundProperty,
                note.IsPinned ? PanelUi.AccentKey : PanelUi.AccentSoftKey);
            AutomationProperties.SetName(button, "Edit note " + note.DisplayTitle);
            button.Click += (_, __) => onOpen();
            return button;
        }

        internal static string Count(int count)
        {
            return count == 0 ? "No notes yet" : count + (count == 1 ? " note" : " notes");
        }

        internal static string CountDetail(IReadOnlyCollection<NoteItem> notes)
        {
            if (notes.Count == 0) return "Write one below. It is saved on this computer only.";
            int pinned = notes.Count(note => note.IsPinned);
            return pinned == 0 ? "Pin a note to keep it first" : pinned + " pinned";
        }

        private static string Meta(NoteItem note)
        {
            var parts = new List<string> { ModuleUtil.FormatHistoryTime(note.UpdatedUtc) };
            if (!string.IsNullOrWhiteSpace(note.Category)) parts.Add(note.Category);
            if (note.IsArchived) parts.Add("Archived");
            return string.Join(", ", parts);
        }

        private static string Snippet(NoteItem note)
        {
            string text = (note.Body ?? string.Empty).Trim();

            // Without a title the first line is already shown as the title.
            if (string.IsNullOrWhiteSpace(note.Title))
            {
                int newline = text.IndexOf('\n');
                text = newline < 0 ? string.Empty : text.Substring(newline + 1).Trim();
            }

            return text.Length <= 180 ? text : text.Substring(0, 179) + "…";
        }
    }
}
