using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace RightDock.Modules.QuickTools
{
    /// <summary>The breathing guide: a disc that swells while you breathe in and shrinks as you breathe out.</summary>
    public sealed class BreathCircle : Grid
    {
        private const double Rest = 0.66;

        private readonly ScaleTransform _scale = new ScaleTransform(Rest, Rest);
        private readonly TextBlock _text;
        private double _current = Rest;

        public BreathCircle()
        {
            var ring = new Ellipse { StrokeThickness = 1.5 };
            ring.SetResourceReference(Shape.StrokeProperty, PanelUi.AccentLineKey);

            var disc = new Ellipse
            {
                RenderTransform = _scale,
                RenderTransformOrigin = new Point(0.5, 0.5),
            };
            disc.SetResourceReference(Shape.FillProperty, PanelUi.AccentKey);

            _text = new TextBlock
            {
                FontFamily = PanelUi.Display,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            _text.SetResourceReference(TextBlock.ForegroundProperty, PanelUi.OnAccentKey);

            Children.Add(ring);
            Children.Add(disc);
            Children.Add(_text);
        }

        internal void Update(QuickToolsModule module)
        {
            bool active = module.IsBreathing;
            _text.Text = active ? module.BreathSecondsLeft.ToString() : "Ready";
            _text.FontSize = active ? Height * 0.27 : Height * 0.14;

            if (!active) Reset();
            else if (!module.IsPaused) Animate(module);
        }

        private void Animate(QuickToolsModule module)
        {
            int phase = module.BreathPhaseIndex;
            int seconds = Math.Max(1, module.BreathPhaseSeconds);
            int left = Math.Max(0, Math.Min(seconds, module.BreathSecondsLeft));
            double progress = 1.0 - (double)left / seconds;

            double target;
            if (phase == 0) target = Rest + (1 - Rest) * progress;
            else if (phase == 2) target = 1 - (1 - Rest) * progress;
            else target = phase == 1 ? 1 : Rest;

            var animation = new DoubleAnimation(_current, target, TimeSpan.FromSeconds(0.9));
            _scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
            _scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
            _current = target;
        }

        private void Reset()
        {
            _scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _scale.ScaleX = Rest;
            _scale.ScaleY = Rest;
            _current = Rest;
        }
    }
}
