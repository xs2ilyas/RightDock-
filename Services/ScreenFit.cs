using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace RightDock.Services
{
    /// <summary>
    /// Screen measurements for placing windows. Works in real pixels per monitor, so it stays
    /// right on any resolution and scaling, on several monitors, and when either changes while
    /// Right Dock is running (SystemParameters.WorkArea only follows the sign-in scaling).
    /// </summary>
    internal static class ScreenFit
    {
        internal readonly struct Area
        {
            internal Area(NativeMethods.RECT monitor, NativeMethods.RECT work, double scale, IntPtr handle)
            {
                Monitor = monitor;
                Work = work;
                Scale = scale;
                Handle = handle;
            }

            /// <summary>The whole monitor, in pixels.</summary>
            internal NativeMethods.RECT Monitor { get; }

            /// <summary>The monitor without the taskbar and docked bars, in pixels.</summary>
            internal NativeMethods.RECT Work { get; }

            internal double Scale { get; }

            internal IntPtr Handle { get; }

            /// <summary>Usable width in WPF units.</summary>
            internal double Width => (Work.Right - Work.Left) / Scale;

            /// <summary>Usable height in WPF units.</summary>
            internal double Height => (Work.Bottom - Work.Top) / Scale;

            internal bool SameAs(Area other)
            {
                return Handle == other.Handle && Scale == other.Scale
                    && Work.Left == other.Work.Left && Work.Top == other.Work.Top
                    && Work.Right == other.Work.Right && Work.Bottom == other.Work.Bottom;
            }
        }

        /// <summary>One connected monitor.</summary>
        internal sealed class Screen
        {
            internal Screen(string device, bool isMain, Area area)
            {
                Device = device;
                IsMain = isMain;
                Area = area;
            }

            /// <summary>The name Windows gives it, such as \\.\DISPLAY2.</summary>
            internal string Device { get; }

            internal bool IsMain { get; }

            internal Area Area { get; }
        }

        /// <summary>Every connected monitor: the main one first, the others from left to right.</summary>
        internal static List<Screen> Screens()
        {
            var screens = new List<Screen>();
            NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, __, ___) =>
            {
                var info = new NativeMethods.MONITORINFOEX { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>() };
                if (NativeMethods.GetMonitorInfoEx(monitor, ref info))
                {
                    screens.Add(new Screen(info.szDevice, (info.dwFlags & NativeMethods.MONITORINFOF_PRIMARY) != 0,
                        new Area(info.rcMonitor, info.rcWork, ScaleOf(monitor), monitor)));
                }

                return true;
            }, IntPtr.Zero);

            return screens.OrderByDescending(screen => screen.IsMain)
                .ThenBy(screen => screen.Area.Monitor.Left)
                .ThenBy(screen => screen.Area.Monitor.Top)
                .ToList();
        }

        /// <summary>The main monitor.</summary>
        internal static Area Primary()
        {
            return FromPoint(new NativeMethods.POINT { X = 0, Y = 0 });
        }

        internal static Area AtCursor()
        {
            return NativeMethods.GetCursorPos(out NativeMethods.POINT cursor) ? FromPoint(cursor) : Primary();
        }

        internal static Area FromPoint(NativeMethods.POINT point)
        {
            return FromMonitor(NativeMethods.MonitorFromPoint(point, NativeMethods.MONITOR_DEFAULTTONEAREST));
        }

        internal static Area For(Window window)
        {
            IntPtr handle = window == null ? IntPtr.Zero : new WindowInteropHelper(window).Handle;
            return handle == IntPtr.Zero
                ? Primary()
                : FromMonitor(NativeMethods.MonitorFromWindow(handle, NativeMethods.MONITOR_DEFAULTTONEAREST));
        }

        internal static Area FromMonitor(IntPtr monitor)
        {
            var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
            if (monitor == IntPtr.Zero || !NativeMethods.GetMonitorInfo(monitor, ref info))
            {
                Rect work = SystemParameters.WorkArea;
                var fallback = new NativeMethods.RECT
                {
                    Left = (int)work.Left,
                    Top = (int)work.Top,
                    Right = (int)work.Right,
                    Bottom = (int)work.Bottom,
                };
                return new Area(fallback, fallback, 1, monitor);
            }

            return new Area(info.rcMonitor, info.rcWork, ScaleOf(monitor), monitor);
        }

        internal static double ScaleOf(IntPtr monitor)
        {
            try
            {
                if (NativeMethods.GetDpiForMonitor(monitor, 0, out uint dpiX, out _) == 0 && dpiX > 0)
                {
                    return dpiX / 96.0;
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not read the monitor scaling.", ex);
            }

            return 1;
        }

        /// <summary>
        /// Moves a shown window so its top-left corner is at (left, top), measured in WPF units
        /// from the top-left of the area's usable space, and keeps it inside that space.
        /// </summary>
        internal static void MoveTo(Window window, Area area, double left, double top)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;

            double width = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
            double height = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
            left = Clamp(left, area.Width - width);
            top = Clamp(top, area.Height - height);

            NativeMethods.SetWindowPos(handle, IntPtr.Zero,
                area.Work.Left + (int)Math.Round(left * area.Scale),
                area.Work.Top + (int)Math.Round(top * area.Scale),
                0, 0, NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
        }

        /// <summary>
        /// Shows a window on the given monitor and puts it in its place. The window first moves
        /// to that monitor, so it takes on the monitor's scaling before it is measured.
        /// </summary>
        internal static void Place(Window window, Area area, Action place)
        {
            window.Left = area.Work.Left / area.Scale;
            window.Top = area.Work.Top / area.Scale;
            if (!window.IsVisible) window.Show();
            MoveTo(window, area, 0, 0);
            window.UpdateLayout();
            place();
        }

        internal static void Center(Window window, Area area)
        {
            MoveTo(window, area, (area.Width - window.ActualWidth) / 2, (area.Height - window.ActualHeight) / 2);
        }

        /// <summary>
        /// Shrink factor that makes content of the given size fit the space, or 1 when it already
        /// does. Text stays readable, so it never goes below 60 percent.
        /// </summary>
        internal static double ShrinkToFit(double neededWidth, double neededHeight, double width, double height)
        {
            if (neededWidth <= 0 || neededHeight <= 0) return 1;
            double factor = Math.Min(1, Math.Min(width / neededWidth, height / neededHeight));
            return Math.Max(0.6, factor);
        }

        /// <summary>
        /// Size for a full module window: it grows with the screen, stays comfortable on large
        /// monitors and never leaves a small one.
        /// </summary>
        internal static Size FullPanelSize(double workWidth, double workHeight)
        {
            double width = Math.Max(1010, Math.Min(1320, workWidth * 0.58));
            double height = Math.Max(690, Math.Min(840, workHeight * 0.72));
            return new Size(Math.Min(width, Math.Max(320, workWidth - 16)), Math.Min(height, Math.Max(300, workHeight - 16)));
        }

        /// <summary>True while a borderless window (video, game, slideshow) covers the monitor.</summary>
        internal static bool IsFullscreenAppOn(IntPtr monitor)
        {
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            if (foreground == IntPtr.Zero) return false;

            NativeMethods.GetWindowThreadProcessId(foreground, out uint pid);
            if (pid == (uint)Environment.ProcessId) return false;

            var className = new StringBuilder(64);
            NativeMethods.GetClassName(foreground, className, className.Capacity);
            string name = className.ToString();
            if (name == "Progman" || name == "WorkerW"
                || name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd")
            {
                return false;
            }

            // Fullscreen videos and players are borderless; maximized windows keep a caption.
            long style = NativeMethods.GetWindowLongPtr(foreground, NativeMethods.GWL_STYLE).ToInt64();
            if ((style & NativeMethods.WS_CAPTION) != 0) return false;
            if (!NativeMethods.GetWindowRect(foreground, out NativeMethods.RECT rect)) return false;
            if (monitor != NativeMethods.MonitorFromWindow(foreground, NativeMethods.MONITOR_DEFAULTTONEAREST)) return false;

            var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
            if (!NativeMethods.GetMonitorInfo(monitor, ref info)) return false;

            const int tolerance = 2;
            NativeMethods.RECT bounds = info.rcMonitor;
            return rect.Left <= bounds.Left + tolerance
                && rect.Top <= bounds.Top + tolerance
                && rect.Right >= bounds.Right - tolerance
                && rect.Bottom >= bounds.Bottom - tolerance;
        }

        /// <summary>Keeps a window from taking focus or showing up in Alt+Tab.</summary>
        internal static void MakeNoActivate(Window window)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;

            long style = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE).ToInt64();
            NativeMethods.SetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE,
                new IntPtr(style | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW));
        }

        /// <summary>
        /// Lifts a window above any other that covers the given part of it, also other
        /// always-on-top windows. The window's own menus and tooltips stay above it.
        /// </summary>
        internal static void KeepOnTop(Window window, FrameworkElement part)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero || !window.IsVisible) return;

            Point topLeft = part.PointToScreen(new Point(0, 0));
            Point bottomRight = part.PointToScreen(new Point(part.ActualWidth, part.ActualHeight));

            IntPtr above = handle;
            for (int i = 0; i < 500; i++)
            {
                above = NativeMethods.GetWindow(above, NativeMethods.GW_HWNDPREV);
                if (above == IntPtr.Zero) return;

                if (!NativeMethods.IsWindowVisible(above)
                    || NativeMethods.GetWindow(above, NativeMethods.GW_OWNER) == handle
                    || !NativeMethods.GetWindowRect(above, out NativeMethods.RECT rect)
                    || rect.Left >= bottomRight.X || rect.Right <= topLeft.X
                    || rect.Top >= bottomRight.Y || rect.Bottom <= topLeft.Y)
                {
                    continue;
                }

                NativeMethods.SetWindowPos(handle, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                return;
            }
        }

        private static double Clamp(double value, double max)
        {
            return Math.Max(0, Math.Min(Math.Max(0, max), value));
        }
    }
}
