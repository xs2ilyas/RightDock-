using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Interop;

namespace RightDock.Services
{
    internal sealed class ShortcutOption
    {
        internal ShortcutOption(string key, string label, uint modifiers, uint virtualKey)
        {
            Key = key;
            Label = label;
            Modifiers = modifiers;
            VirtualKey = virtualKey;
        }

        internal string Key { get; }

        internal string Label { get; }

        internal uint Modifiers { get; }

        internal uint VirtualKey { get; }

        internal bool IsOff => VirtualKey == 0;

        public override string ToString() => Label;
    }

    /// <summary>
    /// Keyboard shortcuts that work in every app. Windows gives each one to a single program,
    /// so registering can fail when another app was first; IsTaken then says so in Settings.
    /// </summary>
    internal sealed class ShortcutService : IDisposable
    {
        internal const string QuickAdd = "quick-add";
        internal const string ScreenText = "screen-text";
        internal const string Off = "off";

        private const uint Alt = 0x0001;
        private const uint Control = 0x0002;
        private const uint Shift = 0x0004;
        private const uint NoRepeat = 0x4000;
        private const int WM_HOTKEY = 0x0312;

        private static readonly ShortcutOption OffOption = new ShortcutOption(Off, "Off", 0, 0);

        internal static readonly ShortcutOption[] QuickAddOptions =
        {
            new ShortcutOption("Ctrl+Alt+A", "Ctrl + Alt + A", Control | Alt, 'A'),
            new ShortcutOption("Alt+Shift+A", "Alt + Shift + A", Alt | Shift, 'A'),
            new ShortcutOption("Ctrl+Shift+Space", "Ctrl + Shift + Space", Control | Shift, 0x20),
            new ShortcutOption("Ctrl+Alt+Space", "Ctrl + Alt + Space", Control | Alt, 0x20),
            OffOption,
        };

        internal static readonly ShortcutOption[] ScreenTextOptions =
        {
            new ShortcutOption("Ctrl+Alt+T", "Ctrl + Alt + T", Control | Alt, 'T'),
            new ShortcutOption("Alt+Shift+T", "Alt + Shift + T", Alt | Shift, 'T'),
            new ShortcutOption("Ctrl+Alt+X", "Ctrl + Alt + X", Control | Alt, 'X'),
            OffOption,
        };

        private sealed class Entry
        {
            internal int Number;
            internal string Key;
            internal bool Registered;
            internal Action Pressed;
        }

        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private HwndSource _source;
        private bool _disposed;

        internal static ShortcutOption Find(ShortcutOption[] options, string key)
        {
            return options.FirstOrDefault(option => string.Equals(option.Key, key, StringComparison.OrdinalIgnoreCase))
                ?? options[0];
        }

        /// <summary>Sets or changes a shortcut. False when another program already uses it.</summary>
        internal bool Set(string id, ShortcutOption option, Action pressed)
        {
            if (_disposed) return false;

            if (!_entries.TryGetValue(id, out Entry entry))
            {
                entry = new Entry { Number = _entries.Count + 1 };
                _entries[id] = entry;
            }

            entry.Pressed = pressed;
            if (entry.Registered && entry.Key == option.Key) return true;

            if (entry.Registered) NativeMethods.UnregisterHotKey(_source.Handle, entry.Number);
            entry.Registered = false;
            entry.Key = option.Key;
            if (option.IsOff) return true;

            try
            {
                EnsureWindow();
                entry.Registered = NativeMethods.RegisterHotKey(_source.Handle, entry.Number,
                    option.Modifiers | NoRepeat, option.VirtualKey);
            }
            catch (Exception ex)
            {
                Log.Error("Could not set up a keyboard shortcut.", ex);
            }

            if (!entry.Registered) Log.Info("The shortcut " + option.Label + " is used by another app.");
            return entry.Registered;
        }

        /// <summary>True when the chosen shortcut could not be had because another app holds it.</summary>
        internal bool IsTaken(string id)
        {
            return _entries.TryGetValue(id, out Entry entry) && entry.Key != Off && !entry.Registered;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_source == null) return;

            foreach (Entry entry in _entries.Values)
            {
                if (entry.Registered) NativeMethods.UnregisterHotKey(_source.Handle, entry.Number);
            }

            _source.RemoveHook(OnMessage);
            _source.Dispose();
            _source = null;
        }

        private void EnsureWindow()
        {
            if (_source != null) return;
            _source = new HwndSource(0, 0, 0, 0, 0, "RightDockShortcuts", IntPtr.Zero);
            _source.AddHook(OnMessage);
        }

        private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != WM_HOTKEY) return IntPtr.Zero;

            handled = true;
            Entry entry = _entries.Values.FirstOrDefault(item => item.Number == wParam.ToInt32());
            try
            {
                entry?.Pressed?.Invoke();
            }
            catch (Exception ex)
            {
                Log.Error("A keyboard shortcut failed.", ex);
            }

            return IntPtr.Zero;
        }
    }
}
