using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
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

        private static readonly Brush FocusRingBrush = Palette.Accent;
        private static readonly Brush BreakRingBrush = Palette.Info;

        private readonly FocusModule _module;
        private readonly AppSettings _settings;

        private bool _compact;
        private bool _syncing;
        private double? _anchorRight;
        private double? _anchorTop;

        internal FocusWindow(FocusModule module)
        {
            InitializeComponent();

            _module = module;
            _settings = module.Settings;

            FocusTimeIcon.Content = IconRepository.CreateIconElement("lucide:clock", 18, Palette.TextSecondary);
            BreakTimeIcon.Content = IconRepository.CreateIconElement("lucide:coffee", 18, Palette.TextSecondary);
            RingtoneIcon.Content = IconRepository.CreateIconElement("lucide:bell", 18, Palette.TextSecondary);

            BuildDurationCombos();
            BuildRingtoneCombo();
            SyncSettings();
            ApplyPinState();
            Refresh();

            _module.Changed += Refresh;
            SizeChanged += (_, __) => KeepAnchored();
            PreviewKeyDown += OnPreviewKeyDown;
            Closed += (_, __) => _module.Changed -= Refresh;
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
                Show();
                UpdateLayout();
                KeepAnchored();
            }

            Activate();
        }

        internal void SetCompact(bool compact)
        {
            _compact = compact;
            FullPanel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            CompactPanel.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            if (compact) SetSettingsOpen(false);
            Refresh();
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

            Rect work = SystemParameters.WorkArea;

            if (anchor != null && anchor.IsVisible)
            {
                try
                {
                    Point point = anchor.PointToScreen(new Point(0, 0));
                    DpiScale dpi = VisualTreeHelper.GetDpi(anchor);
                    _anchorRight = point.X / dpi.DpiScaleX - 4;
                    _anchorTop = point.Y / dpi.DpiScaleY - 24;
                    return;
                }
                catch (InvalidOperationException)
                {
                    // Anchor is not connected to a presentation source; fall through.
                }
            }

            _anchorRight = work.Right - 64;
            _anchorTop = work.Top + 72;
        }

        private void KeepAnchored()
        {
            if (!IsVisible || !_anchorRight.HasValue || !_anchorTop.HasValue) return;

            double width = ActualWidth;
            double height = ActualHeight;
            if (width <= 0 || height <= 0) return;

            double minLeft = SystemParameters.VirtualScreenLeft - EdgeMargin;
            double maxRight = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth + EdgeMargin;
            double minTop = SystemParameters.VirtualScreenTop - EdgeMargin;
            double maxBottom = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight + EdgeMargin;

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
                : _module.IsPaused ? phase + " · paused"
                : phase;

            PhaseText.Text = phaseLabel;
            TimeText.Text = clock;
            OfText.Text = "of " + ModuleUtil.FormatClock(_module.PlannedSeconds);
            OfText.Visibility = ringing ? Visibility.Collapsed : Visibility.Visible;
            SilenceButton.Visibility = ringing ? Visibility.Visible : Visibility.Collapsed;
            TimeText.Opacity = _module.IsPaused ? 0.7 : 1;

            Brush ringBrush = isBreak ? BreakRingBrush : FocusRingBrush;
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

            CompactPhaseText.Text = phaseLabel;
            CompactTimeText.Text = clock;
            CompactPlayIcon.Visibility = PlayIcon.Visibility;
            CompactPauseIcon.Visibility = PauseIcon.Visibility;
            CompactPlayButton.ToolTip = playName;
            CompactProgress.Background = ringBrush;
            CompactProgress.Width = Math.Max(0, (CompactPanel.Width - 36) * (1 - _module.RemainingFraction));

            FocusStatsSummary();

            Title = clock + " · " + phase;
        }

        private void FocusStatsSummary()
        {
            int sessions = _module.Stats.TodaySessions;
            TodayText.Text = "Today · " + sessions + (sessions == 1 ? " session" : " sessions")
                + " · " + ModuleUtil.FormatMinutes(_module.Stats.TodaySeconds);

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
            }
            else
            {
                Ring.BeginAnimation(ProgressRing.ValueProperty, null);
                Ring.Value = fraction;
            }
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
            SettingsButton.Tag = open ? "on" : "outline";
            if (open) SyncSettings();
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

        private void Expand_Click(object sender, RoutedEventArgs e)
        {
            SetCompact(false);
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
