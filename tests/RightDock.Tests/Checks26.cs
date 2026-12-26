using System.Collections.Generic;
using System.Linq;
using RightDock.Modules.SmartClipboard;
using RightDock.Services;

namespace RightDock.Tests
{
    internal static partial class Program
    {
        /// <summary>Checks for version 2.6: the shortcut that types the last copied text.</summary>
        private static void RunVersion26()
        {
            Section("shortcut to type");
            const uint Ctrl = 0x11, Win = 0x5B, Alt = 0x12, Left = 0x25, L = 0x4C, C = 0x43, V = 0x56;

            var held = new HashSet<uint>();
            ChordDetector chord = null;
            void Use(string hotkey)
            {
                held.Clear();
                chord = new ChordDetector(held.Contains);
                chord.SetKeys(SmartClipboardDefaults.FindHotkey(hotkey).Keys);
            }

            // "+" presses, "-" lets go; the answer is how often the shortcut was used.
            int Play(params (char Move, uint Key)[] moves)
            {
                int used = 0;
                foreach ((char move, uint key) in moves)
                {
                    if (move == '+')
                    {
                        if (chord.KeyDown(key)) used++;
                        held.Add(key);
                    }
                    else
                    {
                        if (chord.KeyUp(key)) used++;
                        held.Remove(key);
                    }
                }

                return used;
            }

            Use("Ctrl+Win");
            Check("holding Ctrl + Win does nothing yet", Play(('+', Ctrl), ('+', Win)) == 0 && chord.IsHeld);
            Check("letting go uses it once", Play(('-', Win), ('-', Ctrl)) == 1 && !chord.IsHeld);
            Check("the other order works too", Play(('+', Win), ('+', Ctrl), ('-', Win), ('-', Ctrl)) == 1);
            Check("holding the keys repeats nothing",
                Play(('+', Ctrl), ('+', Win), ('+', Win), ('+', Win), ('-', Ctrl), ('-', Win)) == 1);
            Check("Ctrl + Win + Left stays a Windows shortcut",
                Play(('+', Ctrl), ('+', Win), ('+', Left), ('-', Left), ('-', Win), ('-', Ctrl)) == 0);
            Check("also when Left is let go last",
                Play(('+', Ctrl), ('+', Win), ('+', Left), ('-', Win), ('-', Ctrl), ('-', Left)) == 0);
            Check("and it works again right after", Play(('+', Ctrl), ('+', Win), ('-', Win), ('-', Ctrl)) == 1);
            Check("Ctrl or Win alone does nothing", Play(('+', Ctrl), ('-', Ctrl), ('+', Win), ('-', Win)) == 0);
            Check("copying and then touching Win does nothing",
                Play(('+', Ctrl), ('+', C), ('-', C), ('+', Win), ('-', Win), ('-', Ctrl)) == 0);

            // Win + L: the lock screen takes over, and nobody hears that the keys were let go.
            Play(('+', Win), ('+', L));
            held.Clear();
            Check("Ctrl after unlocking does nothing", Play(('+', Ctrl), ('-', Ctrl)) == 0);
            Check("and the shortcut still works", Play(('+', Ctrl), ('+', Win), ('-', Win), ('-', Ctrl)) == 1);

            Use("Ctrl+Alt+V");
            Check("a shortcut with a letter counts on the press", Play(('+', Ctrl), ('+', Alt), ('+', V)) == 1);
            Check("once, however long it is held", Play(('+', V), ('+', V), ('-', V), ('-', Alt), ('-', Ctrl)) == 0);
            Check("and works while Ctrl stays down after copying",
                Play(('+', Ctrl), ('+', C), ('-', C), ('+', Alt), ('+', V), ('-', V), ('-', Alt), ('-', Ctrl)) == 1);

            chord.SetKeys(null);
            Check("switched off, nothing counts", Play(('+', Ctrl), ('+', Win), ('-', Win), ('-', Ctrl)) == 0);
            Check("every offered shortcut can be used", SmartClipboardDefaults.Hotkeys.All(option =>
            {
                Use(option.Key);
                return Play(option.Keys.Select(key => ('+', key)).Concat(option.Keys.Select(key => ('-', key))).ToArray()) == 1;
            }));
        }
    }
}
