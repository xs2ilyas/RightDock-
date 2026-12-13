using System;
using System.IO;
using System.Text.Json;
using RightDock.Services;

namespace RightDock
{
    public sealed class AppSettings
    {
        public const int DefaultIconSize = 26;
        public const int MinIconSize = 20;
        public const int MaxIconSize = 34;

        public static readonly int[] IconSizeOptions = { 20, 26, 30, 34 };

        // A custom icon size can be anything that still fits the 40 px dock button.
        public const int MinCustomIconSize = 16;
        public const int MaxCustomIconSize = 40;

        public bool AutoHide { get; set; } = true;
        internal const string DefaultIconColor = "#C3CAD6";
        internal const string LegacyDefaultIconColor = "#A9A9A9";

        public string IconColor { get; set; } = DefaultIconColor;
        public int IconSize { get; set; } = DefaultIconSize;

        /// <summary>Dock background "#RRGGBB"; empty means the built-in navy gradient.</summary>
        public string DockColor { get; set; }
        public bool NotificationsEnabled { get; set; } = true;
        public string FocusSound { get; set; } = Ringtones.DefaultFocus;
        public string ReminderSound { get; set; } = BellSynth.DefaultReminder;

        // Focus timer
        public static readonly int[] FocusMinuteOptions = { 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60, 75, 90, 120 };
        public static readonly int[] BreakMinuteOptions = { 1, 2, 3, 5, 10, 15, 20, 25, 30 };

        public int FocusMinutes { get; set; } = 25;
        public int BreakMinutes { get; set; } = 5;
        public bool AutoStartBreak { get; set; } = true;
        public bool AutoStartFocus { get; set; }

        // Focus window: pinned keeps it above other windows; the anchor is its top-right corner,
        // shared by the full panel and the compact bar so they open in the same place.
        public bool MiniTimerPinned { get; set; } = true;
        public double? FocusWindowRight { get; set; }
        public double? FocusWindowTop { get; set; }

        // Focus clock look: "modern" (Segoe UI) or "digital" (seven-segment watch digits),
        // and the colour of the time ("#RRGGBB"; empty means the default text colour).
        internal const string ClockFontModern = "modern";
        internal const string ClockFontDigital = "digital";
        internal const string DefaultClockColor = "#EEF1F6";

        public string FocusClockFont { get; set; } = ClockFontModern;
        public string FocusClockColor { get; set; } = DefaultClockColor;

        /// <summary>Compact focus bar stands upright on the screen edge instead of lying flat.</summary>
        public bool FocusCompactVertical { get; set; }

        internal static bool IsHexColor(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length != 7 || value[0] != '#') return false;
            for (int i = 1; i < value.Length; i++)
            {
                if (!Uri.IsHexDigit(value[i])) return false;
            }

            return true;
        }

        public static int NormalizeIconSize(int size)
        {
            if (size <= 0) return DefaultIconSize;
            return Math.Max(MinCustomIconSize, Math.Min(MaxCustomIconSize, size));
        }
    }

    internal static class SettingsStore
    {
        internal static readonly string SettingsPath = Path.Combine(PinStore.DataFolder, "settings.json");

        internal static AppSettings Load()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return new AppSettings();

                AppSettings settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath));
                if (settings == null) return new AppSettings();

                if (string.IsNullOrWhiteSpace(settings.IconColor)
                    || string.Equals(settings.IconColor, AppSettings.LegacyDefaultIconColor, StringComparison.OrdinalIgnoreCase))
                {
                    settings.IconColor = AppSettings.DefaultIconColor;
                }
                settings.IconSize = AppSettings.NormalizeIconSize(settings.IconSize);
                if (!AppSettings.IsHexColor(settings.DockColor)) settings.DockColor = null;
                if (!Ringtones.IsValid(settings.FocusSound)) settings.FocusSound = Ringtones.DefaultFocus;
                if (Array.IndexOf(AppSettings.FocusMinuteOptions, settings.FocusMinutes) < 0) settings.FocusMinutes = 25;
                if (Array.IndexOf(AppSettings.BreakMinuteOptions, settings.BreakMinutes) < 0) settings.BreakMinutes = 5;
                if (!BellSynth.IsKnown(settings.ReminderSound)) settings.ReminderSound = BellSynth.DefaultReminder;
                if (settings.FocusClockFont != AppSettings.ClockFontDigital) settings.FocusClockFont = AppSettings.ClockFontModern;
                if (!AppSettings.IsHexColor(settings.FocusClockColor)) settings.FocusClockColor = AppSettings.DefaultClockColor;
                return settings;
            }
            catch
            {
                return new AppSettings();
            }
        }

        internal static void Save(AppSettings settings)
        {
            try
            {
                Directory.CreateDirectory(PinStore.DataFolder);
                File.WriteAllText(SettingsPath,
                    JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            {
                // Losing a preference write should not interrupt the dock.
            }
        }
    }
}
