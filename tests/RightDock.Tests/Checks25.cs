using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using RightDock.Data;
using RightDock.Modules;
using RightDock.Modules.SmartClipboard;

namespace RightDock.Tests
{
    internal static partial class Program
    {
        /// <summary>Checks for version 2.5: Trace on the pill, and the pill's short text.</summary>
        private static void RunVersion25(string root)
        {
            Section("trace on the pill");
            using (var database = new Database(Path.Combine(root, "trace.db")))
            {
                database.Initialize();
                int started = 0;
                long after = 0;
                var clock = new Stopwatch();
                var context = new ModuleContext(new AppSettings(), database, null, null, null)
                {
                    LoadModuleConfig = _ => null,
                    SaveModuleConfig = (_, __) => { },
                    CaptureScreenText = () =>
                    {
                        started++;
                        after = clock.ElapsedMilliseconds;
                    },
                };

                // Only initialized, never activated: nothing here listens to the real clipboard.
                var module = new SmartClipboardModule();
                module.Initialize(context);

                clock.Start();
                module.TraceScreen();
                Wait(500);
                Check("nothing happens in the first moment", started == 0);
                Wait(900);
                Check("it starts after one second", started == 1 && after >= 950 && after < 1400, started + " after " + after + " ms");

                module.TraceScreen();
                Wait(100);
                module.TraceScreen();
                Wait(1400);
                Check("two quick clicks start it once", started == 2, started.ToString());

                module.TraceScreen();
                module.Deactivate();
                Wait(1300);
                Check("switching the module off cancels it", started == 2, started.ToString());

                string full = string.Join("\r\n", new string[40]).Replace("\r\n", "A full line of copied text.\r\n");
                var store = new ClipboardStore(database);
                store.Add(full, 10);
                Check("the pill shortens only what it shows", module.LastCopied()?.Content == full
                    && SmartClipboardModule.Preview(module.LastCopied().Content, 230).Length <= 230);
            }
        }

        private static void Wait(int milliseconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            timer.Tick += (_, __) =>
            {
                timer.Stop();
                frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
    }
}
