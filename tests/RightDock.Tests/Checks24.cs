using System.Collections.Generic;
using System.Text.Json;
using System.Windows.Media;
using RightDock.Modules;

namespace RightDock.Tests
{
    internal static partial class Program
    {
        /// <summary>Checks for version 2.4: module colors.</summary>
        private static void RunVersion24()
        {
            Section("module colors");
            Color Hex(string value) => (Color)ColorConverter.ConvertFromString(value);
            var settings = new AppSettings();
            int changes = 0;
            void Count() => changes++;
            ModuleAccent.Changed += Count;

            ModuleAccent.Use(settings);
            Check("every module starts with its own color", ModuleAccent.Tasks.Color == Hex("#4FB8FF")
                && ModuleAccent.Notes.Color == Hex("#FFD75E") && ModuleAccent.Focus.Color == Hex("#1FD8A0"));

            settings.ModuleColors["tasks"] = "#FF8A80";
            ModuleAccent.Use(settings);
            Check("a chosen color paints that module only", ModuleAccent.For("tasks").Color == Hex("#FF8A80")
                && ModuleAccent.Notes.Color == Hex("#FFD75E"));
            Check("the brushes follow", ((SolidColorBrush)ModuleAccent.Tasks.Brush).Color == Hex("#FF8A80"));
            Check("open windows are told", changes == 2, changes.ToString());

            settings.ModulesOneColor = true;
            ModuleAccent.Use(settings);
            Check("one color starts as mint for all", ModuleAccent.Tasks.Color == Hex("#1FD8A0")
                && ModuleAccent.Clipboard.Color == Hex("#1FD8A0") && ModuleAccent.Dashboard.Color == Hex("#1FD8A0"));
            settings.ModulesColor = "#C39BFF";
            ModuleAccent.Use(settings);
            Check("another color paints them all", ModuleAccent.Reminders.Color == Hex("#C39BFF")
                && ModuleAccent.Focus.Color == Hex("#C39BFF"));
            Check("a break stays blue", ModuleAccent.Break.Color == Hex("#6CB2FF"));
            settings.ModulesColor = "#4FB8FF";
            ModuleAccent.Use(settings);
            Check("a break differs from a blue Focus", ModuleAccent.Break.Color == Hex("#1FD8A0"));

            settings.ModulesOneColor = false;
            ModuleAccent.Use(settings);
            Check("the separate colors come back", ModuleAccent.Tasks.Color == Hex("#FF8A80")
                && ModuleAccent.Notes.Color == Hex("#FFD75E"));

            foreach (string dark in new[] { "#000000", "#0F1C33", "#0000FF", "#2B1418", "#FF0000" })
            {
                Color used = ModuleAccent.Readable(Hex(dark));
                Check("text stays readable in " + dark, ModuleAccent.Contrast(used, Hex("#1B212C")) >= 4.5, used.ToString());
                settings.ModuleColors["tasks"] = dark;
                ModuleAccent.Use(settings);
                Check("and on its header", ModuleAccent.Contrast(((SolidColorBrush)ModuleAccent.Tasks.Ink).Color,
                    ModuleAccent.Tasks.Color) >= 4.5);
            }

            Check("a readable color is kept as it is", ModuleAccent.Readable(Hex("#FFA14D")) == Hex("#FFA14D"));

            AppSettings loaded = JsonSerializer.Deserialize<AppSettings>(
                "{\"ModulesColor\":\"red\",\"ModuleColors\":{\"tasks\":\"#FF8A80\",\"notes\":\"oops\",\"focus\":null}}");
            loaded.CleanModuleColors();
            Check("bad colors in the settings file are dropped", loaded.ModulesColor == "#1FD8A0"
                && loaded.ModuleColors.Count == 1 && loaded.ModuleColors["tasks"] == "#FF8A80");
            loaded.ModuleColors = null;
            loaded.CleanModuleColors();
            Check("a missing list is an empty one", loaded.ModuleColors.Count == 0);
            AppSettings copy = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings));
            Check("chosen colors are saved", copy.ModuleColors["tasks"] == settings.ModuleColors["tasks"]);

            ModuleAccent.Changed -= Count;
            ModuleAccent.Use(new AppSettings());
        }
    }
}
