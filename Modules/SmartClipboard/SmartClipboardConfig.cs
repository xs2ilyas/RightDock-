using System;
using System.Collections.Generic;
using System.Linq;
using RightDock.Data;
using RightDock.Services;

namespace RightDock.Modules.SmartClipboard
{
    internal sealed class SmartClipboardConfig
    {
        public bool MonitoringEnabled { get; set; } = true;

        public int HistoryLimit { get; set; } = 100;

        public bool HotkeyEnabled { get; set; } = true;

        public string Hotkey { get; set; } = "Ctrl+Win";

        public List<string> ExcludedApps { get; set; } = new List<string>();

        public int StartDelaySeconds { get; set; } = 1;

        /// <summary>Average time per character; 200 ms is about 60 words per minute.</summary>
        public int IntervalMs { get; set; } = 200;

        public bool RandomVariation { get; set; } = true;

        public string VariationIntensity { get; set; } = "medium";

        public bool PunctuationPauses { get; set; } = true;

        public bool ParagraphPauses { get; set; } = true;

        public bool NaturalPauses { get; set; } = true;

        /// <summary>off, few, some or many; mistakes are always corrected.</summary>
        public string TypingMistakes { get; set; } = TypingTiming.MistakesFew;

        public bool ShowPreviews { get; set; } = true;

        public bool ShowTimestamps { get; set; } = true;

        internal TypingOptions TypingOptions()
        {
            return new TypingOptions
            {
                StartDelaySeconds = StartDelaySeconds,
                IntervalMs = IntervalMs,
                RandomVariation = RandomVariation,
                VariationIntensity = VariationIntensity,
                PunctuationPauses = PunctuationPauses,
                ParagraphPauses = ParagraphPauses,
                NaturalPauses = NaturalPauses,
                Mistakes = TypingMistakes,
            };
        }
    }

    internal sealed class HotkeyOption
    {
        internal HotkeyOption(string key, string label, params uint[] keys)
        {
            Key = key;
            Label = label;
            Keys = keys;
        }

        internal string Key { get; }

        internal string Label { get; }

        internal uint[] Keys { get; }

        public override string ToString() => Label ?? Key ?? string.Empty;
    }

    internal static class SmartClipboardDefaults
    {
        internal static readonly HotkeyOption[] Hotkeys =
        {
            new HotkeyOption("Ctrl+Win", "Ctrl + Win",
                (uint)NativeMethods.VK_CONTROL, (uint)NativeMethods.VK_LWIN),
            new HotkeyOption("Ctrl+Alt+V", "Ctrl + Alt + V",
                (uint)NativeMethods.VK_CONTROL, (uint)NativeMethods.VK_MENU, 0x56),
            new HotkeyOption("Ctrl+Shift+V", "Ctrl + Shift + V",
                (uint)NativeMethods.VK_CONTROL, (uint)NativeMethods.VK_SHIFT, 0x56),
            new HotkeyOption("Alt+Shift+V", "Alt + Shift + V",
                (uint)NativeMethods.VK_MENU, (uint)NativeMethods.VK_SHIFT, 0x56),
            new HotkeyOption("Ctrl+Alt+C", "Ctrl + Alt + C",
                (uint)NativeMethods.VK_CONTROL, (uint)NativeMethods.VK_MENU, 0x43),
        };

        internal static HotkeyOption FindHotkey(string key)
        {
            return Hotkeys.FirstOrDefault(option =>
                    string.Equals(option.Key, key, StringComparison.OrdinalIgnoreCase))
                ?? Hotkeys[0];
        }

        internal static SmartClipboardConfig Normalize(SmartClipboardConfig config)
        {
            SmartClipboardConfig result = config ?? new SmartClipboardConfig();

            result.HistoryLimit = Math.Max(ClipboardHistoryLimits.Min,
                Math.Min(ClipboardHistoryLimits.Max, result.HistoryLimit));
            result.StartDelaySeconds = Math.Max(1, Math.Min(5, result.StartDelaySeconds));
            result.IntervalMs = TypingTiming.ClampInterval(result.IntervalMs);

            string intensity = (result.VariationIntensity ?? string.Empty).Trim().ToLowerInvariant();
            result.VariationIntensity = intensity == "low" || intensity == "high" ? intensity : "medium";

            result.TypingMistakes = TypingTiming.NormalizeMistakes(result.TypingMistakes);
            result.Hotkey = FindHotkey(result.Hotkey).Key;

            result.ExcludedApps = (result.ExcludedApps ?? new List<string>())
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return result;
        }
    }

    internal static class ClipboardHistoryLimits
    {
        internal const int Min = ClipboardStore.MinHistoryLimit;

        internal const int Max = ClipboardStore.MaxHistoryLimit;
    }
}
