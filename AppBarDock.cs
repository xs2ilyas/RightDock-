using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using RightDock.Services;

namespace RightDock
{
    internal sealed class AppBarDock
    {
        private readonly IntPtr _hwnd;
        private readonly int _callbackMessage;
        private bool _registered;
        private int _edge = NativeMethods.ABE_RIGHT;

        public AppBarDock(IntPtr hwnd, int callbackMessage)
        {
            _hwnd = hwnd;
            _callbackMessage = callbackMessage;
        }

        /// <summary>Dock width in WPF units.</summary>
        public int Width { get; set; } = AppSettings.DefaultDockWidth;

        public bool IsRegistered => _registered;

        public NativeMethods.RECT ReservedRect { get; private set; }

        public long LastReserveTicks { get; private set; }

        /// <summary>Asks Windows for a strip at one side of the monitor, which other windows then keep free.</summary>
        public bool Reserve(ScreenFit.Area area, bool left)
        {
            if (area.Handle == IntPtr.Zero) return false;

            _edge = left ? NativeMethods.ABE_LEFT : NativeMethods.ABE_RIGHT;
            var data = CreateData();
            if (!_registered)
            {
                NativeMethods.SHAppBarMessage(NativeMethods.ABM_NEW, ref data);
                _registered = true;
            }

            var proposed = CreateData();
            proposed.rc = area.Monitor;
            NativeMethods.SHAppBarMessage(NativeMethods.ABM_QUERYPOS, ref proposed);

            proposed.rc = DockPlace.Strip(proposed.rc, (int)Math.Round(Width * area.Scale), left);
            NativeMethods.SHAppBarMessage(NativeMethods.ABM_SETPOS, ref proposed);

            ReservedRect = proposed.rc;
            LastReserveTicks = Stopwatch.GetTimestamp();
            return true;
        }

        public void Unregister()
        {
            if (!_registered) return;

            var data = CreateData();
            NativeMethods.SHAppBarMessage(NativeMethods.ABM_REMOVE, ref data);
            _registered = false;
        }

        private NativeMethods.APPBARDATA CreateData()
        {
            return new NativeMethods.APPBARDATA
            {
                cbSize = Marshal.SizeOf<NativeMethods.APPBARDATA>(),
                hWnd = _hwnd,
                uCallbackMessage = _callbackMessage,
                uEdge = _edge,
            };
        }
    }
}
