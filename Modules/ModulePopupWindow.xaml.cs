using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using RightDock.Services;

namespace RightDock.Modules
{
    public partial class ModulePopupWindow : Window
    {
        private const double CompactWidth = 364;
        private const double DockGap = 4;

        // The smallest size the full views are laid out for; smaller screens shrink the panel.
        private const double FullMinWidth = 900;
        private const double FullMinHeight = 520;

        private readonly bool _expanded;
        private readonly Action _expand;
        private readonly string _description;
        private readonly ModuleAccent _accent;
        private readonly string _iconKey;
        private FrameworkElement _anchor;
        private IPanelHeadline _headline;
        private Action _place;
        private bool _closing;

        internal ModulePopupWindow(string title, string description, string iconKey, ModuleAccent accent, bool expanded,
            Action expand = null)
        {
            InitializeComponent();

            _accent = accent ?? ModuleAccent.Focus;
            _iconKey = iconKey;
            _expanded = expanded;
            _expand = expand;
            _description = description;
            Title = title ?? "RightDock";
            TitleText.Text = title ?? "RightDock";

            Paint();
            ModuleAccent.Changed += Paint;
            Mark.Margin = expanded ? new Thickness(0, 0, 70, -62) : new Thickness(0, 0, -20, -44);

            ExpandButton.Visibility = !expanded && expand != null ? Visibility.Visible : Visibility.Collapsed;

            if (expanded)
            {
                SizeToContent = SizeToContent.Manual;
                HeaderBar.Cursor = Cursors.SizeAll;
                HeadlineText.FontSize = 29;
                HeaderContent.Margin = new Thickness(22, 14, 14, 18);
                ContentScroll.Margin = new Thickness(22, 18, 22, 20);
                ContentScroll.Padding = new Thickness(0);

                // Full views scroll their own columns, so they get the exact height of the window.
                ContentScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            }
            else
            {
                Width = CompactWidth;
                SizeToContent = SizeToContent.Height;
            }

            UpdateHeadline();
            FitTo(DockPlace.Area());

            Deactivated += OnDeactivated;
            PreviewKeyDown += OnPreviewKeyDown;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        }

        private void Paint()
        {
            _accent.ApplyTo(Resources);

            FrameworkElement icon = IconRepository.CreateIconElement(_iconKey, 16, _accent.Ink);
            if (icon != null) IconHost.Content = icon;

            double markSize = _expanded ? 176 : 128;
            FrameworkElement mark = IconRepository.CreateIconElement(_iconKey, markSize, _accent.Ink);
            if (mark is Shape shape) shape.StrokeThickness = markSize / 13;
            Mark.Content = mark;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            _closing = true;
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            ModuleAccent.Changed -= Paint;
            if (_headline != null) _headline.HeadlineChanged -= UpdateHeadline;
            base.OnClosed(e);
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            Dispatcher.BeginInvoke(new Action(Refit));
        }

        internal void SetContent(FrameworkElement content)
        {
            ContentView.Content = content;

            _headline = content as IPanelHeadline;
            if (_headline != null) _headline.HeadlineChanged += UpdateHeadline;
            UpdateHeadline();
        }

        internal void SetAnchor(FrameworkElement anchor)
        {
            _anchor = anchor;
        }

        private void UpdateHeadline()
        {
            string headline = _headline?.Headline;
            string detail = _headline == null ? _description : _headline.HeadlineDetail;

            HeadlineText.Text = headline ?? string.Empty;
            HeadlineText.Visibility = string.IsNullOrWhiteSpace(headline) ? Visibility.Collapsed : Visibility.Visible;
            SubtitleText.Text = detail ?? string.Empty;
            SubtitleText.Visibility = string.IsNullOrWhiteSpace(detail) ? Visibility.Collapsed : Visibility.Visible;
        }

        // ---- Size and place ----------------------------------------------------------------

        /// <summary>Sizes the panel for the screen it opens on, whatever its resolution and scaling.</summary>
        internal void FitTo(ScreenFit.Area area)
        {
            FitTo(area.Width, area.Height);
        }

        internal void FitTo(double workWidth, double workHeight)
        {
            if (_expanded)
            {
                Size size = ScreenFit.FullPanelSize(workWidth, workHeight);
                Width = size.Width;
                Height = size.Height;
                SetFit(ScreenFit.ShrinkToFit(FullMinWidth, FullMinHeight, size.Width, size.Height));
                return;
            }

            SetFit(ScreenFit.ShrinkToFit(CompactWidth, 420, workWidth - 8, workHeight - 8));
            Width = CompactWidth * Fit.ScaleX;
            MaxHeight = Math.Max(240, workHeight - 8);
        }

        private void SetFit(double factor)
        {
            Fit.ScaleX = factor;
            Fit.ScaleY = factor;
        }

        internal void PlaceBeside(FrameworkElement anchor)
        {
            _place = () =>
            {
                ScreenFit.Area area = anchor.IsVisible ? ScreenFit.For(GetWindow(anchor)) : DockPlace.Area();
                FitTo(area);
                UpdateLayout();

                double left = DockPlace.OnLeft ? DockGap : area.Width - ActualWidth - DockGap;
                double top = 8;
                if (PresentationSource.FromVisual(anchor) != null)
                {
                    Point point = anchor.PointToScreen(new Point(DockPlace.OnLeft ? anchor.ActualWidth : 0, 0));
                    double edge = (point.X - area.Work.Left) / area.Scale;
                    left = DockPlace.OnLeft ? edge + DockGap : edge - ActualWidth - DockGap;
                    top = (point.Y - area.Work.Top) / area.Scale - 14;
                }

                ScreenFit.MoveTo(this, area, left, top);
            };
            _place();
            PlayOpening(DockPlace.OnLeft ? -12 : 12);
        }

        internal void PlaceNearCursor()
        {
            _place = null;
            ScreenFit.Area area = ScreenFit.AtCursor();
            FitTo(area);
            UpdateLayout();

            if (!NativeMethods.GetCursorPos(out NativeMethods.POINT cursor))
            {
                ScreenFit.Center(this, area);
            }
            else
            {
                double cursorX = (cursor.X - area.Work.Left) / area.Scale;
                double cursorY = (cursor.Y - area.Work.Top) / area.Scale;
                double left = cursorX - ActualWidth - 8;
                if (left < 0) left = cursorX + 8;
                ScreenFit.MoveTo(this, area, left, cursorY - 40);
            }

            PlayOpening(0);
        }

        internal void CenterOnWorkArea()
        {
            _place = () =>
            {
                ScreenFit.Area area = IsLoaded && _expanded ? ScreenFit.For(this) : DockPlace.Area();
                FitTo(area);
                UpdateLayout();
                ScreenFit.Center(this, area);
            };

            ScreenFit.Area start = DockPlace.Area();
            FitTo(start);
            UpdateLayout();
            ScreenFit.Center(this, start);
            PlayOpening(0);
        }

        /// <summary>The panel slides out from the dock; skipped when Windows animations are off.</summary>
        private void PlayOpening(double distance)
        {
            if (!SystemParameters.ClientAreaAnimation) return;

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Slide.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(distance, 0, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)));
        }

        private void OnDisplayChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(Refit));
        }

        private void Refit()
        {
            if (_closing || !IsVisible) return;

            try
            {
                if (_place != null) _place();
                else FitTo(ScreenFit.For(this));
            }
            catch (InvalidOperationException ex)
            {
                Log.Error("Could not refit a module panel after a display change.", ex);
            }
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
                FillInCard filling = FillInCard.WithKeyboard();
                if (filling != null) filling.Cancel();
                else Close();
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
