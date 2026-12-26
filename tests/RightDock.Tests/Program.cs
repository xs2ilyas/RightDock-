using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using RightDock.Data;
using RightDock.Modules.SmartClipboard;
using RightDock.Services;

namespace RightDock.Tests
{
    internal static partial class Program
    {
        private static int _passed;
        private static readonly List<string> Failures = new List<string>();

        private static void Check(string name, bool condition, string detail = null)
        {
            if (condition)
            {
                _passed++;
                return;
            }

            Failures.Add(name + (string.IsNullOrEmpty(detail) ? string.Empty : " (" + detail + ")"));
        }

        private static void Section(string title)
        {
            Console.WriteLine("== " + title + " ==");
        }

        private static int Main()
        {
            string root = Path.Combine(Path.GetTempPath(), "rightdock-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                using (var database = new Database(Path.Combine(root, "test.db")))
                {
                    database.Initialize();
                    RunSchema(database);
                    RunClipboardRetention(database);
                    RunSnippets(database);
                    RunModuleState(database);
                }

                RunConfig();
                RunTiming();
                RunHumanTyping();
                RunDockWidth();
                RunScreenFit();
                RunPreview();
                RunRingtones(root);
                RunVersion23(root);
                RunVersion24();
                RunVersion25(root);
                RunVersion26();
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }

            Console.WriteLine();
            Console.WriteLine(_passed + " checks passed, " + Failures.Count + " failed.");
            foreach (string failure in Failures)
            {
                Console.WriteLine("FAIL: " + failure);
            }

            return Failures.Count == 0 ? 0 : 1;
        }

        private static void RunSchema(Database database)
        {
            Section("schema");
            Check("database is available", database.IsAvailable, database.LastError);
            Check("schema version is current", database.SchemaVersion == Database.CurrentSchemaVersion,
                "actual " + database.SchemaVersion);
            Check("clipboard table starts empty", database.CountRows("ClipboardHistory") == 0);
            Check("snippets table starts empty", database.CountRows("Snippets") == 0);
        }

        private static void RunClipboardRetention(Database database)
        {
            Section("clipboard retention and pins");
            var store = new ClipboardStore(database);

            for (int i = 1; i <= 7; i++)
            {
                store.Add("entry " + i, 5);
                Thread.Sleep(3);
            }

            Check("limit keeps only 5 unpinned", store.Count() == 5, "count " + store.Count());

            List<string> kept = store.Query(string.Empty, 50).Select(e => e.Content).ToList();
            Check("newest five kept", string.Join("|", kept) == "entry 7|entry 6|entry 5|entry 4|entry 3",
                string.Join("|", kept));
            Check("latest is newest", store.Latest()?.Content == "entry 7", store.Latest()?.Content);

            store.DeleteAll();
            ClipboardEntry pinned = store.Add("pinned one", 10);
            Thread.Sleep(3);
            Check("pin applied", store.SetPinned(pinned.Id, true));
            Thread.Sleep(3);

            for (int i = 1; i <= 8; i++)
            {
                store.Add("extra " + i, 5);
                Thread.Sleep(3);
            }

            List<ClipboardEntry> all = store.Query(string.Empty, 50);
            Check("pinned entry survives the limit", all.Any(e => e.Content == "pinned one"));
            Check("pinned plus limit equals 6", store.Count() == 6, "count " + store.Count());
            Check("pinned entry sorts first", all.First().Content == "pinned one", all.First().Content);
            Check("oldest extras trimmed",
                !all.Any(e => e.Content == "extra 1" || e.Content == "extra 2"));

            store.Add("100% done", 50);
            store.Add("100X done", 50);
            Check("search escapes percent wildcard",
                store.Query("100%", 50).Count == 1, "count " + store.Query("100%", 50).Count);

            store.DeleteAll();
            Check("clear history removes pinned entries too", store.Count() == 0, "count " + store.Count());
        }

        private static void RunSnippets(Database database)
        {
            Section("snippet store");
            var store = new SnippetStore(database);
            store.EnsureSeeded();

            List<SnippetCategory> categories = store.Categories();
            Check("six default categories seeded", categories.Count == 6, "count " + categories.Count);
            Check("General category exists", categories.Any(c => c.Name == "General"));

            string generalId = categories.First(c => c.Name == "General").Id;

            string id = store.Save(new SnippetItem
            {
                Content = "Hi {name}, thanks!",
                CategoryId = generalId,
                Tags = new List<string> { "Email", "email", "Follow Up" },
            });
            Check("save returns an id", id != null);

            SnippetItem item = store.Get(id);
            Check("title derived from content", item?.Title == "Hi {name}, thanks!", item?.Title);
            Check("category name resolved", item?.CategoryName == "General", item?.CategoryName);
            Check("duplicate tags collapse ignoring case", item?.Tags.Count == 2, string.Join(",", item.Tags));

            Check("search matches content", store.Query("name", null, null).Count == 1);
            Check("search skips unrelated text", store.Query("zzz", null, null).Count == 0);
            Check("category filter works", store.Query(string.Empty, generalId, null).Count == 1);

            SnippetTag emailTag = store.Tags().First(t => t.Name == "Email");
            Check("tag usage counted", emailTag.Usage == 1, "usage " + emailTag.Usage);
            Check("tag filter works", store.Query(string.Empty, null, emailTag.Id).Count == 1);

            string otherTagId = store.FindOrCreateTag("Other");
            Check("unrelated tag filter is empty", store.Query(string.Empty, null, otherTagId).Count == 0);

            bool updated = store.Save(new SnippetItem
            {
                Id = id,
                Title = "  Updated title  ",
                Content = "Hi {name}, thanks!",
                CategoryId = null,
                IsPinned = true,
                Tags = new List<string> { "Email" },
            }) == id;
            Check("update saves", updated);

            SnippetItem afterUpdate = store.Get(id);
            Check("update trims title", afterUpdate?.Title == "Updated title", afterUpdate?.Title);
            Check("update clears category", afterUpdate?.CategoryId == null);
            Check("update pins", afterUpdate?.IsPinned == true);
            Check("update replaces tags", afterUpdate?.Tags.Count == 1);
            Check("removed tag assignment cleared",
                store.Tags().First(t => t.Name == "Follow Up").Usage == 0);

            string copyId = store.Duplicate(id);
            SnippetItem copy = store.Get(copyId);
            Check("duplicate copies content", copy?.Content == afterUpdate.Content);
            Check("duplicate is unpinned", copy != null && !copy.IsPinned);
            Check("duplicate title suffix", copy?.Title == "Updated title copy", copy?.Title);

            string categoryId = store.AddCategory("Unit Test Cat");
            Check("category added", categoryId != null);
            Check("duplicate category name rejected", store.AddCategory("unit test cat") == null);
            Check("category renamed", store.RenameCategory(categoryId, "Unit Test Renamed"));
            Check("rename is visible",
                store.Categories().Any(c => c.Id == categoryId && c.Name == "Unit Test Renamed"));

            string orphanId = store.Save(new SnippetItem
            {
                Content = "orphan snippet",
                CategoryId = categoryId,
            });
            Check("snippet filed under new category", store.Get(orphanId)?.CategoryId == categoryId);
            Check("category deleted", store.DeleteCategory(categoryId));
            Check("orphaned snippet keeps content", store.Get(orphanId)?.Content == "orphan snippet");
            Check("orphaned snippet is uncategorised", store.Get(orphanId)?.CategoryId == null);

            Check("snippet deleted", store.Delete(copyId));
            Check("deleted snippet is gone", store.Get(copyId) == null);
            Check("delete removes tag assignments",
                store.Tags().First(t => t.Name == "Email").Usage == 1,
                "usage " + store.Tags().First(t => t.Name == "Email").Usage);

            Check("blank content rejected", store.Save(new SnippetItem { Content = "   " }) == null);

            SnippetItem derived = store.Get(store.Save(new SnippetItem { Content = "Line one\nLine two" }));
            Check("derived title uses first line", derived?.Title == "Line one", derived?.Title);

            var longFirst = new string('x', 80);
            SnippetItem longTitle = store.Get(store.Save(new SnippetItem { Content = longFirst + "\nsecond" }));
            Check("derived long title truncated", longTitle?.Title.Length == 58 && longTitle.Title.EndsWith("…"),
                longTitle?.Title);
        }

        private static void RunModuleState(Database database)
        {
            Section("module configuration store");
            var store = new ModuleStateStore(database);

            store.Save(new ModuleState
            {
                ModuleId = "unit-module",
                ConfigJson = "{\"value\":42}",
                IconSize = 30,
            });

            Dictionary<string, ModuleState> loaded = store.LoadAll();
            Check("config row persisted", loaded.ContainsKey("unit-module")
                && loaded["unit-module"].ConfigJson == "{\"value\":42}");

            store.Save(new ModuleState
            {
                ModuleId = "unit-module",
                ConfigJson = "{\"value\":43}",
                IconSize = 34,
            });

            loaded = store.LoadAll();
            Check("config row updated", loaded["unit-module"].ConfigJson == "{\"value\":43}"
                && loaded["unit-module"].IconSize == 34);
        }

        private static void RunConfig()
        {
            Section("configuration normalization");

            var defaults = new SmartClipboardConfig();
            Check("defaults monitoring on", defaults.MonitoringEnabled);
            Check("default history limit", defaults.HistoryLimit == 100);
            Check("default hotkey", defaults.Hotkey == "Ctrl+Win");
            Check("default start delay", defaults.StartDelaySeconds == 1);
            Check("default speed is 60 words a minute", defaults.IntervalMs == TypingTiming.IntervalForSpeed(60));
            Check("default mistakes", defaults.TypingMistakes == TypingTiming.MistakesFew);
            Check("default natural pauses", defaults.NaturalPauses);
            Check("unknown mistake level turns off", SmartClipboardDefaults.Normalize(
                new SmartClipboardConfig { TypingMistakes = "lots" }).TypingMistakes == TypingTiming.MistakesOff);

            SmartClipboardConfig low = SmartClipboardDefaults.Normalize(new SmartClipboardConfig
            {
                HistoryLimit = 1,
                StartDelaySeconds = 0,
                IntervalMs = 5,
                VariationIntensity = "bogus",
                Hotkey = "bogus",
                ExcludedApps = new List<string> { " chrome.exe ", "Chrome.exe", "   ", "" },
            });

            Check("history limit clamps to minimum", low.HistoryLimit == ClipboardHistoryLimits.Min,
                "limit " + low.HistoryLimit);
            Check("start delay clamps to one", low.StartDelaySeconds == 1, "delay " + low.StartDelaySeconds);
            Check("interval clamps to minimum", low.IntervalMs == TypingTiming.MinIntervalMs);
            Check("unknown intensity becomes medium", low.VariationIntensity == "medium");
            Check("unknown hotkey falls back to Ctrl+Win", low.Hotkey == "Ctrl+Win");
            Check("exclusions trimmed and deduplicated", low.ExcludedApps.Count == 1
                && low.ExcludedApps[0] == "chrome.exe", string.Join("|", low.ExcludedApps));

            SmartClipboardConfig high = SmartClipboardDefaults.Normalize(new SmartClipboardConfig
            {
                HistoryLimit = 9999,
                StartDelaySeconds = 42,
                IntervalMs = 9999,
                VariationIntensity = "HIGH",
                Hotkey = "ctrl+alt+v",
            });

            Check("history limit clamps to maximum", high.HistoryLimit == ClipboardHistoryLimits.Max);
            Check("start delay clamps to five", high.StartDelaySeconds == 5);
            Check("interval clamps to maximum", high.IntervalMs == TypingTiming.MaxIntervalMs);
            Check("intensity normalized to lower case", high.VariationIntensity == "high");
            Check("hotkey resolved case-insensitively", high.Hotkey == "Ctrl+Alt+V", high.Hotkey);
        }

        private static void RunTiming()
        {
            Section("typing timing");

            Check("interval clamps low", TypingTiming.ClampInterval(5) == 10);
            Check("interval clamps high", TypingTiming.ClampInterval(9999) == 500);
            Check("delay clamps low", TypingTiming.ClampDelaySeconds(-3) == 0);
            Check("delay clamps high", TypingTiming.ClampDelaySeconds(11) == 10);
            Check("fixed interval without variation",
                TypingTiming.NextDelay(50, false, "medium", new Random(1)) == 50);

            var rng = new Random(42);
            int min = int.MaxValue;
            int max = 0;
            for (int i = 0; i < 500; i++)
            {
                int delay = TypingTiming.NextDelay(100, true, "high", rng);
                min = Math.Min(min, delay);
                max = Math.Max(max, delay);
            }

            Check("random variation stays within intensity bounds", min >= 20 && max <= 180,
                "min " + min + " max " + max);

            Check("sentence pause", TypingTiming.PunctuationPause('.', 50, true, true) == 100);
            Check("comma pause", TypingTiming.PunctuationPause(',', 50, true, true) == 50);
            Check("paragraph pause", TypingTiming.PunctuationPause('\n', 50, true, true) == 150);
            Check("paragraph pauses disabled", TypingTiming.PunctuationPause('\n', 50, true, false) == 0);
            Check("punctuation pauses disabled", TypingTiming.PunctuationPause('.', 50, false, true) == 0);
            Check("word pause", TypingTiming.WordPause(50, true) == 25);
            Check("word pause disabled", TypingTiming.WordPause(50, false) == 0);
        }

        /// <summary>Presses the planned keys into a text box that only knows characters and Backspace.</summary>
        private static string Replay(IEnumerable<Keystroke> plan)
        {
            var typed = new System.Text.StringBuilder();
            foreach (Keystroke stroke in plan)
            {
                if (stroke.Action == KeyAction.Character) typed.Append(stroke.Character);
                else if (stroke.Action == KeyAction.Enter) typed.Append('\n');
                else if (stroke.Action == KeyAction.Tab) typed.Append('\t');
                else if (stroke.Action == KeyAction.Backspace) typed.Length--;
            }

            return typed.ToString();
        }

        private static void RunHumanTyping()
        {
            Section("Human typing");

            string[] texts =
            {
                "Thanks for the quick reply. I will send the updated file before 5 pm today, and the invoice after that!",
                "First line\r\nSecond line\n\tIndented third line",
                "https://example.com/path?x=1&y=2 costs $45.90 (about 30%)",
                "\u06CC\u06C1 \u0627\u0631\u062F\u0648 \u0645\u062A\u0646 \u06C1\u06D2 \uD83D\uDE80 done",
                "Zebra jazz quiz XYLOPHONE kayak bookkeeper aaaa",
                "a", " ", "",
            };

            foreach (string level in new[] { "off", "few", "some", "many" })
            {
                int wrong = 0;
                int badProgress = 0;
                int badDelay = 0;
                int backspaces = 0;
                for (int seed = 0; seed < 120; seed++)
                {
                    foreach (string text in texts)
                    {
                        var options = new TypingOptions { IntervalMs = 100, NaturalPauses = seed % 2 == 0, Mistakes = level };
                        List<Keystroke> plan = HumanTyping.Plan(text, options, new Random(seed));
                        if (Replay(plan) != text.Replace("\r\n", "\n")) wrong++;

                        int done = 0;
                        foreach (Keystroke stroke in plan)
                        {
                            if (stroke.Done < done || stroke.Done > text.Length) badProgress++;
                            done = stroke.Done;
                            if (stroke.DelayMs < 0 || stroke.DelayMs > 6000) badDelay++;
                            if (stroke.Action == KeyAction.Backspace) backspaces++;
                        }
                        if (done != text.Length) badProgress++;
                    }
                }

                Check("mistakes " + level + ": the text always comes out right", wrong == 0, wrong + " wrong");
                Check("mistakes " + level + ": progress only moves forward", badProgress == 0);
                Check("mistakes " + level + ": pauses stay sensible", badDelay == 0);
                Check("mistakes " + level + ": backspace use", level == "off" ? backspaces == 0 : backspaces > 0);
            }

            string prose = string.Concat(Enumerable.Repeat(texts[0] + " ", 20));
            int Mistakes(string level) => HumanTyping.Plan(prose,
                new TypingOptions { Mistakes = level }, new Random(7)).Count(stroke => stroke.Action == KeyAction.Backspace);
            Check("more mistakes at higher levels", Mistakes("few") < Mistakes("some") && Mistakes("some") < Mistakes("many"));

            foreach (int speed in new[] { 30, 60, 100, 240 })
            {
                var options = new TypingOptions
                {
                    IntervalMs = TypingTiming.IntervalForSpeed(speed),
                    NaturalPauses = true,
                    Mistakes = "few",
                };
                double minutes = HumanTyping.TotalMs(HumanTyping.Plan(prose, options, new Random(3))) / 60000.0;
                double measured = prose.Length / 5.0 / minutes;
                Check("speed " + speed + " is close to the chosen one", Math.Abs(measured - speed) <= speed * 0.15,
                    Math.Round(measured) + " words a minute");
            }

            Check("speed to interval", TypingTiming.IntervalForSpeed(60) == 200 && TypingTiming.IntervalForSpeed(240) == 50);
            Check("interval to speed", TypingTiming.SpeedForInterval(200) == 60);
            Check("speed clamps", TypingTiming.IntervalForSpeed(1) == 500 && TypingTiming.IntervalForSpeed(99999) == 10);

            List<Keystroke> emoji = HumanTyping.Plan("\uD83D\uDE80", new TypingOptions(), new Random(1));
            Check("emoji halves go out together", emoji.Count == 2 && emoji[0].DelayMs == 0);
        }

        private static void RunDockWidth()
        {
            Section("Dock width");
            Check("default width", new AppSettings().DockWidth == 50);
            Check("missing width falls back", AppSettings.NormalizeDockWidth(0) == 50);
            Check("width clamps", AppSettings.NormalizeDockWidth(5) == 28 && AppSettings.NormalizeDockWidth(900) == 100);
            Check("default button stays 40 px", AppSettings.DockButtonSize(50) == 40);

            bool fits = true;
            for (int width = AppSettings.MinDockWidth; width <= AppSettings.MaxDockWidth; width++)
            {
                int button = AppSettings.DockButtonSize(width);
                if (button > width - 4 || button < 20) fits = false;
                for (int icon = 16; icon <= 40; icon++)
                {
                    if (AppSettings.FitIconSize(icon, width) > button) fits = false;
                }
            }
            Check("buttons and icons fit every width", fits);
            Check("icons keep their size on the default dock", AppSettings.FitIconSize(26, 50) == 26);
            Check("icons shrink on a narrow dock", AppSettings.FitIconSize(34, 30) == 20);
        }

        private static void RunScreenFit()
        {
            Section("Screen fit");
            bool inside = true;
            foreach ((double width, double height) in new[]
                { (800.0, 460.0), (1024.0, 728.0), (1280.0, 680.0), (1366.0, 728.0), (1536.0, 824.0), (1920.0, 1040.0),
                  (2560.0, 1400.0), (3440.0, 1400.0), (3840.0, 2120.0), (1080.0, 1880.0) })
            {
                System.Windows.Size size = ScreenFit.FullPanelSize(width, height);
                if (size.Width > width || size.Height > height || size.Width < 320 || size.Height < 300) inside = false;
            }
            Check("full panels stay on every screen", inside);
            Check("no shrinking when there is room", ScreenFit.ShrinkToFit(900, 520, 1200, 800) == 1);
            Check("shrinks to the tighter side", Math.Abs(ScreenFit.ShrinkToFit(1000, 500, 900, 400) - 0.8) < 0.001);
            Check("never shrinks below 60 percent", ScreenFit.ShrinkToFit(1000, 1000, 100, 100) == 0.6);
        }

        private static void RunPreview()
        {
            Section("preview formatting");

            Check("preview flattens whitespace",
                SmartClipboardModule.Preview("a\r\nb\tc", 100) == "a b c",
                SmartClipboardModule.Preview("a\r\nb\tc", 100));
            Check("preview trims edges", SmartClipboardModule.Preview("  hello  ", 100) == "hello");
            Check("preview of whitespace is empty", SmartClipboardModule.Preview(" \r\n\t ", 100) == "");
            Check("short preview unchanged", SmartClipboardModule.Preview("abc", 50) == "abc");

            string truncated = SmartClipboardModule.Preview(new string('x', 80), 50);
            Check("long preview truncated with ellipsis",
                truncated.Length == 50 && truncated.EndsWith("…"), "length " + truncated.Length);
        }

        private static void RunRingtones(string root)
        {
            Section("ringtones");

            Check("silent is valid", Ringtones.IsValid(Ringtones.Silent));
            Check("default focus tone is built in", BellSynth.IsKnown(Ringtones.DefaultFocus));
            Check("unknown key is invalid", !Ringtones.IsValid("no-such-tone"));
            Check("empty key is invalid", !Ringtones.IsValid(" "));

            foreach (SoundOption tone in BellSynth.Catalog)
            {
                byte[] wav = BellSynth.CreateWav(tone.Key);
                Check("tone renders: " + tone.Key, wav != null && wav.Length > 44);
                Check("tone length sane: " + tone.Key,
                    BellSynth.DurationOf(tone.Key) > 0.2 && BellSynth.DurationOf(tone.Key) < 10,
                    BellSynth.DurationOf(tone.Key).ToString("0.00"));
            }

            List<RingtoneOption> options = Ringtones.Options(null);
            Check("options start with silent", options.Count > 0 && options[0].Key == Ringtones.Silent);
            Check("options list every built-in tone",
                BellSynth.Catalog.All(tone => options.Any(option => option.Key == tone.Key)));
            Check("options have unique keys",
                options.Select(option => option.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() == options.Count);

            foreach (RingtoneOption windows in options.Where(option => option.Group == RingtoneGroup.Windows))
            {
                Check("windows sound exists: " + windows.Key, File.Exists(Ringtones.WindowsPath(windows.Key)));
            }

            Check("windows display name", Ringtones.DisplayName("win:Alarm01") == "Alarm 1",
                Ringtones.DisplayName("win:Alarm01"));

            string custom = Path.Combine(root, "My Bell.wav");
            File.WriteAllBytes(custom, BellSynth.CreateWav(Ringtones.DefaultFocus));
            string key = Ringtones.FileKey(custom);
            Check("custom file key round-trips", Ringtones.FilePath(key) == custom);
            Check("custom file is valid", Ringtones.IsValid(key));
            Check("custom file display name", Ringtones.DisplayName(key) == "My Bell", Ringtones.DisplayName(key));
            Check("custom file is listed when selected",
                Ringtones.Options(key).Any(option => option.Key == key && option.Group == RingtoneGroup.Custom));
            Check("missing custom file is invalid", !Ringtones.IsValid(Ringtones.FileKey(custom + ".missing")));

            Check("clock color accepts #RRGGBB", AppSettings.IsHexColor("#1FD8A0"));
            Check("clock color rejects names", !AppSettings.IsHexColor("green"));
            Check("clock color rejects short hex", !AppSettings.IsHexColor("#FFF"));
            Check("clock color rejects alpha hex", !AppSettings.IsHexColor("#FF1FD8A0"));
            Check("clock color rejects empty", !AppSettings.IsHexColor(null));
            Check("icon size keeps a custom value", AppSettings.NormalizeIconSize(28) == 28);
            Check("icon size caps at the dock button", AppSettings.NormalizeIconSize(90) == AppSettings.MaxCustomIconSize);
            Check("icon size has a floor", AppSettings.NormalizeIconSize(5) == AppSettings.MinCustomIconSize);
            Check("missing icon size uses the default", AppSettings.NormalizeIconSize(0) == AppSettings.DefaultIconSize);
            Check("tray icon is embedded",
                Array.IndexOf(typeof(AppSettings).Assembly.GetManifestResourceNames(), "RightDock.AppIcon.ico") >= 0);

            double seconds = SoundService.WavDuration(custom);
            Check("wav duration matches synth length",
                Math.Abs(seconds - BellSynth.DurationOf(Ringtones.DefaultFocus)) < 0.1,
                seconds.ToString("0.00") + " vs " + BellSynth.DurationOf(Ringtones.DefaultFocus).ToString("0.00"));
        }
    }
}
