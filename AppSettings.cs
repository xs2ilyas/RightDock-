using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

        // Dock width in pixels at 100% scaling: a few common sizes, or any custom one.
        public const int DefaultDockWidth = 50;
        public const int MinDockWidth = 28;
        public const int MaxDockWidth = 100;

        public static readonly int[] DockWidthOptions = { 30, 40, 50, 60 };

        // A custom icon size can be anything that still fits the 40 px button of the default dock.
        public const int MinCustomIconSize = 16;
        public const int MaxCustomIconSize = 40;

        public bool AutoHide { get; set; } = true;
        internal const string DefaultIconColor = "#C3CAD6";
        internal const string LegacyDefaultIconColor = "#A9A9A9";

        public string IconColor { get; set; } = DefaultIconColor;
        public int IconSize { get; set; } = DefaultIconSize;

        public int DockWidth { get; set; } = DefaultDockWidth;

        /// <summary>"right" or "left".</summary>
        public string DockSide { get; set; } = DockPlace.Right;

        /// <summary>The monitor the dock is on, by its Windows device name; empty means the main one.</summary>
        public string DockMonitor { get; set; }

        /// <summary>Dock background "#RRGGBB"; empty means the built-in navy gradient.</summary>
        public string DockColor { get; set; }

        // Module colours: every module its own (changed ones are listed by module id), or one for all.
        internal const string DefaultModulesColor = Modules.Palette.AccentHex;

        public bool ModulesOneColor { get; set; }
        public string ModulesColor { get; set; } = DefaultModulesColor;
        public Dictionary<string, string> ModuleColors { get; set; } = new Dictionary<string, string>();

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

        /// <summary>
        /// When time is up, a message stays on screen and the next session waits for its button.
        /// Off: a toast only, and the two auto-start settings decide.
        /// </summary>
        public bool FocusAskNext { get; set; } = true;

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

        /// <summary>Small pill at the bottom of the screen with the last copied text.</summary>
        public bool ClipboardPillEnabled { get; set; }

        /// <summary>One backup a day, newest seven kept. An empty folder means RightDock's own.</summary>
        public bool AutoBackupEnabled { get; set; } = true;
        public string AutoBackupFolder { get; set; }

        /// <summary>Shortcuts that work in every app; "off" turns one off (see ShortcutService).</summary>
        public string QuickAddShortcut { get; set; } = "Ctrl+Alt+A";
        public string ScreenTextShortcut { get; set; } = "Ctrl+Alt+T";

        internal static bool IsHexColor(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length != 7 || value[0] != '#') return false;
            for (int i = 1; i < value.Length; i++)
            {
                if (!Uri.IsHexDigit(value[i])) return false;
            }

            return true;
        }

        /// <summary>Drops anything in the module colours that is not a colour.</summary>
        internal void CleanModuleColors()
        {
            if (!IsHexColor(ModulesColor)) ModulesColor = DefaultModulesColor;
            ModuleColors = (ModuleColors ?? new Dictionary<string, string>())
                .Where(pair => IsHexColor(pair.Value))
                .ToDictionary(pair => pair.Key, pair => pair.Value);
        }

        public static int NormalizeIconSize(int size)
        {
            if (size <= 0) return DefaultIconSize;
            return Math.Max(MinCustomIconSize, Math.Min(MaxCustomIconSize, size));
        }

        public static int NormalizeDockWidth(int width)
        {
            if (width <= 0) return DefaultDockWidth;
            return Math.Max(MinDockWidth, Math.Min(MaxDockWidth, width));
        }

        /// <summary>Size of the square dock buttons that suits a dock width (40 at the default 50).</summary>
        internal static int DockButtonSize(int dockWidth)
        {
            int width = NormalizeDockWidth(dockWidth);
            return width < DefaultDockWidth ? width - 6 : Math.Min(60, width - 10);
        }

        /// <summary>The chosen icon size, made smaller when the dock is too narrow for it.</summary>
        internal static int FitIconSize(int iconSize, int dockWidth)
        {
            int button = DockButtonSize(dockWidth);
            return Math.Min(NormalizeIconSize(iconSize), button < 40 ? button - 4 : button);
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
                settings.DockWidth = AppSettings.NormalizeDockWidth(settings.DockWidth);
                if (settings.DockSide != DockPlace.Left) settings.DockSide = DockPlace.Right;
                if (string.IsNullOrWhiteSpace(settings.DockMonitor)) settings.DockMonitor = null;
                if (!AppSettings.IsHexColor(settings.DockColor)) settings.DockColor = null;
                settings.CleanModuleColors();
                if (!Ringtones.IsValid(settings.FocusSound)) settings.FocusSound = Ringtones.DefaultFocus;
                if (Array.IndexOf(AppSettings.FocusMinuteOptions, settings.FocusMinutes) < 0) settings.FocusMinutes = 25;
                if (Array.IndexOf(AppSettings.BreakMinuteOptions, settings.BreakMinutes) < 0) settings.BreakMinutes = 5;
                if (!BellSynth.IsKnown(settings.ReminderSound)) settings.ReminderSound = BellSynth.DefaultReminder;
                if (settings.FocusClockFont != AppSettings.ClockFontDigital) settings.FocusClockFont = AppSettings.ClockFontModern;
                if (!AppSettings.IsHexColor(settings.FocusClockColor)) settings.FocusClockColor = AppSettings.DefaultClockColor;
                settings.QuickAddShortcut = ShortcutService.Find(ShortcutService.QuickAddOptions, settings.QuickAddShortcut).Key;
                settings.ScreenTextShortcut = ShortcutService.Find(ShortcutService.ScreenTextOptions, settings.ScreenTextShortcut).Key;
                if (string.IsNullOrWhiteSpace(settings.AutoBackupFolder)
                    || !Path.IsPathFullyQualified(settings.AutoBackupFolder)) settings.AutoBackupFolder = null;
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
