using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace RightDock.Services
{
    internal sealed class ToastWindow : Window
    {
        private const double ToastWidth = 336;

        private readonly Action _onClick;
        private readonly DispatcherTimer _dismissTimer;
        private bool _closing;

        internal ToastWindow(string title, string message, Action onClick)
        {
            _onClick = onClick;

            Width = ToastWidth;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Focusable = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Opacity = 0;

            Content = BuildCard(title, message);

            _dismissTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            _dismissTimer.Tick += (_, __) => BeginClose();

            Loaded += OnLoaded;
        }

        internal void ShowToast()
        {
            Show();
            _dismissTimer.Start();
        }

        internal void BeginClose()
        {
            if (_closing) return;
            _closing = true;
            _dismissTimer.Stop();

            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160));
            fade.Completed += (_, __) => Close();
            BeginAnimation(OpacityProperty, fade);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            long exStyle = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE).ToInt64();
            NativeMethods.SetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE,
                new IntPtr(exStyle | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE));

            UpdateLayout();

            var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            BeginAnimation(OpacityProperty, fadeIn);
        }

        private FrameworkElement BuildCard(string title, string message)
        {
            var icon = IconRepository.CreateIconElement("lucide:bell", 16,
                CreateFrozenBrush(Color.FromRgb(0x1F, 0xD8, 0xA0)));

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            text.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(title) ? "RightDock" : title,
                Foreground = CreateFrozenBrush(Color.FromRgb(0xEE, 0xF1, 0xF6)),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });

            if (!string.IsNullOrWhiteSpace(message))
            {
                text.Children.Add(new TextBlock
                {
                    Text = message,
                    Foreground = CreateFrozenBrush(Color.FromRgb(0xB4, 0xBD, 0xCB)),
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 16,
                    Margin = new Thickness(0, 3, 0, 0),
                });
            }

            var close = new Button
            {
                Content = new TextBlock
                {
                    Text = "\uE711",
                    FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                    FontSize = 10,
                    Foreground = CreateFrozenBrush(Color.FromRgb(0x7D, 0x87, 0x98)),
                },
                Width = 24,
                Height = 24,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Right,
                Focusable = false,
                ToolTip = "Dismiss",
            };

            if (Application.Current?.TryFindResource("MdIconButton") is Style iconButton)
            {
                close.Style = iconButton;
                close.Width = 24;
                close.Height = 24;
            }
            close.Click += (_, __) => BeginClose();

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            if (icon != null)
            {
                icon.HorizontalAlignment = HorizontalAlignment.Center;
                icon.VerticalAlignment = VerticalAlignment.Center;
                var tile = new Border
                {
                    Width = 34,
                    Height = 34,
                    CornerRadius = new CornerRadius(10),
                    Background = CreateFrozenBrush(Color.FromArgb(0x24, 0x1F, 0xD8, 0xA0)),
                    Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = VerticalAlignment.Top,
                    Child = icon,
                };
                Grid.SetColumn(tile, 0);
                grid.Children.Add(tile);
            }

            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            Grid.SetColumn(close, 2);
            grid.Children.Add(close);

            var card = new Border
            {
                Margin = new Thickness(14),
                Padding = new Thickness(12, 12, 8, 12),
                CornerRadius = new CornerRadius(14),
                Background = CreateFrozenBrush(Color.FromArgb(0xFA, 0x15, 0x1A, 0x23)),
                BorderBrush = CreateFrozenBrush(Color.FromRgb(0x2A, 0x33, 0x40)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = grid,
                Effect = new DropShadowEffect
                {
                    BlurRadius = 22,
                    ShadowDepth = 4,
                    Opacity = 0.5,
                    Color = Colors.Black,
                },
            };

            card.MouseLeftButtonUp += (_, __) =>
            {
                try
                {
                    _onClick?.Invoke();
                }
                catch (Exception ex)
                {
                    Log.Error("Notification click handler failed.", ex);
                }

                BeginClose();
            };

            return card;
        }

        private static Brush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
