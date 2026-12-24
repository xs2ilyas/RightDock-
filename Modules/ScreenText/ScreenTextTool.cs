using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using RightDock.Modules.SmartClipboard;
using RightDock.Services;
using Drawing = System.Drawing;

namespace RightDock.Modules.ScreenText
{
    /// <summary>
    /// Copy text from the screen: freezes every monitor, lets the person drag a box, reads the
    /// text in it and hands it to the clipboard and the pill.
    /// </summary>
    internal sealed class ScreenTextTool : IDisposable
    {
        private readonly Func<string, IProductivityModule> _find;
        private readonly NotificationService _notifications;
        private readonly List<ScreenSelectWindow> _windows = new List<ScreenSelectWindow>();
        private readonly List<Drawing.Bitmap> _pictures = new List<Drawing.Bitmap>();
        private SmartClipboardModule _clipboard;

        internal ScreenTextTool(Func<string, IProductivityModule> find, NotificationService notifications)
        {
            _find = find;
            _notifications = notifications;
        }

        /// <summary>True from the request until the box is drawn or cancelled.</summary>
        internal bool IsOpen { get; private set; }

        internal async void Start()
        {
            if (IsOpen) return;

            if (!ScreenTextReader.IsAvailable)
            {
                _notifications?.Show("No text reader in Windows",
                    "Add your language under Windows Settings, Time & language, Language & region. Its text reader comes with it.");
                return;
            }

            IsOpen = true;
            try
            {
                _clipboard = _find?.Invoke("smart-clipboard") as SmartClipboardModule;
                _clipboard?.SetPillHidden(true);

                // The panel or menu this was started from needs a moment to leave the screen.
                await Task.Delay(200);
                foreach (System.Windows.Forms.Screen screen in System.Windows.Forms.Screen.AllScreens) Open(screen.Bounds);

                ScreenSelectWindow under = _windows.FirstOrDefault(window => window.IsMouseOver) ?? _windows.FirstOrDefault();
                under?.TakeKeyboard();
            }
            catch (Exception ex)
            {
                Log.Error("Could not take a picture of the screen.", ex);
                Close();
                _notifications?.Show("Could not read the screen", "Windows did not allow a picture of it. Try again.");
            }
        }

        public void Dispose()
        {
            Close();
        }

        private void Open(Drawing.Rectangle bounds)
        {
            var picture = new Drawing.Bitmap(bounds.Width, bounds.Height, Drawing.Imaging.PixelFormat.Format32bppRgb);
            _pictures.Add(picture);
            using (Drawing.Graphics graphics = Drawing.Graphics.FromImage(picture))
            {
                graphics.CopyFromScreen(bounds.Location, Drawing.Point.Empty, bounds.Size);
            }

            var window = new ScreenSelectWindow(bounds, picture);
            window.Selected += OnSelected;
            window.Cancelled += Close;
            window.Deactivated += (_, __) => window.Dispatcher.BeginInvoke(new Action(() =>
            {
                // Switching to another app would leave the frozen picture in the way.
                if (IsOpen && _windows.All(item => !item.IsActive)) Close();
            }));
            _windows.Add(window);
            window.Present();
        }

        private void Close()
        {
            IsOpen = false;
            foreach (ScreenSelectWindow window in _windows.ToList()) window.Close();
            _windows.Clear();
            foreach (Drawing.Bitmap picture in _pictures) picture.Dispose();
            _pictures.Clear();
            _clipboard?.SetPillHidden(false);
        }

        private async void OnSelected(Drawing.Bitmap part)
        {
            Close();

            string text;
            try
            {
                using (part) text = await ScreenTextReader.ReadAsync(part);
            }
            catch (Exception ex)
            {
                Log.Error("Could not read text from the screen.", ex);
                _notifications?.Show("Could not read the text", "The Windows text reader failed. Try again.");
                return;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                _notifications?.Show("No text found", "Drag a slightly larger box around the text, or zoom in first.");
                return;
            }

            Log.Info("Text read from the screen: " + text.Length + " characters.");
            if (_clipboard != null && _clipboard.IsActive)
            {
                _clipboard.TakeScreenText(text);
                return;
            }

            try
            {
                Clipboard.SetText(text);
                _notifications?.Show("Text copied", SmartClipboardModule.Preview(text, 140));
            }
            catch (ExternalException)
            {
                _notifications?.Show("The clipboard is busy", "Another app is using it. Try again.");
            }
        }
    }
}
