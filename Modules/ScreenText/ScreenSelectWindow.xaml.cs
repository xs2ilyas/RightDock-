using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

namespace RightDock.Modules.ScreenText
{
    /// <summary>
    /// One frozen monitor to drag a box on. It shows a picture taken just before, so a playing
    /// video or a tooltip holds still while the box is drawn.
    /// </summary>
    public partial class ScreenSelectWindow : Window
    {
        private const double SmallestBox = 6;

        private readonly Drawing.Rectangle _bounds;
        private readonly Drawing.Bitmap _picture;
        private Point? _start;

        internal ScreenSelectWindow(Drawing.Rectangle bounds, Drawing.Bitmap picture)
        {
            InitializeComponent();
            ModuleAccent.QuickTools.ApplyTo(Resources);

            _bounds = bounds;
            _picture = picture;
            Shot.Source = ToSource(picture);

            SizeChanged += (_, __) => DrawShade(Rect.Empty);
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                Cancelled?.Invoke();
            };
        }

        /// <summary>The chosen part of the picture; the receiver owns the bitmap.</summary>
        internal event Action<Drawing.Bitmap> Selected;

        internal event Action Cancelled;

        /// <summary>Covers its monitor exactly, whatever the scaling of each one is.</summary>
        internal void Present()
        {
            SourceInitialized += (_, __) => Cover();
            Show();
            Cover();
        }

        /// <summary>
        /// Makes Esc work here at once. Windows only lets the program that was used last come to
        /// the front, and after Trace on the pill the app underneath may count as that one. A mouse
        /// message that moves nothing makes it this program again.
        /// </summary>
        internal void TakeKeyboard()
        {
            Activate();
            IntPtr handle = new WindowInteropHelper(this).Handle;
            if (NativeMethods.GetForegroundWindow() == handle) return;

            var nothing = new[] { new NativeMethods.INPUT { type = NativeMethods.INPUT_MOUSE } };
            NativeMethods.SendInput(1, nothing, System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.INPUT>());
            NativeMethods.SetForegroundWindow(handle);
            Activate();
        }

        private void Cover()
        {
            NativeMethods.SetWindowPos(new WindowInteropHelper(this).Handle, NativeMethods.HWND_TOPMOST,
                _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height, NativeMethods.SWP_NOACTIVATE);
        }

        private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _start = e.GetPosition(Root);
            Root.CaptureMouse();
            Tip.Visibility = Visibility.Collapsed;
        }

        private void Root_MouseMove(object sender, MouseEventArgs e)
        {
            if (_start.HasValue) DrawBox(Box(e.GetPosition(Root)));
        }

        private void Root_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_start.HasValue) return;

            Rect box = Box(e.GetPosition(Root));
            _start = null;
            Root.ReleaseMouseCapture();

            if (box.Width < SmallestBox || box.Height < SmallestBox)
            {
                // A click without dragging: show again what to do.
                DrawBox(Rect.Empty);
                Tip.Visibility = Visibility.Visible;
                return;
            }

            Selected?.Invoke(Cut(box));
        }

        private void Root_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            Cancelled?.Invoke();
        }

        private Rect Box(Point end)
        {
            var box = new Rect(_start.Value, end);
            box.Intersect(new Rect(0, 0, Root.ActualWidth, Root.ActualHeight));
            return box;
        }

        internal void DrawBox(Rect box)
        {
            DrawShade(box);
            Frame.Visibility = box.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
            if (box.IsEmpty) return;
            Frame.Margin = new Thickness(box.X - 2, box.Y - 2, 0, 0);
            Frame.Width = box.Width + 4;
            Frame.Height = box.Height + 4;
        }

        private void DrawShade(Rect box)
        {
            var shade = new GeometryGroup { FillRule = FillRule.EvenOdd };
            shade.Children.Add(new RectangleGeometry(new Rect(0, 0, Root.ActualWidth, Root.ActualHeight)));
            if (!box.IsEmpty) shade.Children.Add(new RectangleGeometry(box));
            shade.Freeze();
            Shade.Data = shade;
        }

        internal Drawing.Bitmap Cut(Rect box)
        {
            double scaleX = _picture.Width / Root.ActualWidth;
            double scaleY = _picture.Height / Root.ActualHeight;
            var part = Drawing.Rectangle.FromLTRB(
                (int)Math.Floor(box.Left * scaleX), (int)Math.Floor(box.Top * scaleY),
                (int)Math.Ceiling(box.Right * scaleX), (int)Math.Ceiling(box.Bottom * scaleY));
            part.Intersect(new Drawing.Rectangle(0, 0, _picture.Width, _picture.Height));
            return _picture.Clone(part, _picture.PixelFormat);
        }

        private static BitmapSource ToSource(Drawing.Bitmap picture)
        {
            Drawing.Imaging.BitmapData data = picture.LockBits(new Drawing.Rectangle(0, 0, picture.Width, picture.Height),
                Drawing.Imaging.ImageLockMode.ReadOnly, Drawing.Imaging.PixelFormat.Format32bppRgb);
            try
            {
                BitmapSource source = BitmapSource.Create(picture.Width, picture.Height, 96, 96, PixelFormats.Bgr32, null,
                    data.Scan0, data.Stride * picture.Height, data.Stride);
                source.Freeze();
                return source;
            }
            finally
            {
                picture.UnlockBits(data);
            }
        }
    }
}
