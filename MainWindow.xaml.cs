using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using RightDock.Data;
using RightDock.Modules;
using RightDock.Services;

namespace RightDock
{
    public partial class MainWindow : Window
    {
        private static readonly Color DefaultIconColor = Color.FromRgb(0xC3, 0xCA, 0xD6);
        private static readonly Brush FallbackTextBrush = CreateFrozenBrush(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF));

        private const int HideDelayMs = 650;
        private const int SlideMs = 170;
        private const int EdgeRevealPixels = 5;
        private const int RevealMargin = 4;

        private readonly DockServices _services;
        private readonly AppSettings _settings;
        private readonly ModuleManager _modules;
        private readonly List<Pin> _pins = PinStore.Load();
        private readonly Dictionary<ModuleEntry, Button> _moduleButtons = new Dictionary<ModuleEntry, Button>();
        private readonly DispatcherTimer _hoverTimer;
        private readonly DispatcherTimer _slideTimer;

        private AppBarDock _appBar;
        private HwndSource _hwndSource;
        private IntPtr _hwnd;
        private int _appBarCallbackMessage;

        private bool _dockShown = true;
        private bool _suppressedByFullscreen;
        private bool _closing;
        private bool _hiddenByTray;
        private bool _keepShownUntilHover;
        private int _iconSize = AppSettings.DefaultIconSize;
        private DateTime _fullscreenSince = DateTime.MinValue;
        private bool _slideHides;
        private int _modalDepth;
        private int _popupCount;
        private DateTime _hideDeadline = DateTime.MaxValue;
        private ScreenFit.Area _area;
        private bool _neighbour;
        private readonly DragReorder _moduleOrder;
        private readonly DragReorder _pinOrder;
        private Color _iconColor;
        private Brush _iconBrush = FallbackTextBrush;

        private int _currentLeft;
        private int _currentTop;
        private int _currentWidth;
        private int _currentHeight;
        private int _slideStartLeft;
        private int _slideTargetLeft;
        private int _slideTop;
        private int _slideWidth;
        private int _slideHeight;
        private DateTime _slideStarted;

        internal MainWindow(DockServices services)
        {
            InitializeComponent();

            _services = services;
            _settings = services?.Settings ?? SettingsStore.Load();
            _modules = services?.Modules;

            _iconColor = ParseIconColor(_settings.IconColor);
            _iconBrush = CreateFrozenBrush(_iconColor);
            _moduleOrder = new DragReorder(ModulesPanel, ItemScroller, OnDragging, OnModuleMoved);
            _pinOrder = new DragReorder(AppsPanel, ItemScroller, OnDragging, OnPinMoved);
            CaptureDefaultDockLook();
            DockPlace.Use(_settings);
            ApplyDockSide();
            ApplyDockWidth();
            ApplyDockColor(_settings.DockColor);
            RebuildButtons();
            RebuildModuleButtons();

            if (_modules != null)
            {
                _modules.DockItemsChanged += RebuildModuleButtons;
                _modules.PopupCountChanged += OnPopupCountChanged;
                _modules.PanelsChanged += UpdateActiveIndicators;
            }

            _hoverTimer = new DispatcherTimer(DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromMilliseconds(110),
            };
            _hoverTimer.Tick += OnHoverTick;

            _slideTimer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(16),
            };
            _slideTimer.Tick += OnSlideTick;

            Loaded += OnLoaded;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            _hwnd = new WindowInteropHelper(this).Handle;

            long exStyle = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE,
                new IntPtr(exStyle | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE));

            int noRound = NativeMethods.DWMWCP_DONOTROUND;
            NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref noRound, sizeof(int));

            _appBarCallbackMessage = NativeMethods.RegisterWindowMessage("RightDock_AppBarCallback");
            _hwndSource = HwndSource.FromHwnd(_hwnd);
            _hwndSource.AddHook(WndProc);
            _appBar = new AppBarDock(_hwnd, _appBarCallbackMessage)
            {
                Width = AppSettings.NormalizeDockWidth(_settings.DockWidth),
            };
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            LocateDock();

            if (_appBar.Reserve(_area, DockPlace.OnLeft))
            {
                NativeMethods.RECT r = _appBar.ReservedRect;
                PlaceWindow(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
                _dockShown = true;
                if (_settings.AutoHide) _hideDeadline = DateTime.UtcNow.AddMilliseconds(1600);

                NativeMethods.RECT monitor = _area.Monitor;
                Services.Log.Info("Dock placed: DPI " + Math.Round(_area.Scale * 100) + "%, monitor "
                    + monitor.Left + "," + monitor.Top + " " + (monitor.Right - monitor.Left) + "x"
                    + (monitor.Bottom - monitor.Top) + ", dock " + r.Left + "," + r.Top + " "
                    + (r.Right - r.Left) + "x" + (r.Bottom - r.Top) + ".");
            }

            _hoverTimer.Start();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            _closing = true;
            _hoverTimer.Stop();
            _slideTimer.Stop();
            _appBar?.Unregister();

            if (_modules != null)
            {
                _modules.DockItemsChanged -= RebuildModuleButtons;
                _modules.PopupCountChanged -= OnPopupCountChanged;
                _modules.PanelsChanged -= UpdateActiveIndicators;
                _modules.CloseAllPanels();
            }

            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
                _hwndSource = null;
            }
            base.OnClosed(e);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == _appBarCallbackMessage)
            {
                switch (wParam.ToInt32())
                {
                    case NativeMethods.ABN_POSCHANGED:
                        if (!WithinRecentReserve()) RefreshGeometry();
                        break;
                    case NativeMethods.ABN_FULLSCREENAPP:
                        OnFullscreenChanged(lParam != IntPtr.Zero);
                        break;
                }

                handled = true;
                return IntPtr.Zero;
            }

            if (msg == NativeMethods.WM_DISPLAYCHANGE)
            {
                RefreshGeometry();
            }
            else if (msg == NativeMethods.WM_DPICHANGED)
            {
                // Once more after WPF resized the window for the new scaling by itself.
                RefreshGeometry();
                Dispatcher.BeginInvoke(new Action(RefreshGeometry));
            }
            else if (msg == NativeMethods.WM_POWERBROADCAST)
            {
                int reason = wParam.ToInt32();
                if (reason == NativeMethods.PBT_APMRESUMEAUTOMATIC
                    || reason == NativeMethods.PBT_APMRESUMESUSPEND)
                {
                    Services.Log.Info("System resumed; reconciling scheduled work.");
                    _services?.Scheduler.Reconcile();
                    RefreshGeometry();
                }
            }
            else if (msg == NativeMethods.WM_TIMECHANGE)
            {
                Services.Log.Info("System clock changed; reconciling scheduled work.");
                _services?.Scheduler.Reconcile();
            }

            return IntPtr.Zero;
        }

        private bool WithinRecentReserve()
        {
            if (_appBar == null) return false;
            long elapsed = Stopwatch.GetTimestamp() - _appBar.LastReserveTicks;
            return elapsed * 1000.0 / Stopwatch.Frequency < 250.0;
        }

        /// <summary>
        /// Reads the dock's monitor afresh. Its scaling can change while the dock is hidden, and
        /// the monitor itself can be unplugged.
        /// </summary>
        private void LocateDock()
        {
            _area = DockPlace.Area();
            _neighbour = DockPlace.HasNeighbour(_area.Monitor,
                ScreenFit.Screens().Select(screen => screen.Area.Monitor), DockPlace.OnLeft);
        }

        private void RefreshGeometry()
        {
            if (_closing || _appBar == null) return;

            LocateDock();
            if (_dockShown)
            {
                if (!_appBar.Reserve(_area, DockPlace.OnLeft)) return;
                NativeMethods.RECT r = _appBar.ReservedRect;
                SlideTo(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, hides: false, animate: false);
            }
            else if (!_hiddenByTray)
            {
                // Wait past the edge as it is now, not where it was.
                _slideTimer.Stop();
                int width = HiddenWidth;
                PlaceWindow(HiddenLeft(width), _area.Monitor.Top, width, _area.Monitor.Bottom - _area.Monitor.Top);
                CompleteHide();
            }
        }

        private int HiddenWidth => _currentWidth > 0 ? _currentWidth : (int)Math.Round(_appBar.Width * _area.Scale);

        private int HiddenLeft(int width)
        {
            return DockPlace.OnLeft ? _area.Monitor.Left - width : _area.Monitor.Right;
        }

        /// <summary>The line, the marker of an open panel and the tooltips face the middle of the screen.</summary>
        private void ApplyDockSide()
        {
            bool left = DockPlace.OnLeft;
            DockShell.BorderThickness = left ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0);
            Resources["Dock.IndicatorSide"] = left ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            foreach (Button button in new[] { AddButton, SettingsButton, MinimizeButton, CloseButton })
            {
                ToolTipService.SetPlacement(button, TooltipSide);
            }
        }

        private static PlacementMode TooltipSide => DockPlace.OnLeft ? PlacementMode.Right : PlacementMode.Left;

        /// <summary>Another side or monitor was chosen in Settings: move there at once.</summary>
        private void OnDockPlaceChanged()
        {
            _slideTimer.Stop();
            _appBar.Unregister();
            DockPlace.Use(_settings);
            ApplyDockSide();
            ApplyDockWidth();
            RebuildButtons();
            RebuildModuleButtons();
            _dockShown = true;
            RefreshGeometry();
        }

        private void OnFullscreenChanged(bool isFullscreen)
        {
            Services.Log.Info("Fullscreen suppression: " + isFullscreen);
            _suppressedByFullscreen = isFullscreen;
            _fullscreenSince = isFullscreen ? DateTime.UtcNow : DateTime.MinValue;
            _keepShownUntilHover = false;

            if (isFullscreen)
            {
                HideDock();
            }
            else
            {
                _hideDeadline = DateTime.UtcNow.AddMilliseconds(HideDelayMs);
            }
        }

        private void OnHoverTick(object sender, EventArgs e)
        {
            if (_closing || _hiddenByTray || _modalDepth > 0 || _popupCount > 0) return;
            if (_services?.ScreenText.IsOpen == true) return;

            if (_suppressedByFullscreen)
            {
                bool settled = (DateTime.UtcNow - _fullscreenSince).TotalMilliseconds > 700;
                if (!settled || IsFullscreenOnDockMonitor())
                {
                    if (_dockShown) HideDock();
                    return;
                }

                Services.Log.Info("Fullscreen app ended; releasing dock suppression.");
                _suppressedByFullscreen = false;
            }

            if (!_settings.AutoHide)
            {
                _hideDeadline = DateTime.MaxValue;
                if (!_dockShown) ShowDock();
                return;
            }

            NativeMethods.RECT monitor = _area.Monitor;
            if (monitor.Right == monitor.Left) return;
            if (!NativeMethods.GetCursorPos(out NativeMethods.POINT pt)) return;

            bool inBand = pt.Y >= monitor.Top && pt.Y < monitor.Bottom;
            bool atEdge = DockPlace.AtEdge(monitor, pt, DockPlace.OnLeft, EdgeRevealPixels);
            bool overDock = _dockShown && inBand
                && pt.X >= _currentLeft - RevealMargin
                && pt.X <= _currentLeft + _currentWidth + RevealMargin
                && pt.Y >= _currentTop - RevealMargin
                && pt.Y <= _currentTop + _currentHeight + RevealMargin;

            bool wantShow = atEdge || overDock;

            if (_keepShownUntilHover)
            {
                if (!wantShow)
                {
                    _hideDeadline = DateTime.MaxValue;
                    return;
                }

                _keepShownUntilHover = false;
            }

            if (wantShow)
            {
                _hideDeadline = DateTime.MaxValue;
                if (!_dockShown) ShowDock();
            }
            else if (_dockShown)
            {
                if (_hideDeadline == DateTime.MaxValue) _hideDeadline = DateTime.UtcNow.AddMilliseconds(HideDelayMs);
                if (DateTime.UtcNow >= _hideDeadline) HideDock();
            }
        }

        private void ShowDock()
        {
            if (_dockShown) return;
            if (!_appBar.Reserve(_area, DockPlace.OnLeft)) return;

            _dockShown = true;
            _hideDeadline = DateTime.MaxValue;

            NativeMethods.RECT r = _appBar.ReservedRect;
            SlideTo(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, hides: false, animate: true);
        }

        private void HideDock()
        {
            if (!_dockShown) return;

            _dockShown = false;
            _hideDeadline = DateTime.MaxValue;

            int width = HiddenWidth;
            int top = _currentHeight > 0 ? _currentTop : _area.Monitor.Top;
            int height = _currentHeight > 0 ? _currentHeight : _area.Monitor.Bottom - _area.Monitor.Top;

            SlideTo(HiddenLeft(width), top, width, height, hides: true, animate: true);
        }

        private void PlaceWindow(int left, int top, int width, int height)
        {
            if (width <= 0 || height <= 0) return;

            _currentLeft = left;
            _currentTop = top;
            _currentWidth = width;
            _currentHeight = height;

            // With another monitor past the edge the window ends at the edge instead, and the
            // dock keeps its width inside it, so it still looks as if it slides away.
            int right = left + width;
            if (_neighbour)
            {
                left = Math.Max(left, _area.Monitor.Left);
                right = Math.Min(right, _area.Monitor.Right);
            }

            bool cut = right - left < width;
            DockShell.Width = cut ? _appBar.Width : double.NaN;
            DockShell.HorizontalAlignment = !cut ? HorizontalAlignment.Stretch
                : DockPlace.OnLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left;

            if (right <= left)
            {
                NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0, NativeMethods.SWP_NOACTIVATE
                    | NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_HIDEWINDOW);
                return;
            }

            NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, left, top, right - left, height,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
        }

        private void SlideTo(int targetLeft, int top, int width, int height, bool hides, bool animate)
        {
            _slideHides = hides;
            _slideTop = top;
            _slideWidth = width;
            _slideHeight = height;

            if (!animate)
            {
                _slideTimer.Stop();
                PlaceWindow(targetLeft, top, width, height);
                if (hides && !_dockShown) CompleteHide();
                return;
            }

            _slideStartLeft = _currentWidth > 0 ? _currentLeft : targetLeft;
            _slideTargetLeft = targetLeft;
            _slideStarted = DateTime.UtcNow;

            _slideTimer.Stop();
            _slideTimer.Start();
        }

        private void OnSlideTick(object sender, EventArgs e)
        {
            double t = (DateTime.UtcNow - _slideStarted).TotalMilliseconds / SlideMs;
            if (t >= 1) t = 1;

            double eased = 1 - Math.Pow(1 - t, 3);
            int left = _slideStartLeft + (int)Math.Round((_slideTargetLeft - _slideStartLeft) * eased);
            PlaceWindow(left, _slideTop, _slideWidth, _slideHeight);

            if (t >= 1)
            {
                _slideTimer.Stop();
                if (_slideHides && !_dockShown) CompleteHide();
            }
        }

        private void CompleteHide()
        {
            _appBar?.Unregister();
        }

        private bool IsFullscreenOnDockMonitor()
        {
            return ScreenFit.IsFullscreenAppOn(_area.Handle);
        }

        // ---- Dock width --------------------------------------------------------------------

        /// <summary>Sizes the buttons, icons and dividers for the chosen dock width.</summary>
        private void ApplyDockWidth()
        {
            int width = AppSettings.NormalizeDockWidth(_settings.DockWidth);
            int button = AppSettings.DockButtonSize(width);
            double gap = (width - button) / 2.0;

            _iconSize = AppSettings.FitIconSize(_settings.IconSize, width);
            Resources["Dock.ButtonSize"] = (double)button;
            double outside = -Math.Min(4, gap - 1);
            Resources["Dock.IndicatorMargin"] = DockPlace.OnLeft
                ? new Thickness(0, 0, outside, 0)
                : new Thickness(outside, 0, 0, 0);

            double inset = Math.Min(11, Math.Round(width * 0.22));
            ModulesDivider.Margin = new Thickness(inset, 8, inset, 8);
            BottomDivider.Margin = new Thickness(inset, 0, inset, 8);
            if (_appBar != null) _appBar.Width = width;
        }

        private void OnDockWidthChanged()
        {
            ApplyDockWidth();
            RebuildButtons();
            RebuildModuleButtons();
            RefreshGeometry();
        }

        /// <summary>Opens a dialog right beside the dock, inside the usable part of its screen.</summary>
        private void PlaceBesideDock(Window window)
        {
            ScreenFit.Area area = DockPlace.Area();
            window.MaxHeight = area.Height - 12;
            window.MaxWidth = area.Width - 12;
            window.Loaded += (_, __) => ScreenFit.Place(window, area, () =>
            {
                double dockLeft = (_currentLeft - area.Work.Left) / area.Scale;
                double left = DockPlace.OnLeft
                    ? dockLeft + _currentWidth / area.Scale + 4
                    : dockLeft - window.ActualWidth - 4;
                ScreenFit.MoveTo(window, area, left, (area.Height - window.ActualHeight) / 2);
            });
        }

        private void RebuildButtons()
        {
            AppsPanel.Children.Clear();

            foreach (Pin pin in _pins)
            {
                var button = new Button
                {
                    Style = (Style)FindResource("DockButton"),
                    ToolTip = pin.Name,
                    Margin = new Thickness(0, 2, 0, 2),
                };
                ToolTipService.SetPlacement(button, TooltipSide);
                AutomationProperties.SetName(button, pin.Name);
                _pinOrder.Attach(button);

                button.Content = BuildPinVisual(pin);

                Pin captured = pin;
                button.Click += (_, __) => Launch(captured);
                button.ContextMenu = BuildAppMenu(captured);

                AppsPanel.Children.Add(button);
            }
        }

        private void RebuildModuleButtons()
        {
            ModulesPanel.Children.Clear();
            _moduleButtons.Clear();

            List<ModuleEntry> entries = _modules?.GetDockEntries() ?? new List<ModuleEntry>();

            foreach (ModuleEntry entry in entries)
            {
                var button = new Button
                {
                    Style = (Style)FindResource("DockButton"),
                    ToolTip = entry.Module.Name,
                    Margin = new Thickness(0, 2, 0, 2),
                };
                ToolTipService.SetPlacement(button, TooltipSide);
                AutomationProperties.SetName(button, entry.Module.Name);
                _moduleOrder.Attach(button);

                string iconKey = string.IsNullOrWhiteSpace(entry.State.IconKey)
                    ? entry.Module.IconKey
                    : entry.State.IconKey;
                Brush iconBrush = string.IsNullOrWhiteSpace(entry.State.IconColor)
                    ? _iconBrush
                    : CreateFrozenBrush(ParseIconColor(entry.State.IconColor));
                int iconSize = entry.State.IconSize > 0
                    ? AppSettings.FitIconSize(entry.State.IconSize, _settings.DockWidth)
                    : _iconSize;

                FrameworkElement icon = IconRepository.CreateIconElement(iconKey, iconSize, iconBrush);
                button.Content = icon ?? (object)new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(entry.Module.Name)
                        ? "?"
                        : entry.Module.Name.Substring(0, 1).ToUpperInvariant(),
                    FontSize = Math.Max(12, Math.Round(iconSize * 0.62)),
                    FontWeight = FontWeights.SemiBold,
                    Foreground = FallbackTextBrush,
                };

                ModuleEntry captured = entry;
                button.Click += (_, __) => _modules.ToggleCompact(captured, button);
                button.ContextMenu = BuildModuleMenu(captured, button);

                _moduleButtons[entry] = button;
                ModulesPanel.Children.Add(button);
            }

            ModulesDivider.Visibility = entries.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateActiveIndicators();
        }

        // ---- Order -------------------------------------------------------------------------

        /// <summary>The dock stays where it is while one of its buttons is being dragged.</summary>
        private void OnDragging(bool dragging)
        {
            _modalDepth = Math.Max(0, _modalDepth + (dragging ? 1 : -1));
        }

        private void OnPinMoved(int from, int to)
        {
            DragReorder.Move(_pins, from, to);
            PinStore.Save(_pins);
            RebuildButtons();
        }

        private void OnModuleMoved(int from, int to)
        {
            List<ModuleEntry> entries = _modules?.GetDockEntries();
            if (entries != null && from < entries.Count) _modules.MoveInDock(entries[from].Module.Id, to);
        }

        /// <summary>"Move up" and "Move down", for those who would rather not drag.</summary>
        private static void AddMoveItems(ContextMenu menu, int index, int count, Action<int, int> move)
        {
            var up = new MenuItem { Header = "Move up", IsEnabled = index > 0 };
            up.Click += (_, __) => move(index, index - 1);
            var down = new MenuItem { Header = "Move down", IsEnabled = index < count - 1 };
            down.Click += (_, __) => move(index, index + 1);
            menu.Items.Add(up);
            menu.Items.Add(down);
        }

        private void UpdateActiveIndicators()
        {
            if (_modules == null) return;

            foreach (KeyValuePair<ModuleEntry, Button> pair in _moduleButtons)
            {
                pair.Value.Tag = _modules.IsPanelOpen(pair.Key) ? "active" : null;
            }
        }

        private ContextMenu BuildModuleMenu(ModuleEntry entry, Button anchor)
        {
            var openItem = new MenuItem { Header = "Open" };
            openItem.Click += (_, __) => _modules.ToggleCompact(entry, anchor);

            var customizeItem = new MenuItem { Header = "Customize icon…" };
            customizeItem.Click += (_, __) => ShowSettings(entry.Module.Id);

            var hideItem = new MenuItem { Header = "Hide from dock" };
            hideItem.Click += (_, __) => _modules.SetVisible(entry.Module.Id, false);

            var menu = new ContextMenu();
            menu.Items.Add(openItem);
            menu.Items.Add(customizeItem);
            List<ModuleEntry> entries = _modules.GetDockEntries();
            AddMoveItems(menu, entries.IndexOf(entry), entries.Count, OnModuleMoved);
            menu.Items.Add(hideItem);
            menu.Opened += (_, __) => _modalDepth++;
            menu.Closed += (_, __) => _modalDepth = Math.Max(0, _modalDepth - 1);
            return menu;
        }

        private void OnPopupCountChanged(int count)
        {
            _popupCount = count;

            if (count > 0)
            {
                _hideDeadline = DateTime.MaxValue;
            }
            else if (_settings.AutoHide && _dockShown)
            {
                _hideDeadline = DateTime.UtcNow.AddMilliseconds(HideDelayMs);
            }
        }

        private UIElement BuildPinVisual(Pin pin)
        {
            string key = IconRepository.ResolveKey(pin.Icon);
            if (key != IconCatalog.AppIconKey)
            {
                UIElement lineIcon = IconRepository.CreateIconElement(key, _iconSize, _iconBrush);
                if (lineIcon != null) return lineIcon;
            }

            ImageSource icon = Icons.Load(pin.Path);
            if (icon != null)
            {
                var image = new Image
                {
                    Source = icon,
                    Width = _iconSize,
                    Height = _iconSize,
                    Stretch = Stretch.Uniform,
                };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                return image;
            }

            string label = string.IsNullOrWhiteSpace(pin.Name)
                ? "?"
                : pin.Name.Substring(0, 1).ToUpperInvariant();

            return new TextBlock
            {
                Text = label,
                FontSize = Math.Max(12, Math.Round(_iconSize * 0.62)),
                FontWeight = FontWeights.SemiBold,
                Foreground = FallbackTextBrush,
            };
        }

        private ContextMenu BuildAppMenu(Pin pin)
        {
            var changeItem = new MenuItem { Header = "Change icon…" };
            changeItem.Click += (_, __) => ChangeIcon(pin);

            var removeItem = new MenuItem { Header = "Remove from dock" };
            removeItem.Click += (_, __) => RemovePin(pin);

            var menu = new ContextMenu();
            menu.Items.Add(changeItem);
            AddMoveItems(menu, _pins.IndexOf(pin), _pins.Count, OnPinMoved);
            menu.Items.Add(removeItem);
            menu.Opened += (_, __) => _modalDepth++;
            menu.Closed += (_, __) => _modalDepth = Math.Max(0, _modalDepth - 1);
            return menu;
        }

        private void ChangeIcon(Pin pin)
        {
            ImageSource appIcon = Icons.Load(pin.Path);

            var picker = new IconPickerWindow(pin.Icon, pin.Name, appIcon, _iconColor)
            {
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.Manual,
            };
            PlaceBesideDock(picker);

            _modalDepth++;
            try
            {
                if (picker.ShowDialog() == true)
                {
                    pin.Icon = picker.SelectedKey;
                    PinStore.Save(_pins);
                    RebuildButtons();
                }
            }
            finally
            {
                _modalDepth = Math.Max(0, _modalDepth - 1);
            }
        }

        private void RemovePin(Pin pin)
        {
            _pins.Remove(pin);
            PinStore.Save(_pins);
            RebuildButtons();
        }

        private void AddButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Add app to dock",
                Filter = "Apps and shortcuts (*.exe;*.lnk;*.bat;*.cmd;*.msc;*.appref-ms)|*.exe;*.lnk;*.bat;*.cmd;*.msc;*.appref-ms|All files (*.*)|*.*",
                Multiselect = true,
                CheckFileExists = true,
            };

            _modalDepth++;
            bool? result;
            try
            {
                result = dialog.ShowDialog(this);
            }
            finally
            {
                _modalDepth = Math.Max(0, _modalDepth - 1);
            }

            if (result != true) return;

            foreach (string path in dialog.FileNames)
            {
                if (_pins.Exists(p => string.Equals(p.Path, path, StringComparison.OrdinalIgnoreCase)))
                    continue;

                _pins.Add(new Pin
                {
                    Name = Path.GetFileNameWithoutExtension(path),
                    Path = path,
                });
            }

            PinStore.Save(_pins);
            RebuildButtons();
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            ShowSettings(null);
        }

        private void ShowSettings(string moduleId)
        {
            if (_services == null) return;

            var settings = new SettingsWindow(_services)
            {
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.Manual,
                InitialModuleId = moduleId,
            };
            PlaceBesideDock(settings);

            settings.AutoHideChanged += enabled =>
            {
                if (enabled)
                {
                    _hideDeadline = _dockShown
                        ? DateTime.UtcNow.AddMilliseconds(HideDelayMs)
                        : DateTime.MaxValue;
                }
                else
                {
                    _hideDeadline = DateTime.MaxValue;
                    if (!_dockShown) ShowDock();
                }
            };

            settings.IconColorChanged += color =>
            {
                _iconColor = color;
                _iconBrush = CreateFrozenBrush(color);
                RebuildButtons();
                RebuildModuleButtons();
            };

            settings.DockColorChanged += ApplyDockColor;
            settings.DockWidthChanged += OnDockWidthChanged;
            settings.DockPlaceChanged += OnDockPlaceChanged;

            settings.IconSizeChanged += size =>
            {
                _iconSize = AppSettings.FitIconSize(size, _settings.DockWidth);
                RebuildButtons();
                RebuildModuleButtons();
            };

            _modalDepth++;
            try
            {
                settings.ShowDialog();
            }
            finally
            {
                _modalDepth = Math.Max(0, _modalDepth - 1);
            }
        }

        // ---- Dock color -------------------------------------------------------------------

        private Brush _defaultDockBackground;
        private Brush _defaultDockLine;
        private readonly Dictionary<TextBlock, Brush> _defaultGlyphBrushes = new Dictionary<TextBlock, Brush>();

        private void CaptureDefaultDockLook()
        {
            _defaultDockBackground = DockShell.Background;
            _defaultDockLine = DockShell.BorderBrush;
            foreach (Button button in new[] { AddButton, SettingsButton, MinimizeButton, CloseButton })
            {
                if (button.Content is TextBlock glyph) _defaultGlyphBrushes[glyph] = glyph.Foreground;
            }
        }

        /// <summary>Paints the dock in "#RRGGBB" (a soft top-to-bottom shade of it), or the default navy.</summary>
        private void ApplyDockColor(string hex)
        {
            if (!AppSettings.IsHexColor(hex))
            {
                SetDockLook(_defaultDockBackground, _defaultDockLine, null);
                return;
            }

            Color top = (Color)ColorConverter.ConvertFromString(hex);
            Color bottom = Mix(top, Colors.Black, 0.22);
            var background = new LinearGradientBrush(top, bottom, new Point(0, 0), new Point(0, 1));
            background.Freeze();

            // Lines and the bottom glyphs need contrast on light colors as well as dark ones.
            bool light = 0.299 * top.R + 0.587 * top.G + 0.114 * top.B > 150;
            Brush line = CreateFrozenBrush(light ? Mix(top, Colors.Black, 0.18) : Mix(top, Colors.White, 0.10));
            Brush glyph = light ? CreateFrozenBrush(Color.FromRgb(0x2A, 0x31, 0x3C)) : null;
            SetDockLook(background, line, glyph);
        }

        private void SetDockLook(Brush background, Brush line, Brush glyph)
        {
            DockShell.Background = background;
            DockShell.BorderBrush = line;
            ModulesDivider.Background = line;
            BottomDivider.Background = line;
            foreach (KeyValuePair<TextBlock, Brush> pair in _defaultGlyphBrushes)
            {
                pair.Key.Foreground = glyph ?? pair.Value;
            }
        }

        private static Color Mix(Color from, Color to, double amount)
        {
            return Color.FromRgb(
                (byte)Math.Round(from.R + (to.R - from.R) * amount),
                (byte)Math.Round(from.G + (to.G - from.G) * amount),
                (byte)Math.Round(from.B + (to.B - from.B) * amount));
        }

        internal bool IsDockVisible => IsVisible && _dockShown;

        internal bool CanHideToTray => !_hiddenByTray && _modalDepth == 0;

        internal void MinimizeToTray()
        {
            if (_closing || !CanHideToTray) return;

            _hiddenByTray = true;
            _keepShownUntilHover = false;
            _dockShown = false;
            _hideDeadline = DateTime.MaxValue;
            _slideTimer.Stop();
            _modules?.ClosePopups();
            _appBar?.Unregister();
            Hide();
        }

        internal void RestoreFromTray()
        {
            if (_closing) return;

            if (_suppressedByFullscreen)
            {
                if (IsFullscreenOnDockMonitor())
                {
                    Services.Log.Info("Tray restore skipped; a fullscreen app is active.");
                    return;
                }

                _suppressedByFullscreen = false;
            }

            _hiddenByTray = false;
            if (!IsVisible) Show();

            if (!_dockShown) ShowDock();
            if (!_dockShown) return;

            _keepShownUntilHover = true;
            _hideDeadline = DateTime.MaxValue;
        }

        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            MinimizeToTray();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Launch(Pin pin)
        {
            try
            {
                var startInfo = new ProcessStartInfo(pin.Path) { UseShellExecute = true };
                string directory = Path.GetDirectoryName(pin.Path);
                if (!string.IsNullOrEmpty(directory)) startInfo.WorkingDirectory = directory;

                Process.Start(startInfo);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not start \"{pin.Name}\".\n\n{ex.Message}",
                    "Right Dock", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static Color ParseIconColor(string value)
        {
            try
            {
                if (ColorConverter.ConvertFromString(value) is Color parsed)
                {
                    return Color.FromRgb(parsed.R, parsed.G, parsed.B);
                }
            }
            catch
            {
                // Fall through to the default color.
            }

            return DefaultIconColor;
        }

        private static Brush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
