using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;

namespace RightDock.Services
{
    /// <summary>
    /// Listens for WM_CLIPBOARDUPDATE through a hidden window. Text is read with
    /// short retries because other applications may briefly lock the clipboard.
    /// Clipboard contents are never logged.
    /// </summary>
    internal sealed class ClipboardMonitorService : IDisposable
    {
        private HwndSource _source;
        private bool _disposed;
        private DateTime _suppressUntilUtc = DateTime.MinValue;

        internal event Action<string> TextCaptured;

        internal bool IsRunning => _source != null;

        internal void SuppressNextCapture(TimeSpan window)
        {
            DateTime until = DateTime.UtcNow.Add(window);
            if (until > _suppressUntilUtc) _suppressUntilUtc = until;
        }

        internal void Start()
        {
            if (_disposed || _source != null) return;

            try
            {
                _source = new HwndSource(0, 0, 0, 0, 0, "RightDockClipboardListener", IntPtr.Zero);
                _source.AddHook(WndProc);

                if (!NativeMethods.AddClipboardFormatListener(_source.Handle))
                {
                    Log.Error("Could not register the clipboard format listener.");
                    DisposeSource();
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not start clipboard monitoring.", ex);
                DisposeSource();
            }
        }

        internal void Stop()
        {
            DisposeSource();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            DisposeSource();
        }

        private void DisposeSource()
        {
            HwndSource source = _source;
            _source = null;
            if (source == null) return;

            try
            {
                NativeMethods.RemoveClipboardFormatListener(source.Handle);
            }
            catch (Exception ex)
            {
                Log.Error("Could not release the clipboard format listener.", ex);
            }

            try
            {
                source.RemoveHook(WndProc);
                source.Dispose();
            }
            catch (Exception ex)
            {
                Log.Error("Could not dispose the clipboard listener window.", ex);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_CLIPBOARDUPDATE)
            {
                handled = true;
                TryCapture();
            }

            return IntPtr.Zero;
        }

        private void TryCapture()
        {
            if (DateTime.UtcNow < _suppressUntilUtc) return;
            if (ClipboardPrivacy.IsCurrentPrivate()) return;

            string text = ReadText();
            if (string.IsNullOrWhiteSpace(text)) return;

            try
            {
                TextCaptured?.Invoke(text);
            }
            catch (Exception ex)
            {
                Log.Error("A clipboard capture handler failed.", ex);
            }
        }

        private static string ReadText()
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    return Clipboard.ContainsText() ? Clipboard.GetText() : null;
                }
                catch (ExternalException)
                {
                    Thread.Sleep(40);
                }
                catch (Exception ex)
                {
                    Log.Error("Could not read text from the clipboard.", ex);
                    return null;
                }
            }

            return null;
        }
    }
}
