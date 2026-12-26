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
    /// modifier-only chord (Ctrl+Win by default) that RegisterHotKey cannot express (see ChordDetector),
    /// and the Escape key while typing. Keys are never swallowed and the hook
    /// callback only queues work on the dispatcher.
    /// </summary>
    internal sealed class GlobalKeyboardHookService : IDisposable
    {
        private NativeMethods.LowLevelKeyboardProc _callback;
        private IntPtr _hook;
        private bool _disposed;

        private readonly ChordDetector _chord = new ChordDetector(IsKeyDown);
        private bool _hasWinKey;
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
            uint[] keys = chordKeys?.ToArray() ?? Array.Empty<uint>();
            _hasWinKey = keys.Contains((uint)NativeMethods.VK_LWIN);
            _chord.SetKeys(keys);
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
            _chord.Reset();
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
            if (data.vkCode == NativeMethods.VK_NONE) return;
            uint canonical = Canonical(data.vkCode);

            if (isDown)
            {
                if (data.vkCode == NativeMethods.VK_ESCAPE && !_escapeFired)
                {
                    _escapeFired = true;
                    Raise(EscapePressed);
                }

                bool wasHeld = _chord.IsHeld;
                if (_chord.KeyDown(canonical)) Raise(ChordPressed);
                if (!wasHeld && _chord.IsHeld && _hasWinKey) Raise(KeepStartMenuClosed);
            }
            else
            {
                if (data.vkCode == NativeMethods.VK_ESCAPE)
                {
                    _escapeFired = false;
                }

                if (_chord.KeyUp(canonical)) Raise(ChordPressed);
            }
        }

        private static bool IsKeyDown(uint key)
        {
            return NativeMethods.GetAsyncKeyState((int)key) < 0
                || (key == NativeMethods.VK_LWIN && NativeMethods.GetAsyncKeyState(NativeMethods.VK_RWIN) < 0);
        }

        /// <summary>
        /// Letting go of the Windows key opens Start unless another key was pressed meanwhile, so
        /// this presses one that means nothing to any app.
        /// </summary>
        private static void KeepStartMenuClosed()
        {
            var press = new NativeMethods.INPUT { type = NativeMethods.INPUT_KEYBOARD };
            press.union.ki.wVk = NativeMethods.VK_NONE;
            NativeMethods.INPUT release = press;
            release.union.ki.dwFlags = NativeMethods.KEYEVENTF_KEYUP;
            NativeMethods.SendInput(2, new[] { press, release }, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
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
