using System;
using System.Windows;
using System.Windows.Media;

namespace RightDock.Modules.Focus
{
    /// <summary>
    /// A circular progress ring: a muted track with an arc that starts at 12 o'clock and runs
    /// clockwise. Value is 0..1; animating Value gives a smooth sweep between timer ticks.
    /// </summary>
    public sealed class ProgressRing : FrameworkElement
    {
        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
            nameof(Value), typeof(double), typeof(ProgressRing),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
            nameof(Thickness), typeof(double), typeof(ProgressRing),
            new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
            nameof(TrackBrush), typeof(Brush), typeof(ProgressRing),
            new FrameworkPropertyMetadata(Brushes.DimGray, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty RingBrushProperty = DependencyProperty.Register(
            nameof(RingBrush), typeof(Brush), typeof(ProgressRing),
            new FrameworkPropertyMetadata(Brushes.MediumSeaGreen, FrameworkPropertyMetadataOptions.AffectsRender));

        public double Value
        {
            get => (double)GetValue(ValueProperty);
            set => SetValue(ValueProperty, value);
        }

        public double Thickness
        {
            get => (double)GetValue(ThicknessProperty);
            set => SetValue(ThicknessProperty, value);
        }

        public Brush TrackBrush
        {
            get => (Brush)GetValue(TrackBrushProperty);
            set => SetValue(TrackBrushProperty, value);
        }

        public Brush RingBrush
        {
            get => (Brush)GetValue(RingBrushProperty);
            set => SetValue(RingBrushProperty, value);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double size = Math.Min(ActualWidth, ActualHeight);
            if (size <= 0) return;

            double thickness = Math.Min(Thickness, size / 2);
            double radius = (size - thickness) / 2;
            var center = new Point(ActualWidth / 2, ActualHeight / 2);

            var trackPen = new Pen(TrackBrush, thickness);
            dc.DrawEllipse(null, trackPen, center, radius, radius);

            double value = double.IsNaN(Value) ? 0 : Math.Max(0, Math.Min(1, Value));
            if (value <= 0.0005) return;

            var ringPen = new Pen(RingBrush, thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
            };

            if (value >= 0.9995)
            {
                dc.DrawEllipse(null, ringPen, center, radius, radius);
                return;
            }

            double sweep = value * 360.0;
            Point start = PointOnCircle(center, radius, 0);
            Point end = PointOnCircle(center, radius, sweep);

            var geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(start, false, false);
                context.ArcTo(end, new Size(radius, radius), 0, sweep > 180, SweepDirection.Clockwise, true, false);
            }

            geometry.Freeze();
            dc.DrawGeometry(null, ringPen, geometry);
        }

        private static Point PointOnCircle(Point center, double radius, double degreesFromTop)
        {
            double radians = (degreesFromTop - 90) * Math.PI / 180.0;
            return new Point(center.X + radius * Math.Cos(radians), center.Y + radius * Math.Sin(radians));
        }
    }
}
