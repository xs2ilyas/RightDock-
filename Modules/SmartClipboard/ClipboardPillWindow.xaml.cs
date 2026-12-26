using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using RightDock.Data;
using RightDock.Services;

namespace RightDock.Modules.SmartClipboard
{
    /// <summary>
    /// The clipboard pill at the bottom of the main screen. It rests as a small empty pill, opens
    /// into a card with the last copied text, and turns into a progress bar while typing. It never
    /// takes the keyboard, so the app being worked in stays the one that receives the typing, and
    /// it stays above every other window, full-screen ones included.
    /// </summary>
    public partial class ClipboardPillWindow : Window
    {
        private enum Mode
        {
            Resting,
            Card,
            Typing,
        }

        private const double RestWidth = 54;
        private const double RestHeight = 12;
        private const double BarWidth = 330;
        private const double BarHeight = 46;

        private readonly SmartClipboardModule _module;
        private readonly DispatcherTimer _watch;
        private readonly DispatcherTimer _notice;

        private Mode _mode = Mode.Resting;
        private ClipboardEntry _clip;
        private ScreenFit.Area _area;
        private bool _paused;
        private bool _closed;
        private int _ticks;

        internal ClipboardPillWindow(SmartClipboardModule module)
        {
            InitializeComponent();
            Paint();

            _module = module;
            _module.Changed += OnClipboardChanged;
            ModuleAccent.Changed += Paint;

            // Nothing tells a window without focus that the person clicked elsewhere, or that
            // another window now covers it, so a light timer looks.
            _watch = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(90) };
            _watch.Tick += OnWatch;

            _notice = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1100) };
            _notice.Tick += (_, __) =>
            {
                _notice.Stop();
                if (_mode == Mode.Card) Rest();
            };

            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            Closed += (_, __) =>
            {
                _closed = true;
                _watch.Stop();
                _notice.Stop();
                _module.Changed -= OnClipboardChanged;
                ModuleAccent.Changed -= Paint;
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            };
        }

        private void Paint()
        {
            ModuleAccent.Clipboard.ApplyTo(Resources);
        }

        internal void Present()
        {
            SourceInitialized += (_, __) => ScreenFit.MakeNoActivate(this);
            PlaceAtBottom();
            _watch.Start();
        }

        /// <summary>Shrinks back to the small empty pill.</summary>
        internal void Rest()
        {
            if (_closed || _mode == Mode.Resting) return;
            _notice.Stop();
            _clip = null;
            SetMode(Mode.Resting, RestWidth, RestHeight);
            _module.OnPillRested();
        }

        internal void ShowTyping(TypingProgress progress)
        {
            if (_closed || progress == null) return;
            if (_mode != Mode.Typing)
            {
                _notice.Stop();
                TypingFill.Width = 0;
                TypingLine.Width = 0;
                SetMode(Mode.Typing, BarWidth, BarHeight);
            }

            bool running = progress.State == TypingState.Countdown
                || progress.State == TypingState.Typing
                || progress.State == TypingState.Paused;
            _paused = progress.State == TypingState.Paused;

            double part = progress.State == TypingState.Completed ? 1
                : progress.Total > 0 ? Math.Min(1, (double)progress.Sent / progress.Total)
                : 0;
            TypingFill.Width = part * TypingPane.Width;
            TypingLine.Width = part * (TypingPane.Width - 42);
            TypingPercent.Text = progress.Total > 0 && (running || part >= 1)
                ? (int)Math.Floor(part * 100) + "%"
                : string.Empty;
            TypingText.Text = StatusText(progress);
            TypingText.ToolTip = running ? null : TypingText.Text;

            TypingButtons.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            PauseButton.Visibility = progress.State == TypingState.Countdown ? Visibility.Collapsed : Visibility.Visible;
            PauseGlyph.Text = _paused ? "\uE768" : "\uE769";
            PauseButton.ToolTip = _paused ? "Resume" : "Pause";
            AutomationProperties.SetName(PauseButton, _paused ? "Resume typing" : "Pause typing");
        }

        private static string StatusText(TypingProgress progress)
        {
            switch (progress.State)
            {
                case TypingState.Typing: return "Typing" + TimeLeft(progress.RemainingMs);
                case TypingState.Completed: return "Done typing";
                default: return (progress.Message ?? string.Empty).TrimEnd('.');
            }
        }

        private static string TimeLeft(int milliseconds)
        {
            int seconds = (int)Math.Ceiling(milliseconds / 1000.0);
            if (seconds <= 0) return string.Empty;
            return seconds < 60
                ? ", " + seconds + " s left"
                : ", " + seconds / 60 + " min " + (seconds % 60).ToString("00") + " s left";
        }

        // ---- Card --------------------------------------------------------------------------

        internal void OpenCard()
        {
            _clip = _module.LastCopied();
            bool has = !string.IsNullOrEmpty(_clip?.Content);

            ClipText.Text = has
                ? SmartClipboardModule.Preview(_clip.Content, 230)
                : "Nothing copied yet. Copy some text and it shows up here.";
            SetMeta(has ? ClipDetails(_clip) : string.Empty, false);
            TypeButton.IsEnabled = has;
            TypeButton.ToolTip = "Type it where your cursor is"
                + (_module.Config.HotkeyEnabled ? " (" + _module.HotkeyLabel + ")" : string.Empty);
            CopyButton.IsEnabled = has;

            // Collapsed content has no size to measure.
            CardPane.Visibility = Visibility.Visible;
            CardPane.Measure(new Size(CardPane.Width, double.PositiveInfinity));
            SetMode(Mode.Card, CardPane.Width + 2, CardPane.DesiredSize.Height + 2);
        }

        private static string ClipDetails(ClipboardEntry clip)
        {
            string size = clip.Content.Length + (clip.Content.Length == 1 ? " character" : " characters");
            return clip.CreatedUtc == default
                ? size
                : ModuleUtil.FormatHistoryTime(clip.CreatedUtc) + ", " + size;
        }

        private void SetMeta(string text, bool error)
        {
            ClipMeta.Text = text;
            ClipMeta.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            ClipMeta.Foreground = error ? Palette.Danger : Palette.TextMuted;
        }

        private void OnClipboardChanged()
        {
            // Text copied while the card is open replaces what it shows.
            if (_mode == Mode.Card && !_notice.IsEnabled) OpenCard();
        }

        private void Rest_Click(object sender, RoutedEventArgs e)
        {
            if (_mode == Mode.Resting) OpenCard();
        }

        private void Type_Click(object sender, RoutedEventArgs e)
        {
            if (!_module.TryStartTyping(_clip?.Content, out string error)) SetMeta(error, true);
        }

        private void Copy_Click(object sender, RoutedEventArgs e)
        {
            Report(_module.CopyText(_clip?.Content, out string error), "Copied. Paste it anywhere.", error);
        }

        private void Trace_Click(object sender, RoutedEventArgs e)
        {
            _module.TraceScreen();
        }

        /// <summary>Says how it went; after a success the card closes by itself.</summary>
        private void Report(bool success, string done, string error)
        {
            SetMeta(success ? done : error, !success);
            if (success) ClipMeta.Foreground = Palette.TextSecondary;

            _notice.Stop();
            if (success) _notice.Start();
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Rest();
        }

        private void Pause_Click(object sender, RoutedEventArgs e)
        {
            if (_paused) _module.ResumeTyping();
            else _module.PauseTyping();
        }

        private void Stop_Click(object sender, RoutedEventArgs e)
        {
            _module.StopTyping();
        }

        private void OpenClipboard_Click(object sender, RoutedEventArgs e)
        {
            _module.OpenManager();
        }

        private void TurnOff_Click(object sender, RoutedEventArgs e)
        {
            _module.TurnOffPill();
        }

        // ---- Shape -------------------------------------------------------------------------

        private void SetMode(Mode mode, double width, double height)
        {
            _mode = mode;
            CardPane.Visibility = mode == Mode.Card ? Visibility.Visible : Visibility.Collapsed;
            TypingPane.Visibility = mode == Mode.Typing ? Visibility.Visible : Visibility.Collapsed;
            RestButton.Visibility = mode == Mode.Resting ? Visibility.Visible : Visibility.Collapsed;
            Shell.BorderBrush = ModuleUtil.Brush(mode == Mode.Resting ? "#73FFFFFF" : "#2EFFFFFF");
            Morph(width, height, mode == Mode.Card ? 18 : height / 2);
        }

        private void Morph(double width, double height, double radius)
        {
            Shell.CornerRadius = new CornerRadius(radius);
            if (!SystemParameters.ClientAreaAnimation || !IsVisible)
            {
                Shell.BeginAnimation(WidthProperty, null);
                Shell.BeginAnimation(HeightProperty, null);
                Shell.Width = width;
                Shell.Height = height;
                return;
            }

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var time = TimeSpan.FromMilliseconds(190);
            Shell.BeginAnimation(WidthProperty, new DoubleAnimation(width, time) { EasingFunction = ease });
            Shell.BeginAnimation(HeightProperty, new DoubleAnimation(height, time) { EasingFunction = ease });
        }

        private void Rest_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (_mode == Mode.Resting) Morph(RestWidth + 14, RestHeight + 4, (RestHeight + 4) / 2);
        }

        private void Rest_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (_mode == Mode.Resting) Morph(RestWidth, RestHeight, RestHeight / 2);
        }

        // ---- Place -------------------------------------------------------------------------

        private void PlaceAtBottom()
        {
            _area = ScreenFit.Primary();
            ScreenFit.Place(this, _area, () =>
                ScreenFit.MoveTo(this, _area, (_area.Width - ActualWidth) / 2, _area.Height - ActualHeight));
        }

        private void OnDisplayChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_closed && IsVisible) PlaceAtBottom();
            }));
        }

        private void OnWatch(object sender, EventArgs e)
        {
            if (_mode == Mode.Card && ClickedElsewhere())
            {
                Rest();
                return;
            }

            _ticks++;
            if (_ticks % 3 == 0) ScreenFit.KeepOnTop(this, Shell);

            // Once a second: follow the taskbar and the scaling.
            if (_ticks % 11 == 0 && _mode == Mode.Resting && !ScreenFit.Primary().SameAs(_area)) PlaceAtBottom();
        }

        private bool ClickedElsewhere()
        {
            bool down = NativeMethods.GetAsyncKeyState(NativeMethods.VK_LBUTTON) < 0
                || NativeMethods.GetAsyncKeyState(NativeMethods.VK_RBUTTON) < 0;
            if (!down || !NativeMethods.GetCursorPos(out NativeMethods.POINT cursor)) return false;

            Point topLeft = Shell.PointToScreen(new Point(0, 0));
            Point bottomRight = Shell.PointToScreen(new Point(Shell.ActualWidth, Shell.ActualHeight));
            return cursor.X < topLeft.X || cursor.X > bottomRight.X
                || cursor.Y < topLeft.Y || cursor.Y > bottomRight.Y;
        }
    }
}
