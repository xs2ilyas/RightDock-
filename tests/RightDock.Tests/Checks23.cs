using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RightDock.Data;
using RightDock.Modules;
using RightDock.Modules.Prompts;
using RightDock.Modules.QuickAdd;
using RightDock.Services;

namespace RightDock.Tests
{
    /// <summary>Checks for the parts added in 2.3.0.</summary>
    internal static partial class Program
    {
        private static void RunVersion23(string root)
        {
            RunClipboardPrivacy();
            RunAutoBackup(root);
            RunTaskFocus(root);
            RunQuickAdd();
            RunScreenText();
            RunBlanks(root);
            RunDockPlace(root);
            RunScreenBreaks();
        }

        private static void RunScreenBreaks()
        {
            Section("screen breaks in Focus");
            var saved = new Dictionary<string, string>
            {
                ["quicktools"] = "{\"ScreenBreakEnabled\":true,\"ScreenBreakMinutes\":37,\"BreathPattern\":\"478\"}",
            };
            var context = new ModuleContext(new AppSettings(), null, new Scheduler(), null, null)
            {
                LoadModuleConfig = id => saved.TryGetValue(id, out string json) ? json : null,
                SaveModuleConfig = (id, json) => saved[id] = json,
            };

            var breaks = new RightDock.Modules.Focus.ScreenBreaks(context, () => false, null);
            Check("the settings of Quick Tools are taken over", breaks.Enabled && breaks.Minutes == 37);
            breaks.SetMinutes(500);
            breaks.SetEnabled(false);
            breaks = new RightDock.Modules.Focus.ScreenBreaks(context, () => false, null);
            Check("changes are kept by Focus from then on", !breaks.Enabled && breaks.Minutes == 240);

            var old = System.Text.Json.JsonSerializer.Deserialize<RightDock.Modules.QuickTools.QuickToolsConfig>(saved["quicktools"]);
            string again = System.Text.Json.JsonSerializer.Serialize(old);
            Check("Quick Tools does not lose them before that", old.BreathPattern == "478" && again.Contains("\"ScreenBreakMinutes\":37"), again);
        }

        private static void RunDockPlace(string root)
        {
            Section("dock side, monitor and order");
            NativeMethods.RECT Box(int left, int top, int right, int bottom) =>
                new NativeMethods.RECT { Left = left, Top = top, Right = right, Bottom = bottom };
            NativeMethods.POINT At(int x, int y) => new NativeMethods.POINT { X = x, Y = y };

            NativeMethods.RECT main = Box(0, 0, 2560, 1440);
            NativeMethods.RECT west = Box(-1920, 200, 0, 1280);
            NativeMethods.RECT above = Box(0, -1080, 1920, 0);

            NativeMethods.RECT strip = DockPlace.Strip(Box(0, 0, 2560, 1400), 75, false);
            Check("the dock takes the right side", strip.Left == 2485 && strip.Right == 2560 && strip.Bottom == 1400);
            strip = DockPlace.Strip(west, 50, true);
            Check("or the left side of any monitor", strip.Left == -1920 && strip.Right == -1870 && strip.Top == 200);

            Check("the right edge brings it back", DockPlace.AtEdge(main, At(2559, 700), false, 5)
                && !DockPlace.AtEdge(main, At(2500, 700), false, 5) && !DockPlace.AtEdge(main, At(0, 700), false, 5));
            Check("the left edge does on the left", DockPlace.AtEdge(west, At(-1920, 700), true, 5)
                && !DockPlace.AtEdge(west, At(-1920, 100), true, 5));
            Check("the mouse on another monitor does not", !DockPlace.AtEdge(west, At(3, 700), false, 5)
                && !DockPlace.AtEdge(main, At(2600, 700), false, 5));

            var all = new[] { main, west, above };
            Check("a monitor beside the edge is noticed", DockPlace.HasNeighbour(main, all, true) && DockPlace.HasNeighbour(west, all, false));
            Check("one above or below is not in the way", !DockPlace.HasNeighbour(main, new[] { main, above }, true)
                && !DockPlace.HasNeighbour(main, new[] { main, above }, false));
            Check("the outer edges are free", !DockPlace.HasNeighbour(main, all, false) && !DockPlace.HasNeighbour(west, all, true));

            ScreenFit.Screen Screen(string device, bool isMain, NativeMethods.RECT box) =>
                new ScreenFit.Screen(device, isMain, new ScreenFit.Area(box, box, 1, new IntPtr(1)));
            var screens = new List<ScreenFit.Screen>
            {
                Screen("A", true, main), Screen("B", false, west), Screen("C", false, above),
            };
            Check("monitors have clear names", DockPlace.Describe(screens, 0) == "Main screen, 2560 x 1440"
                && DockPlace.Describe(screens, 1) == "Screen 2 on the left, 1920 x 1080"
                && DockPlace.Describe(screens, 2) == "Screen 3 above, 1920 x 1080", DockPlace.Describe(screens, 2));

            List<ScreenFit.Screen> real = ScreenFit.Screens();
            Check("this computer's monitors are found", real.Count > 0 && real[0].IsMain && real.All(screen => screen.Device.Length > 0));
            DockPlace.Use(new AppSettings { DockSide = DockPlace.Left, DockMonitor = "\\\\.\\NOT-THERE" });
            Check("an unplugged monitor falls back to the main one",
                DockPlace.OnLeft && DockPlace.Area().Handle == ScreenFit.Primary().Handle);
            DockPlace.Use(new AppSettings { DockMonitor = real[0].Device.ToLowerInvariant() });
            Check("a connected one is used", !DockPlace.OnLeft && DockPlace.Area().Handle == real[0].Area.Handle);
            DockPlace.Use(new AppSettings());

            var items = new List<string> { "a", "b", "c", "d" };
            DragReorder.Move(items, 0, 2);
            Check("dragging down puts it after the others", string.Join("", items) == "bcad");
            DragReorder.Move(items, 3, 0);
            Check("dragging up puts it before them", string.Join("", items) == "dbca");
            Check("the drop goes to the nearest place", DragReorder.Target(1, 23, 44, 4) == 2 && DragReorder.Target(1, 20, 44, 4) == 1
                && DragReorder.Target(1, -500, 44, 4) == 0 && DragReorder.Target(1, 500, 44, 4) == 3);

            using (var data = new Database(Path.Combine(root, "order.db")))
            {
                data.Initialize();
                ModuleManager Manager()
                {
                    var settings = new AppSettings();
                    var scheduler = new Scheduler();
                    var manager = new ModuleManager(data, scheduler, new NotificationService(settings), new SoundService(settings), settings);
                    foreach (string id in new[] { "one", "two", "three", "four" }) manager.Register(new NamedModule(id));
                    return manager;
                }

                string Order(ModuleManager manager) => string.Join(" ", manager.GetDockEntries().Select(entry => entry.Module.Id));

                ModuleManager first = Manager();
                first.SetVisible("two", false);
                first.MoveInDock("four", 0);
                Check("modules can be moved", Order(first) == "four one three", Order(first));
                first.MoveInDock("four", 9);
                Check("a place that does not exist changes nothing", Order(first) == "four one three");
                first.SetVisible("two", true);
                Check("a hidden module keeps its place", Order(first) == "four two one three", Order(first));
                Check("the order is kept after a restart", Order(Manager()) == "four two one three", Order(Manager()));
            }
        }

        private sealed class NamedModule : ProductivityModule
        {
            internal NamedModule(string id)
            {
                Id = id;
            }

            public override string Id { get; }

            public override string Name => Id;

            public override string Description => Id;

            public override string IconKey => "lucide:box";

            public override System.Windows.FrameworkElement CreateCompactView() => new System.Windows.Controls.Grid();
        }

        private static void RunBlanks(string root)
        {
            Section("blanks in prompts and snippets");
            var english = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            var british = System.Globalization.CultureInfo.GetCultureInfo("en-GB");
            var now = new DateTime(2026, 12, 24, 17, 5, 0);
            var answers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["name"] = "Ali", ["order number"] = "42" };

            const string mail = "Hi {name}, order {order number} from {date} is ready. Bye {Name}!";
            Check("each blank is asked once, dates are not asked",
                string.Join("|", TextBlanks.ToAsk(mail)) == "name|order number", string.Join("|", TextBlanks.ToAsk(mail)));
            string filled = TextBlanks.Fill(mail, answers, now, english);
            Check("answers and the date go in", filled == "Hi Ali, order 42 from December 24, 2026 is ready. Bye Ali!", filled);
            Check("the date follows the region", TextBlanks.Fill("{date}", null, now, british) == "24 December 2026",
                TextBlanks.Fill("{date}", null, now, british));
            Check("so does the time", TextBlanks.Fill("{time}", null, now, british) == "17:05");
            Check("an empty answer keeps the blank",
                TextBlanks.Fill("Dear {name}", new Dictionary<string, string> { ["name"] = "" }, now, english) == "Dear {name}");
            Check("an answer with braces is not filled again",
                TextBlanks.Fill("{name}", new Dictionary<string, string> { ["name"] = "{date}" }, now, english) == "{date}");

            foreach (string code in new[]
            {
                "const a = `${name}`;", "{{ name }} and {{name}}", "{\"name\": 1}", "if (x) { return; }", "if (x){return}",
                "\\textbf{bold}", "{}", "{0}", "body { color: red }", "{ name }",
            })
            {
                Check("code is left alone: " + code, TextBlanks.ToAsk(code).Count == 0 && TextBlanks.Fill(code, answers, now, english) == code);
            }

            Check("other alphabets work", string.Join("|", TextBlanks.ToAsk("\u0633\u0644\u0627\u0645 {\u0646\u0627\u0645}")) == "\u0646\u0627\u0645");
            Check("a card says what it asks", TextBlanks.Describe(mail) == "Asks for name and order number"
                && TextBlanks.Describe("{a} {b} {c}") == "Asks for a, b and c"
                && TextBlanks.Describe("{a} {b} {c} {d}") == "Asks for a, b and 2 more"
                && TextBlanks.Describe("On {date}") == string.Empty);

            var prompts = new List<PromptItem>
            {
                new PromptItem { Id = "1", Title = "Reply to a client", Body = "Write a polite email" },
                new PromptItem { Id = "2", Title = "Email summary", Body = "Summarise this for a client" },
                new PromptItem { Id = "3", Title = null, Body = "Fix the grammar" },
            };
            Check("prompt search looks at title and text, titles first",
                string.Join("", PromptsModule.Search(prompts, "email").Select(item => item.Id)) == "21");
            Check("every word has to be there", string.Join("", PromptsModule.Search(prompts, "client polite").Select(item => item.Id)) == "1");
            Check("no search shows all of them in order", string.Join("", PromptsModule.Search(prompts, " ").Select(item => item.Id)) == "123");
        }

        private static void RunScreenText()
        {
            Section("text from the screen");
            Check("lines keep their order and empty ones go",
                ScreenTextReader.Join(new[] { "First line", "  ", "Second line" }) == "First line" + Environment.NewLine + "Second line");
            Check("Chinese and Japanese lose the added spaces",
                ScreenTextReader.Join(new[] { "\u4F60 \u597D RightDock 2" }) == "\u4F60\u597D RightDock 2");

            using (var tiny = new System.Drawing.Bitmap(60, 14))
            using (System.Drawing.Bitmap prepared = ScreenTextReader.Prepare(tiny, 10000))
            {
                Check("small pictures are enlarged", prepared.Width == 60 * 3 + 48 && prepared.Height == 14 * 3 + 48);
            }

            using (var wide = new System.Drawing.Bitmap(3000, 40))
            using (System.Drawing.Bitmap prepared = ScreenTextReader.Prepare(wide, 2600))
            {
                Check("and never past what Windows can read", prepared.Width <= 2600, prepared.Width.ToString());
            }

            if (!ScreenTextReader.IsAvailable)
            {
                Console.WriteLine("   (no Windows text reader here; reading real text was not checked)");
                return;
            }

            foreach ((System.Drawing.Color ink, System.Drawing.Color paper, string name) in new[]
            {
                (System.Drawing.Color.Black, System.Drawing.Color.White, "dark on light"),
                (System.Drawing.Color.FromArgb(230, 233, 240), System.Drawing.Color.FromArgb(21, 26, 35), "light on dark"),
            })
            {
                using (var picture = new System.Drawing.Bitmap(420, 62))
                using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(picture))
                using (var font = new System.Drawing.Font("Segoe UI", 10f))
                using (var brush = new System.Drawing.SolidBrush(ink))
                {
                    graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    graphics.Clear(paper);
                    graphics.DrawString("Please send the signed invoice by Friday", font, brush, 2, 4);
                    graphics.DrawString("Total amount 1250 euros", font, brush, 2, 32);
                    string read = ScreenTextReader.ReadAsync(picture).GetAwaiter().GetResult();
                    Check("Windows reads " + name + " text",
                        read == "Please send the signed invoice by Friday" + Environment.NewLine + "Total amount 1250 euros", read);
                }
            }
        }

        private static void RunQuickAdd()
        {
            Section("quick add");

            // A Thursday morning.
            var now = new DateTime(2026, 12, 24, 10, 20, 30);
            string Read(string text, bool dayFirst = true, QuickAddKind? chosen = null)
            {
                QuickAddResult result = QuickAddParser.Parse(text, now, dayFirst, chosen);
                return result.Kind.ToString()[0] + "|" + result.Title + "|"
                    + (result.DueLocal.HasValue ? result.DueLocal.Value.ToString("MM-dd HH:mm") + (result.DueLocal.Value.Year == 2026 ? "" : " " + result.DueLocal.Value.Year) : "-")
                    + (result.Recurrence == "none" ? "" : "|" + result.Recurrence);
            }

            foreach ((string text, string expected) in new[]
            {
                ("Call Ali tomorrow 5pm", "R|Call Ali|12-25 17:00"),
                ("call ali at 5", "R|Call ali|12-24 17:00"),
                ("Tomorrow at 9:30 call the bank", "R|Call the bank|12-25 09:30"),
                ("Send invoice at 9", "R|Send invoice|12-25 09:00"),
                ("Standup 08:15", "R|Standup|12-25 08:15"),
                ("Lunch with Sara at noon", "R|Lunch with Sara|12-24 12:00"),
                ("Submit the form by midnight", "R|Submit the form|12-25 00:00"),
                ("Meeting with Ayesha on Friday at 3 pm about budget", "R|Meeting with Ayesha about budget|12-25 15:00"),
                ("Call mum tonight", "R|Call mum|12-24 20:00"),
                ("Dinner tonight at 8", "R|Dinner|12-24 20:00"),
                ("Gym tomorrow morning", "R|Gym|12-25 09:00"),
                ("Gym tomorrow morning at 6", "R|Gym|12-25 06:00"),
                ("Check the oven in 20 min", "R|Check the oven|12-24 10:40"),
                ("Leave in half an hour", "R|Leave|12-24 10:50"),
                ("Follow up in 2 hours", "R|Follow up|12-24 12:20"),
                ("Follow up in 3 days", "T|Follow up|12-27 17:00"),
                ("Pay rent on 1 January", "T|Pay rent|01-01 17:00 2027"),
                ("Pay rent Jan 1 at 10am", "R|Pay rent|01-01 10:00 2027"),
                ("Renew passport on 5/3/2027", "T|Renew passport|03-05 17:00 2027"),
                ("Renew passport on 2027-03-05", "T|Renew passport|03-05 17:00 2027"),
                ("Report due by the 28th", "T|Report due|12-28 17:00"),
                ("Finish slides next Friday", "T|Finish slides|01-01 17:00 2027"),
                ("Finish slides Friday", "T|Finish slides|12-25 17:00"),
                ("Finish slides Thursday", "T|Finish slides|12-31 17:00"),
                ("Call Omar Thursday 3pm", "R|Call Omar|12-24 15:00"),
                ("Call Omar Thursday 9am", "R|Call Omar|12-31 09:00"),
                ("Buy milk today", "T|Buy milk|12-24 17:00"),
                ("Buy milk", "T|Buy milk|-"),
                ("todo buy milk", "T|Buy milk|-"),
                ("remind me to stretch", "R|Stretch|12-24 11:20"),
                ("Remind me tomorrow to call Ali", "R|Call Ali|12-25 09:00"),
                ("Take vitamins every day at 8am", "R|Take vitamins|12-25 08:00|daily"),
                ("Water the plants every 3 days", "T|Water the plants|12-24 17:00|custom:3"),
                ("Team call every Monday 11:00", "R|Team call|12-28 11:00|weekly"),
                ("Backup laptop weekly", "T|Backup laptop|12-24 17:00|weekly"),
                ("note: the wifi code changes tomorrow at 5pm", "N|the wifi code changes tomorrow at 5pm|-"),
            })
            {
                string actual = Read(text);
                Check("quick add: " + text, actual == expected, actual);
            }

            // Words that only look like dates stay where they are.
            foreach (string text in new[]
            {
                "Prepare weekly report", "Read today's news", "Buy 5 apples", "Meet at 5 Canal Road", "Read chapter 3",
                "Plan Friday party", "Watch the sun rise", "Ask if Sam may come", "Fix bug in 2 modules", "Print 3 copies in A4",
                "Compare 16:9 and 4:3 screens", "Order the iPhone 15",
            })
            {
                Check("quick add leaves alone: " + text, Read(text) == "T|" + text + "|-", Read(text));
            }

            Check("month first where that is the custom",
                Read("Renew passport on 5/3/2027", dayFirst: false) == "T|Renew passport|05-03 17:00 2027",
                Read("Renew passport on 5/3/2027", dayFirst: false));
            Check("a chosen kind wins", Read("Buy milk tomorrow", chosen: QuickAddKind.Reminder) == "R|Buy milk|12-25 09:00",
                Read("Buy milk tomorrow", chosen: QuickAddKind.Reminder));
            Check("a date on its own is kept as text", Read("tomorrow 5pm") == "R|Tomorrow 5pm|12-25 17:00", Read("tomorrow 5pm"));
            Check("long text becomes a note", Read(new string('a', 200)).StartsWith("N|", StringComparison.Ordinal));
            Check("empty text gives nothing", Read("   ") == "T||-", Read("   "));

            string Say(string text) => QuickAddParser.Describe(QuickAddParser.Parse(text, now, true), now);
            Check("says tomorrow", Say("Call Ali tomorrow 5pm") == "Tomorrow at 17:00", Say("Call Ali tomorrow 5pm"));
            Check("says the weekday", Say("Call on Monday") == "Monday", Say("Call on Monday"));
            Check("says the repeat", Say("Vitamins every day at 8am") == "Tomorrow at 08:00, every day", Say("Vitamins every day at 8am"));
            Check("says the date", Say("Rent on 1 February") == "Mon, Feb 1", Say("Rent on 1 February"));
            Check("day order follows Windows", QuickAddParser.DayComesFirst(new System.Globalization.CultureInfo("en-GB"))
                && !QuickAddParser.DayComesFirst(new System.Globalization.CultureInfo("en-US")));
        }

        private static void RunClipboardPrivacy()
        {
            Section("private clipboard copies");

            bool Private(params (string Format, object Value)[] formats)
            {
                Dictionary<string, object> data = formats.ToDictionary(item => item.Format, item => item.Value);
                return ClipboardPrivacy.IsPrivate(data.ContainsKey, format => data[format]);
            }

            MemoryStream Number(int value) => new MemoryStream(BitConverter.GetBytes(value));

            Check("plain text is not private", !Private(("UnicodeText", "hello")));
            Check("the exclude mark is private",
                Private(("UnicodeText", "secret"), ("ExcludeClipboardContentFromMonitorProcessing", null)));
            Check("the viewer-ignore mark is private",
                Private(("UnicodeText", "secret"), ("Clipboard Viewer Ignore", null)));
            Check("history flag 0 is private", Private(("CanIncludeInClipboardHistory", Number(0))));
            Check("history flag 1 is allowed", !Private(("CanIncludeInClipboardHistory", Number(1))));
            Check("history flag as bytes", Private(("CanIncludeInClipboardHistory", new byte[] { 0 }))
                && !Private(("CanIncludeInClipboardHistory", new byte[] { 1, 0, 0, 0 })));
            Check("an unreadable history flag counts as private", Private(("CanIncludeInClipboardHistory", null)));
        }

        private static void RunTaskFocus(string root)
        {
            Section("focus time on tasks");

            using (var database = new Database(Path.Combine(root, "focus.db")))
            {
                database.Initialize();
                var tasks = new TaskStore(database);
                var focus = new FocusStore(database);
                string worked = tasks.Add(new TaskItem { Title = "Worked on", Recurrence = "none" });
                string untouched = tasks.Add(new TaskItem { Title = "Untouched", Recurrence = "none" });
                Check("a new task has no focus time", tasks.Get(worked).FocusSeconds == 0);

                DateTime start = DateTime.UtcNow.AddHours(-2);
                focus.Finish(focus.Start(start, 1500, worked), start.AddMinutes(25), 1500, true);
                focus.Finish(focus.Start(start.AddMinutes(30), 1500, worked), start.AddMinutes(40), 600, false);
                focus.Finish(focus.Start(start.AddMinutes(50), 1500, null), start.AddMinutes(75), 1500, true);
                focus.Start(start.AddMinutes(80), 1500, worked);

                Check("finished sessions add up", tasks.Get(worked).FocusSeconds == 2100,
                    tasks.Get(worked).FocusSeconds.ToString());
                Check("other tasks stay at zero", tasks.Get(untouched).FocusSeconds == 0);
                Check("lists carry the time too",
                    tasks.Query("all", null).Single(task => task.Id == worked).FocusSeconds == 2100);
                Check("the row says it in words",
                    Modules.Tasks.TaskUi.Meta(tasks.Get(worked)) == "35 min focused", Modules.Tasks.TaskUi.Meta(tasks.Get(worked)));
            }
        }

        private static void RunAutoBackup(string root)
        {
            Section("automatic backup");

            string folder = Path.Combine(root, "auto");
            string fallback = Path.Combine(root, "fallback");
            Directory.CreateDirectory(folder);

            var day = new DateTime(2026, 12, 24, 9, 30, 0);
            int written = 0;
            void Write(string path)
            {
                written++;
                File.WriteAllText(path, "zip");
            }

            for (int i = 0; i < 9; i++) File.WriteAllText(AutoBackup.PathFor(folder, day.AddDays(-20 - i)), "old");

            // Files that are not automatic backups must survive every clean-up.
            string manual = Path.Combine(folder, "RightDock-backup-20250101-101010.zip");
            string safety = Path.Combine(folder, "pre-restore-20250101-101010");
            string lookalike = Path.Combine(folder, "RightDock-auto-notes.zip");
            File.WriteAllText(manual, "mine");
            File.WriteAllText(lookalike, "mine");
            Directory.CreateDirectory(safety);

            AutoBackupResult first = AutoBackup.Run(folder, fallback, day, Write);
            Check("first run of the day writes a backup", first.Created && written == 1 && File.Exists(first.Path));
            Check("the newest seven are kept", AutoBackup.List(folder).Count == 7, "count " + AutoBackup.List(folder).Count);
            Check("today is among them", AutoBackup.List(folder)[0] == first.Path, AutoBackup.List(folder)[0]);
            Check("other files are left alone",
                File.Exists(manual) && File.Exists(lookalike) && Directory.Exists(safety));
            Check("no half-written file is left", Directory.GetFiles(folder, "*.tmp").Length == 0);

            AutoBackupResult second = AutoBackup.Run(folder, fallback, day.AddHours(5), Write);
            Check("one backup a day", !second.Created && second.Error == null && written == 1);

            AutoBackupResult next = AutoBackup.Run(folder, fallback, day.AddDays(1), Write);
            Check("the next day makes a new one", next.Created && AutoBackup.List(folder).Count == 7);

            // A chosen folder that is gone (an unplugged drive) must not mean no backup at all.
            string file = Path.Combine(root, "not-a-folder");
            File.WriteAllText(file, "x");
            AutoBackupResult rescued = AutoBackup.Run(Path.Combine(file, "backups"), fallback, day, Write);
            Check("an unreachable folder falls back to the default one",
                rescued.Created && rescued.UsedFallback && rescued.Path.StartsWith(fallback, StringComparison.Ordinal),
                rescued.Path);

            int kept = AutoBackup.List(folder).Count;
            AutoBackupResult failed = AutoBackup.Run(folder, folder, day.AddDays(2), path => throw new IOException("disk full"));
            Check("a failed backup reports why and deletes nothing",
                !failed.Created && failed.Error == "disk full" && AutoBackup.List(folder).Count == kept);

            using (var database = new Database(Path.Combine(root, "backup-source.db")))
            {
                database.Initialize();
                new TaskStore(database).Add(new TaskItem { Title = "Survives a restore", Recurrence = "none" });
                var service = new DataBackupService(database);
                string target = Path.Combine(root, "real");
                AutoBackupResult real = AutoBackup.Run(target, target, day, path => service.CreateBackup(path));
                Check("a real backup is written", real.Created, real.Error);
                if (!real.Created) return;
                BackupInfo info = service.InspectBackup(real.Path);
                Check("and can be read back", info.Integrity == "ok" && info.Counts["Tasks"] == 1,
                    info.Integrity + ", " + info.TotalRows);
            }
        }
    }
}
