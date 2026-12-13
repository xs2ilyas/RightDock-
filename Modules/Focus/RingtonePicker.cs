using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using RightDock.Services;

namespace RightDock.Modules.Focus
{
    /// <summary>
    /// Fills a ComboBox with every ringtone (silent, built-in tones, Windows sounds, the
    /// user's own file) under small group headers, plus a "Browse…" entry. Shared by the
    /// focus window and the Settings window so both offer exactly the same list.
    /// </summary>
    internal static class RingtonePicker
    {
        internal const string BrowseTag = "__browse__";

        internal static void Populate(ComboBox combo, string currentKey, int maxNameLength)
        {
            combo.Items.Clear();
            RingtoneGroup? lastGroup = null;

            foreach (RingtoneOption option in Ringtones.Options(currentKey))
            {
                if (option.Group != lastGroup && option.Group != RingtoneGroup.Silent)
                {
                    combo.Items.Add(CreateHeader(GroupTitle(option.Group)));
                }

                lastGroup = option.Group;
                combo.Items.Add(new ComboBoxItem
                {
                    Content = Shorten(option.Name, maxNameLength),
                    Tag = option.Key,
                    ToolTip = option.Name,
                });
            }

            combo.Items.Add(CreateHeader("CUSTOM"));
            combo.Items.Add(new ComboBoxItem
            {
                Content = "Browse…",
                Tag = BrowseTag,
                ToolTip = "Use your own sound file (WAV, MP3, WMA, M4A or AAC)",
            });

            Select(combo, currentKey);
        }

        /// <summary>Selects the entry for <paramref name="key"/>; returns false when it is not listed.</summary>
        internal static bool Select(ComboBox combo, string key)
        {
            foreach (object item in combo.Items)
            {
                if (item is ComboBoxItem entry && entry.Tag is string tag
                    && string.Equals(tag, key, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = entry;
                    return true;
                }
            }

            combo.SelectedItem = null;
            return false;
        }

        internal static string SelectedKey(ComboBox combo)
        {
            return combo.SelectedItem is ComboBoxItem item && item.Tag is string key ? key : null;
        }

        internal static bool IsBrowse(string key)
        {
            return key == BrowseTag;
        }

        /// <summary>Asks for a sound file; returns its ringtone key, or null when cancelled.</summary>
        internal static string Browse(Window owner, string currentKey)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Choose a ringtone",
                Filter = "Sound files (*.wav;*.mp3;*.wma;*.m4a;*.aac)|*.wav;*.mp3;*.wma;*.m4a;*.aac|All files (*.*)|*.*",
                CheckFileExists = true,
            };

            if (Ringtones.IsFile(currentKey))
            {
                string folder = Path.GetDirectoryName(Ringtones.FilePath(currentKey));
                if (Directory.Exists(folder)) dialog.InitialDirectory = folder;
            }

            try
            {
                bool picked = owner != null ? dialog.ShowDialog(owner) == true : dialog.ShowDialog() == true;
                if (picked && File.Exists(dialog.FileName)) return Ringtones.FileKey(dialog.FileName);
            }
            catch (Exception ex)
            {
                Log.Error("Could not open the ringtone picker.", ex);
            }

            return null;
        }

        private static string GroupTitle(RingtoneGroup group)
        {
            switch (group)
            {
                case RingtoneGroup.BuiltIn: return "RINGTONES";
                case RingtoneGroup.Windows: return "WINDOWS SOUNDS";
                case RingtoneGroup.Custom: return "YOUR SOUND";
                default: return string.Empty;
            }
        }

        private static ComboBoxItem CreateHeader(string text)
        {
            return new ComboBoxItem
            {
                Content = text,
                IsEnabled = false,
                Focusable = false,
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Palette.TextMuted,
                Padding = new Thickness(10, 9, 10, 3),
                Cursor = Cursors.Arrow,
            };
        }

        private static string Shorten(string text, int max)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= max) return text;
            return text.Substring(0, max - 1) + "…";
        }
    }
}
