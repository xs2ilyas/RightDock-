using System;
using System.Diagnostics;

namespace RightDock.Services
{
    /// <summary>
    /// Remembers the most recent foreground window that belongs to another process.
    /// Used to restore focus for simulated typing without polling.
    /// </summary>
    internal sealed class ForegroundTracker : IDisposable
    {
        private NativeMethods.WinEventDelegate _callback;
        private IntPtr _hook;
        private bool _disposed;

        internal IntPtr LastExternalWindow { get; private set; }

        internal void Start()
        {
            if (_disposed || _hook != IntPtr.Zero) return;

            try
            {
                _callback = OnForegroundChanged;
                _hook = NativeMethods.SetWinEventHook(
                    NativeMethods.EVENT_SYSTEM_FOREGROUND,
                    NativeMethods.EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero,
                    _callback,
                    0,
                    0,
                    NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);

                if (_hook == IntPtr.Zero)
                {
                    Log.Error("Could not install the foreground window tracker.");
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not start the foreground window tracker.", ex);
            }

            CaptureCurrent();
        }

        internal void Stop()
        {
            if (_hook == IntPtr.Zero) return;

            try
            {
                NativeMethods.UnhookWinEvent(_hook);
            }
            catch (Exception ex)
            {
                Log.Error("Could not release the foreground window tracker.", ex);
            }

            _hook = IntPtr.Zero;
            _callback = null;
        }

        internal void CaptureCurrent()
        {
            IntPtr hwnd = NativeMethods.GetForegroundWindow();
            if (IsExternalWindow(hwnd)) LastExternalWindow = hwnd;
        }

        internal static bool IsExternalWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero
                || !NativeMethods.IsWindow(hwnd)
                || !NativeMethods.IsWindowVisible(hwnd))
            {
                return false;
            }

            try
            {
                NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
                return pid != 0 && pid != (uint)Process.GetCurrentProcess().Id;
            }
            catch
            {
                return false;
            }
        }

        internal static string ProcessName(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return null;

            try
            {
                NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == 0) return null;

                using (Process process = Process.GetProcessById((int)pid))
                {
                    return process.ProcessName;
                }
            }
            catch
            {
                return null;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }

        private void OnForegroundChanged(IntPtr hook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint eventThread, uint eventTime)
        {
            if (hwnd != IntPtr.Zero && IsExternalWindow(hwnd))
            {
                LastExternalWindow = hwnd;
            }
        }
    }
}
