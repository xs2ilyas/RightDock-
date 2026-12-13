using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RightDock.Modules
{
    public partial class ModulePopupWindow : Window
    {
        private readonly bool _expanded;
        private readonly Action _expand;
        private FrameworkElement _anchor;
        private bool _closing;

        internal ModulePopupWindow(string title, string subtitle, string iconKey, Brush iconBrush, bool expanded,
            Action expand = null)
        {
            InitializeComponent();

            _expanded = expanded;
            _expand = expand;
            Title = title ?? "RightDock";
            TitleText.Text = title ?? "RightDock";

            if (!string.IsNullOrWhiteSpace(subtitle))
            {
                SubtitleText.Text = subtitle;
                SubtitleText.Visibility = Visibility.Visible;
            }

            FrameworkElement icon = IconRepository.CreateIconElement(iconKey, 17, iconBrush);
            if (icon != null) IconHost.Content = icon;

            ExpandButton.Visibility = !expanded && expand != null ? Visibility.Visible : Visibility.Collapsed;

            if (expanded)
            {
                Width = 1010;
                Height = 700;
                SizeToContent = SizeToContent.Manual;
                ContentScroll.MaxHeight = double.PositiveInfinity;
                HeaderBar.Cursor = Cursors.SizeAll;
            }
            else
            {
                Width = 344;
                SizeToContent = SizeToContent.Height;
                MaxHeight = 680;
                ContentScroll.MaxHeight = 560;
            }

            Deactivated += OnDeactivated;
            PreviewKeyDown += OnPreviewKeyDown;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            _closing = true;
            base.OnClosing(e);
        }

        internal void SetContent(FrameworkElement content)
        {
            ContentView.Content = content;
        }

        internal void SetAnchor(FrameworkElement anchor)
        {
            _anchor = anchor;
        }

        internal void PlaceBeside(FrameworkElement anchor)
        {
            Rect work = SystemParameters.WorkArea;

            Point point = anchor.PointToScreen(new Point(0, 0));
            DpiScale dpi = VisualTreeHelper.GetDpi(anchor);
            double anchorX = point.X / dpi.DpiScaleX;
            double anchorY = point.Y / dpi.DpiScaleY;

            UpdateLayout();

            double height = ActualHeight > 0 ? ActualHeight : 240;
            double top = anchorY - 12;

            if (top + height > work.Bottom - 8) top = work.Bottom - height - 8;
            top = Math.Max(work.Top + 8, top);

            Left = Math.Max(work.Left + 8, anchorX - Width - 10);
            Top = top;
        }

        internal void PlaceNearCursor()
        {
            Rect work = SystemParameters.WorkArea;
            UpdateLayout();

            double width = ActualWidth > 0 ? ActualWidth : Width;
            double height = ActualHeight > 0 ? ActualHeight : 300;

            if (!NativeMethods.GetCursorPos(out NativeMethods.POINT cursor))
            {
                CenterOnWorkArea();
                return;
            }

            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            double cursorX = cursor.X / dpi.DpiScaleX;
            double cursorY = cursor.Y / dpi.DpiScaleY;

            double left = cursorX - width - 16;
            if (left < work.Left + 8)
            {
                left = cursorX + 16;
            }

            left = Math.Max(work.Left + 8, Math.Min(work.Right - width - 8, left));

            double top = cursorY - 40;
            if (top + height > work.Bottom - 8) top = work.Bottom - height - 8;
            top = Math.Max(work.Top + 8, top);

            Left = left;
            Top = top;
        }

        internal void CenterOnWorkArea()
        {
            Rect work = SystemParameters.WorkArea;
            Left = work.Left + (work.Width - Width) / 2;
            Top = work.Top + (work.Height - Height) / 2;
        }

        private void OnDeactivated(object sender, EventArgs e)
        {
            if (_expanded || _closing) return;
            if (OwnedWindows.Cast<Window>().Any(window => window.IsVisible)) return;

            // Clicking the dock button that opened this popup deactivates it first;
            // keep it alive so the click can toggle it closed instead of reopening.
            if (CursorOverAnchor())
            {
                return;
            }

            // Deactivation can arrive while the window is already closing, which would
            // make a nested Close() throw; defer and re-check the closing state.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_closing) Close();
            }));
        }

        private bool CursorOverAnchor()
        {
            if (_anchor == null || !_anchor.IsVisible) return false;

            try
            {
                if (!NativeMethods.GetCursorPos(out NativeMethods.POINT pt)) return false;

                Point topLeft = _anchor.PointToScreen(new Point(0, 0));
                Point bottomRight = _anchor.PointToScreen(new Point(_anchor.ActualWidth, _anchor.ActualHeight));

                return pt.X >= topLeft.X && pt.X <= bottomRight.X
                    && pt.Y >= topLeft.Y && pt.Y <= bottomRight.Y;
            }
            catch
            {
                return false;
            }
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Expand_Click(object sender, RoutedEventArgs e)
        {
            Action expand = _expand;
            Close();
            expand?.Invoke();
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!_expanded || e.ChangedButton != MouseButton.Left) return;
            if (e.OriginalSource is DependencyObject source && FindButton(source) != null) return;

            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // DragMove throws when the mouse button was already released.
            }
        }

        private static Button FindButton(DependencyObject element)
        {
            while (element != null && !(element is Window))
            {
                if (element is Button button) return button;
                element = element is Visual || element is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(element)
                    : LogicalTreeHelper.GetParent(element);
            }

            return null;
        }
    }
}
