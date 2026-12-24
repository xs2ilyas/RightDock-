using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace RightDock
{
    /// <summary>
    /// Lets the buttons of one dock group be dragged up and down into another order. A press that
    /// does not move stays an ordinary click.
    /// </summary>
    internal sealed class DragReorder
    {
        private const double Threshold = 7;

        private readonly StackPanel _panel;
        private readonly ScrollViewer _scroller;
        private readonly Action<bool> _busy;
        private readonly Action<int, int> _moved;

        private Button _button;
        private double _pressedAt;
        private int _from;
        private int _to;
        private bool _dragging;

        /// <param name="busy">True while a button is being dragged.</param>
        /// <param name="moved">Gets the old and the new position after a drop.</param>
        internal DragReorder(StackPanel panel, ScrollViewer scroller, Action<bool> busy, Action<int, int> moved)
        {
            _panel = panel;
            _scroller = scroller;
            _busy = busy;
            _moved = moved;
        }

        internal bool IsDragging => _dragging;

        internal void Attach(Button button)
        {
            button.PreviewMouseLeftButtonDown += (_, e) =>
            {
                _button = button;
                _pressedAt = e.GetPosition(_panel).Y;
            };
            button.PreviewMouseMove += (_, e) =>
            {
                if (_button == button && e.LeftButton == MouseButtonState.Pressed) MoveTo(e.GetPosition(_panel).Y);
            };
            button.PreviewMouseLeftButtonUp += (_, e) =>
            {
                if (_button != button) return;
                bool dropped = _dragging;
                Finish(drop: true);

                // The drop is not a click; the button lets go of the mouse without one.
                if (!dropped) return;
                e.Handled = true;
                button.ReleaseMouseCapture();
            };
            button.LostMouseCapture += (_, __) =>
            {
                if (_button == button && _dragging) Finish(drop: false);
            };
        }

        internal void Press(Button button, double y)
        {
            _button = button;
            _pressedAt = y;
        }

        /// <summary>Follows the mouse, measured from the top of the group.</summary>
        internal void MoveTo(double y)
        {
            double distance = y - _pressedAt;
            if (!_dragging)
            {
                if (Math.Abs(distance) < Threshold || _panel.Children.Count < 2) return;
                _dragging = true;
                _from = _panel.Children.IndexOf(_button);
                _to = _from;
                Panel.SetZIndex(_button, 1);
                _button.Opacity = 0.85;
                ToolTipService.SetIsEnabled(_button, false);
                _busy?.Invoke(true);
            }

            double pitch = Pitch;
            double top = -_from * pitch;
            double bottom = (_panel.Children.Count - 1 - _from) * pitch;
            distance = Math.Max(top, Math.Min(bottom, distance));
            _button.RenderTransform = new TranslateTransform(0, distance);

            int to = Target(_from, distance, pitch, _panel.Children.Count);
            if (to != _to)
            {
                _to = to;
                MakeRoom(pitch);
            }

            ScrollAlong();
        }

        internal void Finish(bool drop)
        {
            Button button = _button;
            _button = null;
            if (!_dragging) return;
            _dragging = false;

            foreach (UIElement child in _panel.Children) child.RenderTransform = Transform.Identity;
            Panel.SetZIndex(button, 0);
            button.Opacity = 1;
            ToolTipService.SetIsEnabled(button, true);
            _busy?.Invoke(false);

            if (drop && _to != _from) _moved?.Invoke(_from, _to);
        }

        /// <summary>The position a button dragged this far would land on.</summary>
        internal static int Target(int from, double distance, double pitch, int count)
        {
            if (pitch <= 0) return from;
            return Math.Max(0, Math.Min(count - 1, from + (int)Math.Round(distance / pitch, MidpointRounding.AwayFromZero)));
        }

        internal static void Move<T>(IList<T> items, int from, int to)
        {
            T item = items[from];
            items.RemoveAt(from);
            items.Insert(to, item);
        }

        private double Pitch
        {
            get
            {
                var button = (FrameworkElement)_panel.Children[_from];
                return button.ActualHeight + button.Margin.Top + button.Margin.Bottom;
            }
        }

        /// <summary>The buttons in between step aside for the one being dragged.</summary>
        private void MakeRoom(double pitch)
        {
            foreach ((UIElement child, int index) in _panel.Children.Cast<UIElement>().Select((child, index) => (child, index)))
            {
                if (index == _from) continue;

                double shift = index > _from && index <= _to ? -pitch
                    : index < _from && index >= _to ? pitch
                    : 0;
                if (!(child.RenderTransform is TranslateTransform move) || move.IsFrozen)
                {
                    if (shift == 0) continue;
                    move = new TranslateTransform();
                    child.RenderTransform = move;
                }

                if (SystemParameters.ClientAreaAnimation)
                {
                    move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(shift, TimeSpan.FromMilliseconds(120))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    });
                }
                else
                {
                    move.Y = shift;
                }
            }
        }

        /// <summary>Long lists scroll when the button is dragged to their end.</summary>
        private void ScrollAlong()
        {
            if (_scroller == null || _scroller.ScrollableHeight <= 0 || !_button.IsMouseCaptured) return;

            double at = Mouse.GetPosition(_scroller).Y;
            if (at < 24) _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset - 8);
            else if (at > _scroller.ActualHeight - 24) _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset + 8);
        }
    }
}
