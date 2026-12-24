using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using RightDock.Services;

namespace RightDock.Modules.Focus
{
    /// <summary>
    /// The focus timer window: a full panel (ring, controls, settings side panel) and a compact
    /// bar. Both share one top-right anchor, so switching modes keeps the window in place.
    /// </summary>
    public partial class FocusWindow : Window
    {
        private const double EdgeMargin = 14;


        /// <summary>Time colours offered as swatches; the first is the default.</summary>
        private static readonly (string Hex, string Name)[] ClockColors =
        {
            (AppSettings.DefaultClockColor, "White"),
            ("#1FD8A0", "Mint"),
            ("#6CB2FF", "Sky blue"),
            ("#B197F5", "Lilac"),
            ("#F28CB8", "Rose"),
            ("#FF6B78", "Coral"),
            ("#F5B455", "Amber"),
            ("#B8F05A", "LCD green"),
        };

        private string _appliedFont;
        private string _appliedColor;
        private bool? _appliedVertical;
        private bool? _paintedBreak;
        private Brush _clockBrush = Palette.Text;
        private Button _customSwatch;
        private bool _applyingClock;

        private readonly FocusModule _module;
        private readonly AppSettings _settings;

        private bool _compact;
        private bool _syncing;
        private double? _anchorRight;
        private double? _anchorTop;

        // Beside a dock on the left the window keeps its left side in place, until it is moved.
        private double? _anchorLeft;

        internal FocusWindow(FocusModule module)
        {
            InitializeComponent();

            _module = module;
            _settings = module.Settings;

            FocusTimeIcon.Content = IconRepository.CreateIconElement("lucide:clock", 18, Palette.TextSecondary);
            BreakTimeIcon.Content = IconRepository.CreateIconElement("lucide:coffee", 18, Palette.TextSecondary);
            RingtoneIcon.Content = IconRepository.CreateIconElement("lucide:bell", 18, Palette.TextSecondary);
            ClockFontIcon.Content = new TextBlock
            {
                Text = "\uE8D2",
                FontFamily = (FontFamily)FindResource("Rd.Icons"),
                FontSize = 16,
                Foreground = Palette.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center,
            };
            ClockColorIcon.Content = IconRepository.CreateIconElement("lucide:palette", 18, Palette.TextSecondary);

            BuildColorSwatches();
            BuildDurationCombos();
            BuildRingtoneCombo();
            SyncSettings();
            ApplyPinState();
            Paint();

            _module.Changed += Refresh;
            ModuleAccent.Changed += Paint;
            SizeChanged += (_, __) => KeepAnchored();
            PreviewKeyDown += OnPreviewKeyDown;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            Closed += (_, __) =>
            {
                _module.Changed -= Refresh;
                ModuleAccent.Changed -= Paint;
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            };
        }

        private void Paint()
        {
            ModuleAccent.Focus.ApplyTo(Resources);
            HeaderIcon.Content = IconRepository.CreateIconElement("lucide:timer", 16, ModuleAccent.Focus.Ink);
            FrameworkElement mark = IconRepository.CreateIconElement("lucide:timer", 128, ModuleAccent.Focus.Ink);
            if (mark is System.Windows.Shapes.Shape shape) shape.StrokeThickness = 128 / 13.0;
            HeaderMark.Content = mark;

            _paintedBreak = null;
            Refresh();
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            Dispatcher.BeginInvoke(new Action(Refit));
        }

        private void OnDisplayChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(Refit));
        }

        private void Refit()
        {
            if (!IsVisible) return;
            FitTo(ScreenFit.For(this));
            UpdateLayout();
            KeepAnchored();
        }

        /// <summary>Keeps the whole panel on small screens: settings scroll, the rest shrinks.</summary>
        internal void FitTo(ScreenFit.Area area)
        {
            FitTo(area.Width, area.Height);
        }

        internal void FitTo(double workWidth, double workHeight)
        {
            const double shadow = 2 * EdgeMargin;
            double width = (SettingsPanel.Visibility == Visibility.Visible ? 346 + 328 : 346) + shadow;
            double factor = _compact ? 1 : ScreenFit.ShrinkToFit(width, 536 + shadow, workWidth, workHeight);
            Fit.ScaleX = factor;
            Fit.ScaleY = factor;
            SettingsPanel.MaxHeight = Math.Max(260, workHeight / factor - shadow);
        }

        internal bool IsCompact => _compact;

        /// <summary>Shows the window in the requested mode, beside the dock the first time.</summary>
        internal void Present(bool compact, FrameworkElement anchor)
        {
            SetCompact(compact);
            ApplyPinState();
            SyncSettings();
            Refresh();

            if (!IsVisible)
            {
                ResolveAnchor(anchor);
                FitTo(DockPlace.Area());
                Show();
            }

            Refit();

            Activate();
        }

        internal void SetCompact(bool compact)
        {
            _compact = compact;
            FullPanel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            CompactPanel.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            if (compact) SetSettingsOpen(false);
            Refresh();
            Refit();
        }

        // ---- Placement -------------------------------------------------------------------

        private void ResolveAnchor(FrameworkElement anchor)
        {
            if (_anchorRight.HasValue && _anchorTop.HasValue) return;

            if (_settings?.FocusWindowRight != null && _settings.FocusWindowTop != null)
            {
                _anchorRight = _settings.FocusWindowRight;
                _anchorTop = _settings.FocusWindowTop;
                return;
            }

            if (anchor != null && anchor.IsVisible)
            {
                try
                {
                    Point point = anchor.PointToScreen(new Point(DockPlace.OnLeft ? anchor.ActualWidth : 0, 0));
                    DpiScale dpi = VisualTreeHelper.GetDpi(anchor);
                    if (DockPlace.OnLeft) _anchorLeft = point.X / dpi.DpiScaleX + 4;
                    _anchorRight = point.X / dpi.DpiScaleX - 4;
                    _anchorTop = point.Y / dpi.DpiScaleY - 24;
                    return;
                }
                catch (InvalidOperationException)
                {
                    // Anchor is not connected to a presentation source; fall through.
                }
            }

            ScreenFit.Area area = DockPlace.Area();
            if (DockPlace.OnLeft) _anchorLeft = area.Work.Left / area.Scale + 4;
            _anchorRight = area.Work.Right / area.Scale - 4;
            _anchorTop = area.Work.Top / area.Scale + 72;
        }

        private void KeepAnchored()
        {
            if (!IsVisible || !_anchorRight.HasValue || !_anchorTop.HasValue) return;

            double width = ActualWidth;
            double height = ActualHeight;
            if (width <= 0 || height <= 0) return;
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            if (_anchorLeft.HasValue) _anchorRight = _anchorLeft + width;

            // Measured on the monitor the window is on, so an anchor saved on a bigger or
            // unplugged screen still lands somewhere visible.
            ScreenFit.Area area = ScreenFit.FromPoint(new NativeMethods.POINT
            {
                X = (int)((_anchorRight.Value - width / 2) * scale),
                Y = (int)((_anchorTop.Value + height / 2) * scale),
            });
            double minLeft = area.Monitor.Left / scale - EdgeMargin;
            double maxRight = area.Monitor.Right / scale + EdgeMargin;
            double minTop = area.Monitor.Top / scale - EdgeMargin;
            double maxBottom = (_compact ? area.Monitor.Bottom : area.Work.Bottom) / scale + EdgeMargin;

            double right = Math.Min(_anchorRight.Value, maxRight);
            double left = Math.Max(minLeft, right - width);
            double top = Math.Max(minTop, Math.Min(_anchorTop.Value, maxBottom - height));

            Left = left;
            Top = top;
        }

        private void Panel_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (IsInteractive(e.OriginalSource as DependencyObject)) return;

            if (_compact && e.ClickCount == 2)
            {
                e.Handled = true;
                SetCompact(false);
                return;
            }

            e.Handled = true;
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                return;
            }

            _anchorLeft = null;
            _anchorRight = Left + ActualWidth;
            _anchorTop = Top;

            if (_settings != null)
            {
                _settings.FocusWindowRight = _anchorRight;
                _settings.FocusWindowTop = _anchorTop;
                _module.SaveSettings();
            }
        }

        private static bool IsInteractive(DependencyObject element)
        {
            while (element != null && !(element is Window))
            {
                if (element is ButtonBase || element is ComboBox || element is TextBoxBase) return true;
                element = element is Visual || element is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(element)
                    : LogicalTreeHelper.GetParent(element);
            }

            return false;
        }

        // ---- Refresh ---------------------------------------------------------------------

        private void Refresh()
        {
            bool isBreak = _module.Phase == FocusPhase.Break;
            bool ringing = _module.IsRinging;
            string phase = isBreak ? "Break" : "Focus";
            string clock = ModuleUtil.FormatClock(_module.RemainingSeconds);

            string phaseLabel = ringing ? "Time's up"
                : _module.IsPaused ? phase + " paused"
                : phase;

            ApplyClockStyle();
            ApplyCompactLayout();

            PhaseText.Text = phaseLabel;
            TimeText.Text = clock;
            TimeDigits.Text = clock;
            OfText.Text = "of " + ModuleUtil.FormatClock(_module.PlannedSeconds);
            OfText.Visibility = ringing ? Visibility.Collapsed : Visibility.Visible;
            SilenceButton.Visibility = ringing ? Visibility.Visible : Visibility.Collapsed;
            double timeOpacity = _module.IsPaused ? 0.7 : 1;
            TimeText.Opacity = timeOpacity;
            TimeDigits.Opacity = timeOpacity;

            ModuleAccent accent = isBreak ? ModuleAccent.Break : ModuleAccent.Focus;
            Brush ringBrush = accent.Brush;
            if (_paintedBreak != isBreak)
            {
                _paintedBreak = isBreak;
                accent.ApplyTo(FullPanel.Resources);
            }
            Ring.RingBrush = ringBrush;
            UpdateRing();

            bool running = _module.IsRunning;
            PlayIcon.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
            PauseIcon.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            PlayButton.Background = ringBrush;
            string playName = running ? "Pause" : _module.IsPaused ? "Resume" : "Start " + phase.ToLowerInvariant();
            PlayButton.ToolTip = playName;
            AutomationProperties.SetName(PlayButton, playName);

            SkipButton.ToolTip = isBreak ? "Skip to focus" : "Skip to break";
            StopButton.IsEnabled = _module.IsActive || isBreak || ringing;

            CompactTimeText.Text = clock;
            CompactTimeDigits.Text = clock;
            CompactTimeText.Opacity = timeOpacity;
            CompactTimeDigits.Opacity = timeOpacity;
            CompactPlayIcon.Visibility = PlayIcon.Visibility;
            CompactPauseIcon.Visibility = PauseIcon.Visibility;
            CompactPlayButton.ToolTip = phaseLabel + ", " + playName.ToLowerInvariant();
            AutomationProperties.SetName(CompactPlayButton, playName);
            CompactRing.RingBrush = ringBrush;

            FocusStatsSummary();

            Title = clock + " " + phase.ToLowerInvariant();
        }

        private void FocusStatsSummary()
        {
            int sessions = _module.Stats.TodaySessions;
            TodayText.Text = _module.Stats.TodaySeconds > 0
                ? ModuleUtil.FormatMinutes(_module.Stats.TodaySeconds) + " today"
                : _module.Phase == FocusPhase.Break ? "Take a break" : "Ready to focus";
            TodayDetail.Text = sessions == 0
                ? "No sessions yet today"
                : sessions + (sessions == 1 ? " focus session" : " focus sessions") + " finished";

            if (_module.Phase == FocusPhase.Focus && !string.IsNullOrWhiteSpace(_module.TaskTitle))
            {
                NextText.Text = "Working on " + _module.TaskTitle;
            }
            else if (_module.Phase == FocusPhase.Focus)
            {
                NextText.Text = "Up next: " + _module.BreakMinutes + " min break";
            }
            else
            {
                NextText.Text = "Up next: " + _module.FocusMinutes + " min focus";
            }
        }

        private void UpdateRing()
        {
            double fraction = _module.RemainingFraction;

            if (_module.IsRunning && _module.PlannedSeconds > 0)
            {
                // Sweep smoothly towards where the ring will be one second from now.
                double target = Math.Max(0, fraction - 1.0 / _module.PlannedSeconds);
                var animation = new DoubleAnimation(fraction, target, TimeSpan.FromSeconds(1))
                {
                    FillBehavior = FillBehavior.HoldEnd,
                };
                Ring.BeginAnimation(ProgressRing.ValueProperty, animation);
                CompactRing.BeginAnimation(ProgressRing.ValueProperty, animation);
            }
            else
            {
                Ring.BeginAnimation(ProgressRing.ValueProperty, null);
                Ring.Value = fraction;
                CompactRing.BeginAnimation(ProgressRing.ValueProperty, null);
                CompactRing.Value = fraction;
            }
        }

        // ---- Clock font and colour ----------------------------------------------------------

        private void ApplyClockStyle()
        {
            string font = _settings?.FocusClockFont == AppSettings.ClockFontDigital
                ? AppSettings.ClockFontDigital
                : AppSettings.ClockFontModern;
            string color = AppSettings.IsHexColor(_settings?.FocusClockColor)
                ? _settings.FocusClockColor.ToUpperInvariant()
                : AppSettings.DefaultClockColor;

            if (font == _appliedFont && color == _appliedColor) return;
            _appliedFont = font;
            _appliedColor = color;

            _clockBrush = ModuleUtil.Brush(color);
            bool digital = font == AppSettings.ClockFontDigital;

            TimeText.Visibility = digital ? Visibility.Collapsed : Visibility.Visible;
            TimeDigits.Visibility = digital ? Visibility.Visible : Visibility.Collapsed;
            CompactTimeText.Visibility = TimeText.Visibility;
            CompactTimeDigits.Visibility = TimeDigits.Visibility;

            TimeText.Foreground = _clockBrush;
            TimeDigits.Foreground = _clockBrush;
            CompactTimeText.Foreground = _clockBrush;
            CompactTimeDigits.Foreground = _clockBrush;
            ModernFontSample.Foreground = _clockBrush;
            DigitalFontSample.Foreground = _clockBrush;

            SetFontOptions(digital);
            UpdateSwatchSelection();
        }

        private void BuildColorSwatches()
        {
            ColorSwatches.Children.Clear();

            foreach ((string hex, string name) in ClockColors)
            {
                var swatch = new Button
                {
                    Style = (Style)FindResource("Swatch"),
                    Background = ModuleUtil.Brush(hex),
                    ToolTip = name,
                    Tag = null,
                };
                AutomationProperties.SetName(swatch, name + " time color");
                swatch.Click += (_, __) => _module.SetClockColor(hex);
                ColorSwatches.Children.Add(swatch);
            }

            _customSwatch = new Button
            {
                Style = (Style)FindResource("Swatch"),
                Background = Palette.Control,
                ToolTip = "Custom color…",
                Margin = new Thickness(0),
                Content = new TextBlock
                {
                    Text = "\uE710",
                    FontFamily = (FontFamily)FindResource("Rd.Icons"),
                    FontSize = 9,
                    Foreground = Palette.Text,
                    IsHitTestVisible = false,
                },
            };
            AutomationProperties.SetName(_customSwatch, "Custom time color");
            _customSwatch.Click += (_, __) => PickCustomColor();
            ColorSwatches.Children.Add(_customSwatch);
        }

        private void UpdateSwatchSelection()
        {
            bool preset = false;
            for (int i = 0; i < ClockColors.Length && i < ColorSwatches.Children.Count; i++)
            {
                bool selected = string.Equals(ClockColors[i].Hex, _appliedColor, StringComparison.OrdinalIgnoreCase);
                preset |= selected;
                ((Button)ColorSwatches.Children[i]).Tag = selected ? "on" : null;
            }

            if (_customSwatch == null) return;
            _customSwatch.Tag = preset ? null : "on";
            _customSwatch.Background = preset ? Palette.Control : _clockBrush;
            if (_customSwatch.Content is TextBlock plus)
            {
                plus.Visibility = preset ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void PickCustomColor()
        {
            Color current = ((SolidColorBrush)_clockBrush).Color;
            using (var dialog = new System.Windows.Forms.ColorDialog
            {
                FullOpen = true,
                Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B),
            })
            {
                bool wasTopmost = Topmost;
                Topmost = false;
                try
                {
                    var owner = new OwnerWindow(new WindowInteropHelper(this).Handle);
                    if (dialog.ShowDialog(owner) != System.Windows.Forms.DialogResult.OK) return;
                }
                finally
                {
                    Topmost = wasTopmost;
                }

                System.Drawing.Color picked = dialog.Color;
                _module.SetClockColor("#" + picked.R.ToString("X2") + picked.G.ToString("X2") + picked.B.ToString("X2"));
            }
        }

        private void SetFontOptions(bool digital)
        {
            _applyingClock = true;
            try
            {
                ModernFontOption.IsChecked = !digital;
                DigitalFontOption.IsChecked = digital;
            }
            finally
            {
                _applyingClock = false;
            }
        }

        private void FontOption_Checked(object sender, RoutedEventArgs e)
        {
            if (_applyingClock || _module == null) return;
            _module.SetClockFont(sender == DigitalFontOption ? AppSettings.ClockFontDigital : AppSettings.ClockFontModern);
        }

        private void FontOption_Unchecked(object sender, RoutedEventArgs e)
        {
            if (_applyingClock) return;

            // One option always stays selected: clicking the current choice keeps it.
            Dispatcher.BeginInvoke(new Action(() => SetFontOptions(_appliedFont == AppSettings.ClockFontDigital)));
        }

        // ---- Compact bar orientation -------------------------------------------------------

        private void ApplyCompactLayout()
        {
            bool vertical = _settings?.FocusCompactVertical == true;
            if (_appliedVertical == vertical) return;
            _appliedVertical = vertical;

            // A quarter-turn to the left puts the play button at the bottom and close on top,
            // with the time reading upwards; the round buttons turn back to stay upright.
            CompactContent.LayoutTransform = vertical ? new RotateTransform(-90) : Transform.Identity;
            foreach (FrameworkElement button in new FrameworkElement[] { CompactPlayButton, CompactPinButton, CompactCloseButton })
            {
                button.RenderTransformOrigin = new Point(0.5, 0.5);
                button.RenderTransform = vertical ? new RotateTransform(90) : Transform.Identity;
            }

            CompactPanel.Width = vertical ? 40 : double.NaN;
            CompactPanel.Height = vertical ? double.NaN : 40;
            CompactPanel.Padding = vertical ? new Thickness(0, 6, 0, 5) : new Thickness(5, 0, 6, 0);

            SetLayoutOptions(vertical);
        }

        private void SetLayoutOptions(bool vertical)
        {
            _applyingClock = true;
            try
            {
                HorizontalLayoutOption.IsChecked = !vertical;
                VerticalLayoutOption.IsChecked = vertical;
            }
            finally
            {
                _applyingClock = false;
            }
        }

        private void LayoutOption_Checked(object sender, RoutedEventArgs e)
        {
            if (_applyingClock || _module == null) return;
            _module.SetCompactVertical(sender == VerticalLayoutOption);
        }

        private void LayoutOption_Unchecked(object sender, RoutedEventArgs e)
        {
            if (_applyingClock) return;
            Dispatcher.BeginInvoke(new Action(() => SetLayoutOptions(_appliedVertical == true)));
        }

        private sealed class OwnerWindow : System.Windows.Forms.IWin32Window
        {
            internal OwnerWindow(IntPtr handle)
            {
                Handle = handle;
            }

            public IntPtr Handle { get; }
        }

        // ---- Settings panel ----------------------------------------------------------------

        private void BuildDurationCombos()
        {
            _syncing = true;
            try
            {
                FocusCombo.Items.Clear();
                foreach (int minutes in AppSettings.FocusMinuteOptions)
                {
                    FocusCombo.Items.Add(new ComboBoxItem { Content = minutes + " min", Tag = minutes });
                }

                BreakCombo.Items.Clear();
                foreach (int minutes in AppSettings.BreakMinuteOptions)
                {
                    BreakCombo.Items.Add(new ComboBoxItem { Content = minutes + " min", Tag = minutes });
                }
            }
            finally
            {
                _syncing = false;
            }
        }

        private void BuildRingtoneCombo()
        {
            bool wasSyncing = _syncing;
            _syncing = true;
            try
            {
                RingtonePicker.Populate(RingtoneCombo, _settings?.FocusSound, 15);
            }
            finally
            {
                _syncing = wasSyncing;
            }
        }

        private static void SelectMinutes(ComboBox combo, int minutes)
        {
            foreach (object item in combo.Items)
            {
                if (item is ComboBoxItem entry && entry.Tag is int value && value == minutes)
                {
                    combo.SelectedItem = entry;
                    return;
                }
            }
        }

        private void SyncSettings()
        {
            if (_settings == null) return;

            _syncing = true;
            try
            {
                SelectMinutes(FocusCombo, _settings.FocusMinutes);
                SelectMinutes(BreakCombo, _settings.BreakMinutes);
                if (!RingtonePicker.Select(RingtoneCombo, _settings.FocusSound)) BuildRingtoneCombo();
                bool ask = _settings.FocusAskNext;
                AskToggle.IsChecked = ask;
                AskHint.Visibility = ask ? Visibility.Visible : Visibility.Collapsed;
                AutoBreakRow.Visibility = ask ? Visibility.Collapsed : Visibility.Visible;
                AutoFocusRow.Visibility = AutoBreakRow.Visibility;
                AutoBreakToggle.IsChecked = _settings.AutoStartBreak;
                AutoFocusToggle.IsChecked = _settings.AutoStartFocus;
                StartupToggle.IsChecked = StartupRegistration.IsEnabled();
            }
            finally
            {
                _syncing = false;
            }
        }

        private void SetSettingsOpen(bool open)
        {
            SettingsPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            SettingsButton.Tag = open ? "on" : null;
            if (open) SyncSettings();
            Refit();
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            SetSettingsOpen(SettingsPanel.Visibility != Visibility.Visible);
        }

        private void CloseSettings_Click(object sender, RoutedEventArgs e)
        {
            SetSettingsOpen(false);
        }

        private void FocusCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncing) return;
            if (FocusCombo.SelectedItem is ComboBoxItem item && item.Tag is int minutes)
            {
                _module.SetFocusMinutes(minutes);
            }
        }

        private void BreakCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncing) return;
            if (BreakCombo.SelectedItem is ComboBoxItem item && item.Tag is int minutes)
            {
                _module.SetBreakMinutes(minutes);
            }
        }

        private void RingtoneCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncing) return;
            string key = RingtonePicker.SelectedKey(RingtoneCombo);
            if (key == null) return;

            if (RingtonePicker.IsBrowse(key))
            {
                BrowseForRingtone();
                return;
            }

            _module.SetRingtone(key);
            _module.PreviewRingtone(key);
        }

        private void BrowseForRingtone()
        {
            string current = _settings?.FocusSound;
            string key = RingtonePicker.Browse(this, current);

            if (key != null)
            {
                _module.SetRingtone(key);
                BuildRingtoneCombo();
                _module.PreviewRingtone(key);
                return;
            }

            bool wasSyncing = _syncing;
            _syncing = true;
            RingtonePicker.Select(RingtoneCombo, current);
            _syncing = wasSyncing;
        }

        private void Preview_Click(object sender, RoutedEventArgs e)
        {
            if (_module.IsRinging)
            {
                _module.SilenceRingtone();
                return;
            }

            _module.PreviewRingtone(_settings?.FocusSound);
        }

        private void Ask_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            _module.SetAskNext(AskToggle.IsChecked == true);
            SyncSettings();
        }

        private void AutoBreak_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            _module.SetAutoStartBreak(AutoBreakToggle.IsChecked == true);
        }

        private void AutoFocus_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            _module.SetAutoStartFocus(AutoFocusToggle.IsChecked == true);
        }

        private void Startup_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;

            bool enable = StartupToggle.IsChecked == true;
            try
            {
                StartupRegistration.SetEnabled(enable);
            }
            catch (Exception ex)
            {
                Log.Error("Could not change the Windows startup entry.", ex);
            }

            _syncing = true;
            StartupToggle.IsChecked = StartupRegistration.IsEnabled();
            _syncing = false;
        }

        // ---- Header and controls -----------------------------------------------------------

        private void ApplyPinState()
        {
            bool pinned = _settings == null || _settings.MiniTimerPinned;
            Topmost = pinned;

            string tag = pinned ? "on" : null;
            string glyph = pinned ? "" : "";
            string tip = pinned ? "Unpin (stop keeping on top)" : "Keep on top";

            PinButton.Tag = tag;
            PinGlyph.Text = glyph;
            PinButton.ToolTip = tip;
            CompactPinButton.Tag = tag;
            CompactPinGlyph.Text = glyph;
            CompactPinButton.ToolTip = tip;
        }

        private void Pin_Click(object sender, RoutedEventArgs e)
        {
            bool pinned = _settings == null || _settings.MiniTimerPinned;
            _module.SetPinned(!pinned);
            ApplyPinState();
        }

        private void Minimize_Click(object sender, RoutedEventArgs e)
        {
            SetCompact(true);
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            _module.HideWindow();
        }

        private void Play_Click(object sender, RoutedEventArgs e)
        {
            _module.Toggle();
        }

        private void Stop_Click(object sender, RoutedEventArgs e)
        {
            _module.Stop();
        }

        private void Skip_Click(object sender, RoutedEventArgs e)
        {
            _module.Skip();
        }

        private void Silence_Click(object sender, RoutedEventArgs e)
        {
            _module.SilenceRingtone();
        }

        private void History_Click(object sender, RoutedEventArgs e)
        {
            _module.OpenHistory();
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.OriginalSource is ComboBox || e.OriginalSource is ComboBoxItem) return;

            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (SettingsPanel.Visibility == Visibility.Visible) SetSettingsOpen(false);
                else _module.HideWindow();
            }
            else if (e.Key == Key.Space)
            {
                e.Handled = true;
                _module.Toggle();
            }
        }
    }
}
