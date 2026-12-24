using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace RightDock.Modules
{
    /// <summary>
    /// The colour a module is painted in. A panel puts these brushes over the shared accent keys
    /// (Rd.Accent and friends), so its header, buttons, checks and focus lines all take the
    /// module's colour without the views knowing about it.
    /// </summary>
    internal sealed class ModuleAccent
    {
        internal static readonly ModuleAccent Dashboard = new ModuleAccent("#8FA2FF");
        internal static readonly ModuleAccent Focus = new ModuleAccent(Palette.AccentHex);
        internal static readonly ModuleAccent Break = new ModuleAccent("#6CB2FF");
        internal static readonly ModuleAccent Tasks = new ModuleAccent("#4FB8FF");
        internal static readonly ModuleAccent Reminders = new ModuleAccent("#FFA14D");
        internal static readonly ModuleAccent Notes = new ModuleAccent("#FFD75E");
        internal static readonly ModuleAccent QuickTools = new ModuleAccent("#B4E45C");
        internal static readonly ModuleAccent Prompts = new ModuleAccent("#C39BFF");
        internal static readonly ModuleAccent Clipboard = new ModuleAccent("#FF94C6");

        private static readonly Dictionary<string, ModuleAccent> ByModule =
            new Dictionary<string, ModuleAccent>(StringComparer.OrdinalIgnoreCase)
            {
                ["dashboard"] = Dashboard,
                ["focus"] = Focus,
                ["tasks"] = Tasks,
                ["reminders"] = Reminders,
                ["notes"] = Notes,
                ["quicktools"] = QuickTools,
                ["prompts"] = Prompts,
                ["smart-clipboard"] = Clipboard,
            };

        private ModuleAccent(string hex)
        {
            Color color = (Color)ColorConverter.ConvertFromString(hex);
            Color = color;
            Brush = Frozen(color);
            Hover = Frozen(Mix(color, Colors.White, 0.22));
            Pressed = Frozen(Mix(color, Colors.Black, 0.16));
            Ink = Frozen(Mix(color, Color.FromRgb(0x06, 0x08, 0x10), 0.88));
            Soft = Frozen(Color.FromArgb(0x26, color.R, color.G, color.B));
            Line = Frozen(Color.FromArgb(0x70, color.R, color.G, color.B));
        }

        internal Color Color { get; }

        internal Brush Brush { get; }

        internal Brush Hover { get; }

        internal Brush Pressed { get; }

        /// <summary>Dark text and icons that sit on the module colour.</summary>
        internal Brush Ink { get; }

        internal Brush Soft { get; }

        internal Brush Line { get; }

        internal static ModuleAccent For(string moduleId)
        {
            return moduleId != null && ByModule.TryGetValue(moduleId, out ModuleAccent accent) ? accent : Focus;
        }

        internal void ApplyTo(ResourceDictionary resources)
        {
            resources["Rd.Accent"] = Brush;
            resources["Rd.AccentHover"] = Hover;
            resources["Rd.AccentPressed"] = Pressed;
            resources["Rd.OnAccent"] = Ink;
            resources["Rd.AccentSoft"] = Soft;
            resources["Rd.AccentLine"] = Line;
        }

        private static Color Mix(Color from, Color to, double amount)
        {
            return Color.FromRgb(
                (byte)Math.Round(from.R + (to.R - from.R) * amount),
                (byte)Math.Round(from.G + (to.G - from.G) * amount),
                (byte)Math.Round(from.B + (to.B - from.B) * amount));
        }

        private static Brush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
