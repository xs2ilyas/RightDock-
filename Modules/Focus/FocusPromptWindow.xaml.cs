using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using RightDock.Services;

namespace RightDock.Modules.Focus
{
    /// <summary>
    /// The message at the end of a focus session or a break. It stays above other windows until
    /// it is answered, but never takes the keyboard, so typing on cannot answer it by accident.
    /// </summary>
    public partial class FocusPromptWindow : Window
    {
        internal FocusPromptWindow(bool breakNext, string headline, string detail, string accept)
        {
            InitializeComponent();

            ModuleAccent accent = breakNext ? ModuleAccent.Break : ModuleAccent.Focus;
            accent.ApplyTo(Resources);

            Title = headline;
            HeadlineText.Text = headline;
            DetailText.Text = detail;
            AcceptButton.Content = accept;

            FrameworkElement mark = IconRepository.CreateIconElement(breakNext ? "lucide:coffee" : "lucide:timer",
                140, accent.Ink);
            if (mark is Shape shape) shape.StrokeThickness = 140 / 13.0;
            Mark.Content = mark;
        }

        /// <summary>Raised when the main button is clicked; the window is already closed.</summary>
        internal event Action Accepted;

        /// <summary>Raised by Not now.</summary>
        internal event Action Dismissed;

        /// <summary>Shows the message in the middle of the screen the mouse is on.</summary>
        internal void Present()
        {
            ScreenFit.Area area = ScreenFit.AtCursor();
            ScreenFit.Place(this, area, () => ScreenFit.Center(this, area));

            if (SystemParameters.ClientAreaAnimation)
            {
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            }
        }

        private void Accept_Click(object sender, RoutedEventArgs e)
        {
            Close();
            Accepted?.Invoke();
        }

        private void Later_Click(object sender, RoutedEventArgs e)
        {
            Close();
            Dismissed?.Invoke();
        }

        private void Panel_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || e.OriginalSource is ButtonBase) return;
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // The mouse button was already released.
            }
        }
    }
}
