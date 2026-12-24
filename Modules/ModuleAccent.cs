using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace RightDock.Modules
{
    /// <summary>
    /// The colour a module is painted in: its own, one the person chose, or one colour for all.
    /// A panel puts these brushes over the shared accent keys (Rd.Accent and friends), so its
    /// header, buttons, checks and focus lines all take the colour without the views knowing.
    /// </summary>
    internal sealed class ModuleAccent
    {
        private const string BreakHex = "#6CB2FF";

        internal static readonly ModuleAccent Dashboard = new ModuleAccent("#8FA2FF");
        internal static readonly ModuleAccent Focus = new ModuleAccent(Palette.AccentHex);
        internal static readonly ModuleAccent Tasks = new ModuleAccent("#4FB8FF");
        internal static readonly ModuleAccent Reminders = new ModuleAccent("#FFA14D");
        internal static readonly ModuleAccent Notes = new ModuleAccent("#FFD75E");
        internal static readonly ModuleAccent QuickTools = new ModuleAccent("#B4E45C");
        internal static readonly ModuleAccent Prompts = new ModuleAccent("#C39BFF");
        internal static readonly ModuleAccent Clipboard = new ModuleAccent("#FF94C6");

        /// <summary>Says "this is a break", so it always differs from the colour of Focus.</summary>
        internal static readonly ModuleAccent Break = new ModuleAccent(BreakHex);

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
            Default = Parse(hex);
            Paint(Default);
        }

        /// <summary>Raised after the colours changed, so open windows can take the new ones.</summary>
        internal static event Action Changed;

        /// <summary>The colour the module comes with.</summary>
        internal Color Default { get; }

        internal Color Color { get; private set; }

        internal Brush Brush { get; private set; }

        internal Brush Hover { get; private set; }

        internal Brush Pressed { get; private set; }

        /// <summary>Dark text and icons that sit on the module colour.</summary>
        internal Brush Ink { get; private set; }

        internal Brush Soft { get; private set; }

        internal Brush Line { get; private set; }

        internal static ModuleAccent For(string moduleId)
        {
            return moduleId != null && ByModule.TryGetValue(moduleId, out ModuleAccent accent) ? accent : Focus;
        }

        /// <summary>Takes over the colours chosen in Settings.</summary>
        internal static void Use(AppSettings settings)
        {
            foreach (KeyValuePair<string, ModuleAccent> pair in ByModule)
            {
                string chosen = settings.ModulesOneColor ? settings.ModulesColor
                    : settings.ModuleColors != null && settings.ModuleColors.TryGetValue(pair.Key, out string own) ? own
                    : null;
                Color fallback = settings.ModulesOneColor ? Parse(AppSettings.DefaultModulesColor) : pair.Value.Default;
                pair.Value.Paint(AppSettings.IsHexColor(chosen) ? Readable(Parse(chosen)) : fallback);
            }

            Break.Paint(Parse(LooksLike(Focus.Color, Parse(BreakHex)) ? Palette.AccentHex : BreakHex));
            Changed?.Invoke();
        }

        /// <summary>
        /// The colour itself, or a lighter one when it is too dark. Headers carry dark text and
        /// panels are dark with text in this colour, so a dark colour would hide both.
        /// </summary>
        internal static Color Readable(Color color)
        {
            Color card = Parse("#1B212C");
            Color result = color;
            for (int step = 1; step <= 20 && Contrast(result, card) < 4.5; step++)
            {
                result = Mix(color, Colors.White, step * 0.05);
            }

            return result;
        }

        internal static double Contrast(Color a, Color b)
        {
            double first = Luminance(a) + 0.05;
            double second = Luminance(b) + 0.05;
            return first > second ? first / second : second / first;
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

        private void Paint(Color color)
        {
            Color = color;
            Brush = Frozen(color);
            Hover = Frozen(Mix(color, Colors.White, 0.22));
            Pressed = Frozen(Mix(color, Colors.Black, 0.16));
            Ink = Frozen(Mix(color, Color.FromRgb(0x06, 0x08, 0x10), 0.88));
            Soft = Frozen(Color.FromArgb(0x26, color.R, color.G, color.B));
            Line = Frozen(Color.FromArgb(0x70, color.R, color.G, color.B));
        }

        private static bool LooksLike(Color a, Color b)
        {
            int red = a.R - b.R, green = a.G - b.G, blue = a.B - b.B;
            return red * red + green * green + blue * blue < 80 * 80;
        }

        private static double Luminance(Color color)
        {
            double Part(byte value)
            {
                double part = value / 255.0;
                return part <= 0.03928 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Part(color.R) + 0.7152 * Part(color.G) + 0.0722 * Part(color.B);
        }

        private static Color Parse(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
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
