using System;
using System.Collections.Generic;
using System.IO;

namespace RightDock.Services
{
    internal enum RingtoneGroup
    {
        Silent,
        BuiltIn,
        Windows,
        Custom,
    }

    internal sealed class RingtoneOption
    {
        internal RingtoneOption(string key, string name, RingtoneGroup group)
        {
            Key = key;
            Name = name;
            Group = group;
        }

        internal string Key { get; }

        internal string Name { get; }

        internal RingtoneGroup Group { get; }
    }

    /// <summary>
    /// Every ringtone the focus timer can use: generated tones (no files needed), the alarm
    /// and ring sounds that ship with Windows, and any sound file the user picks.
    /// Keys: "none", a BellSynth key, "win:Alarm01", or "file:C:\path\to\sound.mp3".
    /// </summary>
    internal static class Ringtones
    {
        internal const string Silent = "none";
        internal const string WindowsPrefix = "win:";
        internal const string FilePrefix = "file:";
        internal const string DefaultFocus = "ascend";

        internal static readonly string[] CustomExtensions = { ".wav", ".mp3", ".wma", ".m4a", ".aac" };

        private static readonly string[] WindowsNames =
        {
            "Alarm01", "Alarm02", "Alarm03", "Alarm04", "Alarm05",
            "Alarm06", "Alarm07", "Alarm08", "Alarm09", "Alarm10",
            "Ring01", "Ring02", "Ring03", "Ring04", "Ring05",
            "Ring06", "Ring07", "Ring08", "Ring09", "Ring10",
        };

        private static List<RingtoneOption> _windows;

        internal static string WindowsMediaFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media");

        /// <summary>Options in display order. A custom file is listed when <paramref name="currentKey"/> is one.</summary>
        internal static List<RingtoneOption> Options(string currentKey)
        {
            var options = new List<RingtoneOption>
            {
                new RingtoneOption(Silent, "Silent", RingtoneGroup.Silent),
            };

            foreach (SoundOption tone in BellSynth.Catalog)
            {
                options.Add(new RingtoneOption(tone.Key, tone.Name, RingtoneGroup.BuiltIn));
            }

            options.AddRange(WindowsOptions());

            if (IsFile(currentKey) && File.Exists(FilePath(currentKey)))
            {
                options.Add(new RingtoneOption(currentKey, DisplayName(currentKey), RingtoneGroup.Custom));
            }

            return options;
        }

        internal static bool IsValid(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;
            if (key == Silent) return true;
            if (BellSynth.IsKnown(key)) return true;
            if (IsWindows(key)) return File.Exists(WindowsPath(key));
            if (IsFile(key)) return File.Exists(FilePath(key));
            return false;
        }

        internal static bool IsWindows(string key)
        {
            return key != null && key.StartsWith(WindowsPrefix, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsFile(string key)
        {
            return key != null && key.StartsWith(FilePrefix, StringComparison.OrdinalIgnoreCase);
        }

        internal static string WindowsPath(string key)
        {
            string name = key.Substring(WindowsPrefix.Length);
            return Path.Combine(WindowsMediaFolder, name + ".wav");
        }

        internal static string FilePath(string key)
        {
            return key.Substring(FilePrefix.Length);
        }

        internal static string FileKey(string path)
        {
            return FilePrefix + path;
        }

        internal static string DisplayName(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || key == Silent) return "Silent";

            foreach (SoundOption tone in BellSynth.Catalog)
            {
                if (string.Equals(tone.Key, key, StringComparison.OrdinalIgnoreCase)) return tone.Name;
            }

            if (IsWindows(key)) return WindowsDisplayName(key.Substring(WindowsPrefix.Length));
            if (IsFile(key)) return Path.GetFileNameWithoutExtension(FilePath(key));
            return key;
        }

        private static IEnumerable<RingtoneOption> WindowsOptions()
        {
            if (_windows != null) return _windows;

            var list = new List<RingtoneOption>();
            try
            {
                foreach (string name in WindowsNames)
                {
                    if (File.Exists(Path.Combine(WindowsMediaFolder, name + ".wav")))
                    {
                        list.Add(new RingtoneOption(WindowsPrefix + name, WindowsDisplayName(name), RingtoneGroup.Windows));
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not list the Windows alarm sounds.", ex);
            }

            _windows = list;
            return list;
        }

        private static string WindowsDisplayName(string name)
        {
            // "Alarm01" -> "Alarm 1", "Ring10" -> "Ring 10"
            int split = 0;
            while (split < name.Length && !char.IsDigit(name[split])) split++;
            string word = name.Substring(0, split);
            string digits = name.Substring(split).TrimStart('0');
            return string.IsNullOrEmpty(digits) ? word : word + " " + digits;
        }
    }
}
