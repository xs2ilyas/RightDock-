using System;
using System.Collections.Generic;
using System.Linq;

namespace RightDock.Services
{
    /// <summary>
    /// Where the dock is: which side of which monitor. The dock window follows it, and so do the
    /// panels that open beside the dock.
    /// </summary>
    internal static class DockPlace
    {
        internal const string Left = "left";
        internal const string Right = "right";

        private static string _device;

        /// <summary>True when the dock is on the left side of its monitor.</summary>
        internal static bool OnLeft { get; private set; }

        internal static void Use(AppSettings settings)
        {
            OnLeft = settings?.DockSide == Left;
            _device = settings?.DockMonitor;
        }

        /// <summary>The monitor the dock is on: the chosen one, or the main one while that is not connected.</summary>
        internal static ScreenFit.Area Area()
        {
            if (string.IsNullOrEmpty(_device)) return ScreenFit.Primary();

            ScreenFit.Screen chosen = ScreenFit.Screens().FirstOrDefault(screen => Same(screen.Device, _device));
            return chosen == null ? ScreenFit.Primary() : chosen.Area;
        }

        internal static bool Same(string device, string other)
        {
            return string.Equals(device, other, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>True when the mouse is at the edge that brings the hidden dock back.</summary>
        internal static bool AtEdge(NativeMethods.RECT monitor, NativeMethods.POINT mouse, bool left, int depth)
        {
            if (mouse.X < monitor.Left || mouse.X >= monitor.Right || mouse.Y < monitor.Top || mouse.Y >= monitor.Bottom) return false;
            return left ? mouse.X < monitor.Left + depth : mouse.X >= monitor.Right - depth;
        }

        /// <summary>
        /// True when another monitor continues past the dock's edge. A dock that slid out there
        /// would show up on that monitor.
        /// </summary>
        internal static bool HasNeighbour(NativeMethods.RECT monitor, IEnumerable<NativeMethods.RECT> all, bool left)
        {
            return all.Any(other =>
                other.Top < monitor.Bottom && other.Bottom > monitor.Top
                && (left ? other.Left < monitor.Left : other.Right > monitor.Right));
        }

        /// <summary>The strip the dock takes, at the chosen side of the space Windows offers.</summary>
        internal static NativeMethods.RECT Strip(NativeMethods.RECT space, int width, bool left)
        {
            if (left) space.Right = space.Left + width;
            else space.Left = space.Right - width;
            return space;
        }

        /// <summary>"Main screen, 2560 x 1440" or "Screen 2 on the left, 1920 x 1080".</summary>
        internal static string Describe(IReadOnlyList<ScreenFit.Screen> screens, int index)
        {
            NativeMethods.RECT own = screens[index].Area.Monitor;
            string size = own.Right - own.Left + " x " + (own.Bottom - own.Top);
            if (screens[index].IsMain) return "Main screen, " + size;

            NativeMethods.RECT main = (screens.FirstOrDefault(screen => screen.IsMain) ?? screens[0]).Area.Monitor;
            int across = (own.Left + own.Right - main.Left - main.Right) / 2;
            int down = (own.Top + own.Bottom - main.Top - main.Bottom) / 2;
            string where = Math.Abs(across) >= Math.Abs(down)
                ? across < 0 ? "on the left" : "on the right"
                : down < 0 ? "above" : "below";
            return "Screen " + (index + 1) + " " + where + ", " + size;
        }
    }
}
