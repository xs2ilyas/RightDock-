using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace RightDock.Services
{
    /// <summary>
    /// One low-level keyboard hook for the whole application. It detects a
    /// modifier-only chord (Ctrl+Win by default) that RegisterHotKey cannot express,
    /// and the Escape key while typing. Keys are never swallowed and the hook
    /// callback only queues work on the dispatcher.
    /// </summary>
    internal sealed class GlobalKeyboardHookService : IDisposable
    {
        private NativeMethods.LowLevelKeyboardProc _callback;
        private IntPtr _hook;
        private bool _disposed;

        private readonly HashSet<uint> _chordKeys = new HashSet<uint>();
        private readonly HashSet<uint> _downKeys = new HashSet<uint>();

        private bool _chordFired;
        private bool _escapeFired;

        internal event Action ChordPressed;

        internal event Action EscapePressed;

        internal bool IsRunning => _hook != IntPtr.Zero;

        internal void Start(IEnumerable<uint> chordKeys)
        {
            SetChord(chordKeys);

            if (_disposed || _hook != IntPtr.Zero) return;

            try
            {
                _callback = HookProc;
                _hook = NativeMethods.SetWindowsHookEx(
                    NativeMethods.WH_KEYBOARD_LL, _callback,
                    NativeMethods.GetModuleHandle(null), 0);

                if (_hook == IntPtr.Zero)
                {
                    int error = Marshal.GetLastWin32Error();
                    _callback = null;
                    Log.Error("Could not install the global keyboard hook (error " + error + ").");
                }
            }
            catch (Exception ex)
            {
                _callback = null;
                Log.Error("Could not install the global keyboard hook.", ex);
            }
        }

        internal void SetChord(IEnumerable<uint> chordKeys)
        {
            _chordKeys.Clear();
            if (chordKeys != null)
            {
                foreach (uint key in chordKeys) _chordKeys.Add(key);
            }

            _chordFired = false;
        }

        internal void Stop()
        {
            if (_hook == IntPtr.Zero) return;

            try
            {
                NativeMethods.UnhookWindowsHookEx(_hook);
            }
            catch (Exception ex)
            {
                Log.Error("Could not release the global keyboard hook.", ex);
            }

            _hook = IntPtr.Zero;
            _callback = null;
            _downKeys.Clear();
            _chordFired = false;
            _escapeFired = false;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }

        internal static uint Canonical(uint vk)
        {
            switch (vk)
            {
                case (uint)NativeMethods.VK_LCONTROL:
                case (uint)NativeMethods.VK_RCONTROL:
                    return (uint)NativeMethods.VK_CONTROL;
                case (uint)NativeMethods.VK_LSHIFT:
                case (uint)NativeMethods.VK_RSHIFT:
                    return (uint)NativeMethods.VK_SHIFT;
                case (uint)NativeMethods.VK_LMENU:
                case (uint)NativeMethods.VK_RMENU:
                    return (uint)NativeMethods.VK_MENU;
                case (uint)NativeMethods.VK_RWIN:
                    return (uint)NativeMethods.VK_LWIN;
                default:
                    return vk;
            }
        }

        private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    HandleKey(wParam.ToInt32(), lParam);
                }
                catch (Exception ex)
                {
                    Log.Error("Keyboard hook processing failed.", ex);
                }
            }

            return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        private void HandleKey(int message, IntPtr lParam)
        {
            bool isDown = message == NativeMethods.WM_KEYDOWN || message == NativeMethods.WM_SYSKEYDOWN;
            bool isUp = message == NativeMethods.WM_KEYUP || message == NativeMethods.WM_SYSKEYUP;
            if (!isDown && !isUp) return;

            var data = (NativeMethods.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(
                lParam, typeof(NativeMethods.KBDLLHOOKSTRUCT));
            uint canonical = Canonical(data.vkCode);

            if (isDown)
            {
                _downKeys.Add(canonical);

                if (data.vkCode == NativeMethods.VK_ESCAPE && !_escapeFired)
                {
                    _escapeFired = true;
                    Raise(EscapePressed);
                }

                if (_chordKeys.Count > 0 && !_chordFired
                    && _chordKeys.All(key => _downKeys.Contains(key)))
                {
                    _chordFired = true;
                    Raise(ChordPressed);
                }
            }
            else
            {
                _downKeys.Remove(canonical);

                if (data.vkCode == NativeMethods.VK_ESCAPE)
                {
                    _escapeFired = false;
                }

                if (!_chordKeys.All(key => _downKeys.Contains(key)))
                {
                    _chordFired = false;
                }
            }
        }

        private static void Raise(Action action)
        {
            if (action == null) return;

            try
            {
                Dispatcher dispatcher = Application.Current?.Dispatcher;
                if (dispatcher != null) dispatcher.BeginInvoke(action);
                else action();
            }
            catch (Exception ex)
            {
                Log.Error("Could not dispatch a keyboard hook event.", ex);
            }
        }
    }
}
