using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;

namespace RightDock.Services
{
    /// <summary>
    /// Small always-on-top status pill that shows typing progress without taking focus
    /// away from the target application.
    /// </summary>
    public partial class TypingStatusWindow : Window
    {
        private bool _paused;
        private bool _terminal;
        private bool _closing;

        internal event Action StopRequested;

        internal event Action PauseRequested;

        internal event Action ResumeRequested;

        public TypingStatusWindow()
        {
            InitializeComponent();
            SourceInitialized += (_, __) => ApplyNoActivateStyle();
        }

        internal bool IsPaused => _paused;

        internal void Update(TypingProgress progress)
        {
            if (progress == null) return;

            StatusText.Text = progress.Message ?? string.Empty;
            CountText.Text = progress.Total > 0
                ? progress.Sent + " / " + progress.Total
                : string.Empty;

            Progress.Maximum = Math.Max(1, progress.Total);
            Progress.Value = Math.Max(0, Math.Min(progress.Sent, Progress.Maximum));

            bool running = progress.State == TypingState.Countdown
                || progress.State == TypingState.Typing
                || progress.State == TypingState.Paused;

            _paused = progress.State == TypingState.Paused;
            _terminal = !running;

            PauseButton.IsEnabled = running;
            PauseButton.Content = _paused ? "Resume" : "Pause";
            AutomationProperties.SetName(PauseButton, _paused ? "Resume typing" : "Pause typing");

            StopButton.IsEnabled = true;
            StopButton.Content = _terminal ? "Close" : "Stop";
            AutomationProperties.SetName(StopButton, _terminal ? "Close typing status" : "Stop typing");
        }

        internal void ShowPill()
        {
            if (_closing) return;

            Rect area = SystemParameters.WorkArea;
            Left = area.Left + Math.Max(0, (area.Width - Width) / 2);
            Top = area.Bottom - 160;

            if (!IsVisible)
            {
                Show();
            }

            // SizeToContent has now measured the pill; pin it just above the taskbar.
            UpdateLayout();
            Top = area.Bottom - ActualHeight - 28;
        }

        internal void HidePill()
        {
            if (IsVisible)
            {
                Hide();
            }
        }

        internal void ClosePill()
        {
            if (_closing) return;
            _closing = true;

            try
            {
                Close();
            }
            catch (Exception ex)
            {
                Log.Error("Could not close the typing status window.", ex);
            }
        }

        private void ApplyNoActivateStyle()
        {
            try
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                if (handle == IntPtr.Zero) return;

                long style = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE).ToInt64();
                style |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
                NativeMethods.SetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE, new IntPtr(style));
            }
            catch (Exception ex)
            {
                Log.Error("Could not apply the typing status window styles.", ex);
            }
        }

        private void Pause_Click(object sender, RoutedEventArgs e)
        {
            if (_paused)
            {
                ResumeRequested?.Invoke();
            }
            else
            {
                PauseRequested?.Invoke();
            }
        }

        private void Stop_Click(object sender, RoutedEventArgs e)
        {
            if (_terminal)
            {
                ClosePill();
                return;
            }

            StopRequested?.Invoke();
        }
    }
}
