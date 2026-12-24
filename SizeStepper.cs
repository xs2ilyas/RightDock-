using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RightDock
{
    /// <summary>A pixel size typed in or stepped with − and +, used for custom sizes in Settings.</summary>
    public sealed class SizeStepper : StackPanel
    {
        private readonly Button _down;
        private readonly Button _up;
        private readonly TextBox _box;
        private int _min;
        private int _max = 100;
        private int _value;

        public SizeStepper()
        {
            Orientation = Orientation.Horizontal;
            VerticalAlignment = VerticalAlignment.Center;

            _down = StepButton("\uE738", -1);
            _up = StepButton("\uE710", 1);
            _box = new TextBox
            {
                Width = 50,
                Height = 32,
                Margin = new Thickness(6, 0, 0, 0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                MaxLength = 3,
            };
            _box.SetResourceReference(StyleProperty, "MdInput");
            _box.LostKeyboardFocus += (_, __) => Commit();
            _box.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                Commit();
                e.Handled = true;
            };

            var unit = new TextBlock
            {
                Text = "px",
                FontSize = 12,
                Margin = new Thickness(6, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            unit.SetResourceReference(TextBlock.ForegroundProperty, "Rd.TextMuted");

            Children.Add(_down);
            Children.Add(_box);
            Children.Add(unit);
            Children.Add(_up);
        }

        /// <summary>Raised when the person picks another size, not when Value is set in code.</summary>
        internal event Action<int> ValueChanged;

        internal int Value
        {
            get => _value;
            set
            {
                _value = Math.Max(_min, Math.Min(_max, value));
                _box.Text = _value.ToString();
                _down.IsEnabled = _value > _min;
                _up.IsEnabled = _value < _max;
            }
        }

        internal void Setup(int min, int max, string name)
        {
            _min = min;
            _max = max;
            AutomationProperties.SetName(_down, "Smaller " + name);
            AutomationProperties.SetName(_up, "Larger " + name);
            AutomationProperties.SetName(_box, "Custom " + name + " in pixels");
        }

        private Button StepButton(string glyph, int step)
        {
            var button = new Button
            {
                Width = 32,
                Height = 32,
                Padding = new Thickness(0),
                Content = new TextBlock
                {
                    Text = glyph,
                    FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                    FontSize = 11,
                },
            };
            button.SetResourceReference(StyleProperty, "MdSecondaryButton");
            button.Click += (_, __) => Change(_value + step);
            return button;
        }

        private void Commit()
        {
            Change(int.TryParse(_box.Text.Trim(), out int typed) ? typed : _value);
        }

        private void Change(int value)
        {
            int before = _value;
            Value = value;
            if (_value != before) ValueChanged?.Invoke(_value);
        }
    }
}
