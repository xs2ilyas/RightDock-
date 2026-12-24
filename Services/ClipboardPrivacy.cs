using System;
using System.IO;
using System.Threading;
using System.Windows;

namespace RightDock.Services
{
    /// <summary>
    /// Password managers (and Windows itself) mark a copied password as private with extra
    /// clipboard formats. Anything marked that way must never reach the history or the pill.
    /// </summary>
    internal static class ClipboardPrivacy
    {
        /// <summary>Its presence alone asks clipboard tools to look away; the content does not matter.</summary>
        internal static readonly string[] PrivateMarkers =
        {
            "ExcludeClipboardContentFromMonitorProcessing",
            "Clipboard Viewer Ignore",
        };

        /// <summary>A number: 0 keeps the copy out of clipboard histories, 1 allows it.</summary>
        internal const string HistoryFlag = "CanIncludeInClipboardHistory";

        internal static bool IsPrivate(Func<string, bool> has, Func<string, object> read)
        {
            foreach (string marker in PrivateMarkers)
            {
                if (has(marker)) return true;
            }

            return has(HistoryFlag) && IsZero(read(HistoryFlag));
        }

        /// <summary>
        /// Checks what is on the clipboard now. When the marks cannot be read, the copy counts
        /// as private: missing one entry in the history is better than keeping a password.
        /// </summary>
        internal static bool IsCurrentPrivate()
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    IDataObject data = Clipboard.GetDataObject();
                    if (data == null) return false;
                    return IsPrivate(format => data.GetDataPresent(format, false), format => data.GetData(format, false));
                }
                catch (System.Runtime.InteropServices.ExternalException)
                {
                    Thread.Sleep(40);
                }
                catch (Exception ex)
                {
                    Log.Error("Could not check whether the clipboard is private.", ex);
                    return true;
                }
            }

            return true;
        }

        private static bool IsZero(object value)
        {
            switch (value)
            {
                case MemoryStream stream:
                    return IsZero(stream.ToArray());
                case byte[] bytes:
                    // A DWORD in memory order; some apps write fewer bytes.
                    return Array.TrueForAll(bytes, part => part == 0);
                case int number:
                    return number == 0;
                case bool allowed:
                    return !allowed;
                default:
                    // The mark is there but not readable: assume the careful answer.
                    return true;
            }
        }
    }
}
