using System;
using System.Windows;
using System.Windows.Media;

namespace RightDock.Modules.Focus
{
    /// <summary>
    /// Draws a time such as "25:00" as a slanted seven-segment display, like an old digital
    /// watch: lit segments in <see cref="Foreground"/>, unlit ones as a faint ghost.
    /// Only digits, ':' and spaces are drawn; nothing needs a font file.
    /// </summary>
    public sealed class SegmentClock : FrameworkElement
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
            nameof(Text), typeof(string), typeof(SegmentClock),
            new FrameworkPropertyMetadata("00:00",
                FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(
            nameof(Foreground), typeof(Brush), typeof(SegmentClock),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty DigitHeightProperty = DependencyProperty.Register(
            nameof(DigitHeight), typeof(double), typeof(SegmentClock),
            new FrameworkPropertyMetadata(40.0,
                FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty GhostOpacityProperty = DependencyProperty.Register(
            nameof(GhostOpacity), typeof(double), typeof(SegmentClock),
            new FrameworkPropertyMetadata(0.09, FrameworkPropertyMetadataOptions.AffectsRender));

        // Segment order: a (top), b (top right), c (bottom right), d (bottom), e (bottom left),
        // f (top left), g (middle).
        private static readonly bool[][] Digits =
        {
            new[] { true, true, true, true, true, true, false },     // 0
            new[] { false, true, true, false, false, false, false }, // 1
            new[] { true, true, false, true, true, false, true },    // 2
            new[] { true, true, true, true, false, false, true },    // 3
            new[] { false, true, true, false, false, true, true },   // 4
            new[] { true, false, true, true, false, true, true },    // 5
            new[] { true, false, true, true, true, true, true },     // 6
            new[] { true, true, true, false, false, false, false },  // 7
            new[] { true, true, true, true, true, true, true },      // 8
            new[] { true, true, true, true, false, true, true },     // 9
        };

        private const double DigitWidthRatio = 0.56;
        private const double ColonWidthRatio = 0.26;
        private const double SpaceWidthRatio = 0.3;
        private const double GapRatio = 0.13;
        private const double ThicknessRatio = 0.13;
        private const double Slant = 0.1;

        public string Text
        {
            get => (string)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        public Brush Foreground
        {
            get => (Brush)GetValue(ForegroundProperty);
            set => SetValue(ForegroundProperty, value);
        }

        public double DigitHeight
        {
            get => (double)GetValue(DigitHeightProperty);
            set => SetValue(DigitHeightProperty, value);
        }

        public double GhostOpacity
        {
            get => (double)GetValue(GhostOpacityProperty);
            set => SetValue(GhostOpacityProperty, value);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double height = DigitHeight;
            return new Size(TextWidth(height) + Slant * height, height);
        }

        protected override void OnRender(DrawingContext dc)
        {
            string text = Text ?? string.Empty;
            double h = DigitHeight;
            if (h <= 0 || text.Length == 0) return;

            Brush lit = Foreground ?? Brushes.White;
            Brush ghost = lit.CloneCurrentValue();
            ghost.Opacity = Math.Max(0, Math.Min(1, GhostOpacity)) * lit.Opacity;
            ghost.Freeze();

            // Lean the digits to the right like a watch face: x' = x + Slant * (h - y).
            dc.PushTransform(new MatrixTransform(1, 0, -Slant, 1, Slant * h, 0));

            double x = 0;
            double gap = GapRatio * h;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (i > 0) x += gap;

                if (c >= '0' && c <= '9')
                {
                    DrawDigit(dc, Digits[c - '0'], x, h, lit, ghost);
                    x += DigitWidthRatio * h;
                }
                else if (c == ':')
                {
                    DrawColon(dc, x, h, lit);
                    x += ColonWidthRatio * h;
                }
                else
                {
                    x += SpaceWidthRatio * h;
                }
            }

            dc.Pop();
        }

        private double TextWidth(double h)
        {
            string text = Text ?? string.Empty;
            double width = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (i > 0) width += GapRatio * h;
                if (c >= '0' && c <= '9') width += DigitWidthRatio * h;
                else if (c == ':') width += ColonWidthRatio * h;
                else width += SpaceWidthRatio * h;
            }

            return width;
        }

        private static void DrawDigit(DrawingContext dc, bool[] on, double x, double h, Brush lit, Brush ghost)
        {
            double w = DigitWidthRatio * h;
            double t = ThicknessRatio * h;
            double half = t / 2;
            double join = t * 0.18;

            double left = x + half;
            double right = x + w - half;
            double top = half;
            double middle = h / 2;
            double bottom = h - half;

            Geometry[] segments =
            {
                Horizontal(left + join, right - join, top, t),       // a
                Vertical(right, top + join, middle - join, t),       // b
                Vertical(right, middle + join, bottom - join, t),    // c
                Horizontal(left + join, right - join, bottom, t),    // d
                Vertical(left, middle + join, bottom - join, t),     // e
                Vertical(left, top + join, middle - join, t),        // f
                Horizontal(left + join, right - join, middle, t),    // g
            };

            for (int i = 0; i < segments.Length; i++)
            {
                dc.DrawGeometry(on[i] ? lit : ghost, null, segments[i]);
            }
        }

        private static void DrawColon(DrawingContext dc, double x, double h, Brush lit)
        {
            double w = ColonWidthRatio * h;
            double dot = ThicknessRatio * h * 1.05;
            double cx = x + w / 2;
            foreach (double cy in new[] { h * 0.31, h * 0.69 })
            {
                dc.DrawRoundedRectangle(lit, null,
                    new Rect(cx - dot / 2, cy - dot / 2, dot, dot), dot * 0.18, dot * 0.18);
            }
        }

        private static Geometry Horizontal(double x0, double x1, double y, double t)
        {
            double half = t / 2;
            return Polygon(
                new Point(x0, y),
                new Point(x0 + half, y - half),
                new Point(x1 - half, y - half),
                new Point(x1, y),
                new Point(x1 - half, y + half),
                new Point(x0 + half, y + half));
        }

        private static Geometry Vertical(double x, double y0, double y1, double t)
        {
            double half = t / 2;
            return Polygon(
                new Point(x, y0),
                new Point(x + half, y0 + half),
                new Point(x + half, y1 - half),
                new Point(x, y1),
                new Point(x - half, y1 - half),
                new Point(x - half, y0 + half));
        }

        private static Geometry Polygon(params Point[] points)
        {
            var geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(points[0], true, true);
                for (int i = 1; i < points.Length; i++)
                {
                    context.LineTo(points[i], true, false);
                }
            }

            geometry.Freeze();
            return geometry;
        }
    }
}
