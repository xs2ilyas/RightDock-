using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using RightDock.Data;
using RightDock.Modules;
using RightDock.Modules.Focus;
using RightDock.Services;

namespace RightDock
{
    public partial class SettingsWindow : Window
    {
        public event Action<bool> AutoHideChanged;
        public event Action<Color> IconColorChanged;
        public event Action<int> IconSizeChanged;
        public event Action<string> DockColorChanged;
        public event Action DockWidthChanged;

        /// <summary>The dock belongs on another side or monitor now.</summary>
        public event Action DockPlaceChanged;

        /// <summary>Dock background presets; the first (null) is the built-in navy gradient.</summary>
        private static readonly (string Hex, string Name)[] DockPresets =
        {
            (null, "Default navy"),
            ("#1B1E24", "Graphite"),
            ("#0F1C33", "Midnight blue"),
            ("#0D2621", "Deep green"),
            ("#22152E", "Plum"),
            ("#2B1418", "Wine"),
            ("#2C333F", "Slate"),
            ("#000000", "Black"),
        };

        private static readonly Color DefaultDockSwatch = Color.FromRgb(0x12, 0x17, 0x21);

        private static readonly Color[] Presets =
        {
            Color.FromRgb(0xC3, 0xCA, 0xD6),
            Color.FromRgb(0xF4, 0xF6, 0xFA),
            Color.FromRgb(0x1F, 0xD8, 0xA0),
            Color.FromRgb(0x5A, 0xB0, 0xF2),
            Color.FromRgb(0xA8, 0x8B, 0xEB),
            Color.FromRgb(0xE6, 0xC8, 0x4F),
            Color.FromRgb(0xF2, 0x99, 0x4A),
            Color.FromRgb(0xEF, 0x6B, 0x6B),
            Color.FromRgb(0xE5, 0x6B, 0xA8),
            Color.FromRgb(0x7D, 0x87, 0x98),
        };

        private readonly DockServices _services;
        private readonly AppSettings _settings;
        private readonly ModuleManager _modules;
        private readonly List<Button> _swatchButtons = new List<Button>();
        private Button _customSwatch;
        private readonly List<Button> _dockSwatchButtons = new List<Button>();
        private Button _dockCustomSwatch;
        private Brush _iconBrush;
        private Color _currentColor;
        private readonly DataBackupService _backup;
        private readonly IReadOnlyList<SoundOption> _soundOptions = SoundService.Options;
        private string _diagnostics;
        private string _expandedModuleId;
        private bool _loading = true;

        internal SettingsWindow(DockServices services)
        {
            InitializeComponent();

            _services = services;
            _settings = services.Settings;
            _modules = services.Modules;
            _backup = services.Backup;
            _currentColor = ParseColor(_settings.IconColor, Presets[0]);
            _iconBrush = CreateFrozenBrush(_currentColor);

            BuildSwatches();
            BuildDockSwatches();
            BuildSoundPickers();
            BuildIconSizePicker();
            BuildDockWidthPicker();
            BuildPlacePicker();
            BuildShortcutPickers();
            RebuildModulesPage();
            SelectTab(0);

            AutoHideToggle.IsChecked = _settings.AutoHide;
            NotificationsToggle.IsChecked = _settings.NotificationsEnabled;
            StartupToggle.IsChecked = StartupRegistration.IsEnabled();
            StartupPathRun.Text = StartupRegistration.ExecutablePath;

            DataPathText.Text = _services.Data.Path;
            AboutText.Text = "RightDock " + DataBackupService.AppVersion + ", .NET " + Environment.Version.Major + ", database version "
                + _services.Data.SchemaVersion;
            RefreshDataSummary();

            AutoHideToggle.Checked += AutoHideToggled;
            AutoHideToggle.Unchecked += AutoHideToggled;
            PillToggle.IsChecked = _settings.ClipboardPillEnabled;
            PillToggle.Checked += PillToggled;
            PillToggle.Unchecked += PillToggled;
            UpdatePillHint();
            FocusAskToggle.IsChecked = _settings.FocusAskNext;
            FocusAskToggle.Checked += FocusAskToggled;
            FocusAskToggle.Unchecked += FocusAskToggled;
            NotificationsToggle.Checked += NotificationsToggled;
            NotificationsToggle.Unchecked += NotificationsToggled;
            StartupToggle.Checked += StartupToggled;
            StartupToggle.Unchecked += StartupToggled;

            AutoBackupToggle.IsChecked = _settings.AutoBackupEnabled;
            AutoBackupToggle.Checked += AutoBackupToggled;
            AutoBackupToggle.Unchecked += AutoBackupToggled;
            _services.BackupRan += OnBackupRan;
            Closed += (_, __) => _services.BackupRan -= OnBackupRan;
            RefreshAutoBackup();

            KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) Close();
            };

            HeaderBar.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed) DragMove();
            };

            _loading = false;
        }

        internal string InitialModuleId
        {
            get => _expandedModuleId;
            set
            {
                if (string.IsNullOrWhiteSpace(value)) return;

                _expandedModuleId = value;
                RebuildModulesPage();
                SelectTab(2);
            }
        }

        // ---- Icon size and dock width ----------------------------------------------------

        private void BuildIconSizePicker()
        {
            IconSizeStepper.Setup(AppSettings.MinCustomIconSize, AppSettings.MaxCustomIconSize, "icon size");
            IconSizeStepper.ValueChanged += ApplyIconSize;
            BuildSizePicker(IconSizeCombo, IconSizeStepper, CustomSizeHint, AppSettings.IconSizeOptions,
                IconSizeLabel, () => AppSettings.NormalizeIconSize(_settings.IconSize), ApplyIconSize);
        }

        private void BuildDockWidthPicker()
        {
            DockWidthStepper.Setup(AppSettings.MinDockWidth, AppSettings.MaxDockWidth, "dock width");
            DockWidthStepper.ValueChanged += ApplyDockWidth;
            BuildSizePicker(DockWidthCombo, DockWidthStepper, DockWidthHint, AppSettings.DockWidthOptions,
                width => width + " px" + (width == AppSettings.DefaultDockWidth ? " (default)" : string.Empty),
                () => AppSettings.NormalizeDockWidth(_settings.DockWidth), ApplyDockWidth);
        }

        /// <summary>A list of ready sizes plus "Custom…", which opens the number stepper.</summary>
        private static void BuildSizePicker(ComboBox combo, SizeStepper stepper, UIElement hint, int[] options,
            Func<int, string> label, Func<int> current, Action<int> apply)
        {
            foreach (int option in options) combo.Items.Add(label(option));
            int customIndex = combo.Items.Add("Custom…");

            void ShowCustom(bool show)
            {
                stepper.Value = current();
                stepper.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                hint.Visibility = stepper.Visibility;
            }

            int index = Array.IndexOf(options, current());
            combo.SelectedIndex = index < 0 ? customIndex : index;
            ShowCustom(index < 0);

            combo.SelectionChanged += (_, __) =>
            {
                // Custom starts from the current size; the stepper takes it from there.
                bool custom = combo.SelectedIndex == customIndex;
                if (!custom && combo.SelectedIndex >= 0) apply(options[combo.SelectedIndex]);
                ShowCustom(custom);
            };
        }

        private void ApplyIconSize(int size)
        {
            size = AppSettings.NormalizeIconSize(size);
            if (size == _settings.IconSize) return;

            _settings.IconSize = size;
            SettingsStore.Save(_settings);
            IconSizeChanged?.Invoke(size);
        }

        private void ApplyDockWidth(int width)
        {
            width = AppSettings.NormalizeDockWidth(width);
            if (width == _settings.DockWidth) return;

            _settings.DockWidth = width;
            SettingsStore.Save(_settings);
            DockWidthChanged?.Invoke();
        }

        // ---- Side, monitor and shortcuts ---------------------------------------------------

        private List<ScreenFit.Screen> _screens;

        private void BuildPlacePicker()
        {
            ShowSide();
            FillScreens();
            ScreenCombo.SelectionChanged += ScreenChanged;

            // A monitor can come or go while this window is open.
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            Closed += (_, __) => SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        }

        private void OnDisplayChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(FillScreens));
        }

        private void FillScreens()
        {
            _screens = ScreenFit.Screens();
            int chosen = _screens.FindIndex(screen => DockPlace.Same(screen.Device, _settings.DockMonitor));

            ScreenCombo.SelectionChanged -= ScreenChanged;
            ScreenCombo.Items.Clear();
            for (int i = 0; i < _screens.Count; i++) ScreenCombo.Items.Add(DockPlace.Describe(_screens, i));
            ScreenCombo.SelectedIndex = Math.Max(0, chosen);
            ScreenCombo.IsEnabled = _screens.Count > 1;
            ScreenCombo.SelectionChanged += ScreenChanged;

            ScreenHint.Text = _settings.DockMonitor != null && chosen < 0
                ? "The screen you chose is not connected. The dock goes back to it when it is."
                : _screens.Count > 1 ? string.Empty : "Connect another screen to choose between them.";
            ScreenHint.Visibility = ScreenHint.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ScreenChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ScreenCombo.SelectedIndex < 0) return;

            // The main one is remembered as "main", whichever monitor that is later.
            ScreenFit.Screen screen = _screens[ScreenCombo.SelectedIndex];
            _settings.DockMonitor = screen.IsMain ? null : screen.Device;
            SettingsStore.Save(_settings);
            FillScreens();
            DockPlaceChanged?.Invoke();
        }

        private void Side_Click(object sender, RoutedEventArgs e)
        {
            string side = ReferenceEquals(sender, SideLeftChip) ? DockPlace.Left : DockPlace.Right;
            bool changed = side != _settings.DockSide;
            _settings.DockSide = side;
            ShowSide();
            if (!changed) return;

            SettingsStore.Save(_settings);
            DockPlaceChanged?.Invoke();
        }

        private void ShowSide()
        {
            bool left = _settings.DockSide == DockPlace.Left;
            SideLeftChip.IsChecked = left;
            SideRightChip.IsChecked = !left;
            HiddenHint.Text = "While hidden, the dock gives its space back, so maximized windows use the full width. Move the mouse to the "
                + (left ? "left" : "right") + " edge of the screen to bring it back.";
        }

        private void BuildShortcutPickers()
        {
            FillShortcuts(QuickAddCombo, ShortcutService.QuickAddOptions, _settings.QuickAddShortcut,
                key => _settings.QuickAddShortcut = key);
            FillShortcuts(ScreenTextCombo, ShortcutService.ScreenTextOptions, _settings.ScreenTextShortcut,
                key => _settings.ScreenTextShortcut = key);
            ShowTakenShortcuts();
        }

        private void FillShortcuts(ComboBox combo, ShortcutOption[] options, string current, Action<string> choose)
        {
            foreach (ShortcutOption option in options) combo.Items.Add(option.Label);
            combo.SelectedIndex = Array.IndexOf(options, ShortcutService.Find(options, current));
            combo.SelectionChanged += (_, __) =>
            {
                if (combo.SelectedIndex < 0) return;
                choose(options[combo.SelectedIndex].Key);
                SettingsStore.Save(_settings);
                _services.ApplyShortcuts();
                ShowTakenShortcuts();
            };
        }

        private void ShowTakenShortcuts()
        {
            QuickAddTaken.Visibility = _services.Shortcuts.IsTaken(ShortcutService.QuickAdd) ? Visibility.Visible : Visibility.Collapsed;
            ScreenTextTaken.Visibility = _services.Shortcuts.IsTaken(ShortcutService.ScreenText) ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---- Pill and focus message --------------------------------------------------------

        private void PillToggled(object sender, RoutedEventArgs e)
        {
            _settings.ClipboardPillEnabled = PillToggle.IsChecked == true;
            SettingsStore.Save(_settings);
            UpdatePillHint();
            _services.Clipboard?.ApplyPillSetting();
        }

        private void UpdatePillHint()
        {
            bool blocked = PillToggle.IsChecked == true && _services.Clipboard?.IsActive != true;
            PillHint.Visibility = blocked ? Visibility.Visible : Visibility.Collapsed;
        }

        private void FocusAskToggled(object sender, RoutedEventArgs e)
        {
            _settings.FocusAskNext = FocusAskToggle.IsChecked == true;
            SettingsStore.Save(_settings);
        }

        // ---- Dock color ----------------------------------------------------------------

        private void BuildDockSwatches()
        {
            foreach ((string hex, string name) in DockPresets)
            {
                string captured = hex;
                var button = new Button
                {
                    Style = (Style)FindResource("Swatch"),
                    Background = CreateFrozenBrush(hex == null ? DefaultDockSwatch : ParseColor(hex, DefaultDockSwatch)),
                    ToolTip = name,
                };
                AutomationProperties.SetName(button, name + " dock color");
                button.Click += (_, __) => ApplyDockColor(captured);

                DockSwatchPanel.Children.Add(button);
                _dockSwatchButtons.Add(button);
            }

            _dockCustomSwatch = new Button
            {
                Style = (Style)FindResource("Swatch"),
                Background = (Brush)FindResource("Rainbow"),
                ToolTip = "Custom color",
            };
            AutomationProperties.SetName(_dockCustomSwatch, "Custom dock color");
            _dockCustomSwatch.Click += (_, __) => PickDockColor();
            DockSwatchPanel.Children.Add(_dockCustomSwatch);

            UpdateDockSwatches();
        }

        private void UpdateDockSwatches()
        {
            string current = AppSettings.IsHexColor(_settings.DockColor) ? _settings.DockColor.ToUpperInvariant() : null;
            bool preset = false;
            for (int i = 0; i < DockPresets.Length; i++)
            {
                bool selected = string.Equals(DockPresets[i].Hex, current, StringComparison.OrdinalIgnoreCase);
                preset |= selected;
                SetSwatchSelected(_dockSwatchButtons[i], selected, Brushes.White);
            }

            Color customColor = ParseColor(current, DefaultDockSwatch);
            SetSwatchSelected(_dockCustomSwatch, !preset, IsLight(customColor) ? Brushes.Black : Brushes.White);
            _dockCustomSwatch.Background = preset
                ? (Brush)FindResource("Rainbow")
                : CreateFrozenBrush(customColor);

            DockColorValueText.Text = current == null
                ? "Current color   Default navy"
                : "Current color   " + current;
            ResetDockColorButton.Visibility = current == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ApplyDockColor(string hex)
        {
            string value = AppSettings.IsHexColor(hex) ? hex.ToUpperInvariant() : null;
            if (string.Equals(value, _settings.DockColor, StringComparison.OrdinalIgnoreCase)) return;

            _settings.DockColor = value;
            SettingsStore.Save(_settings);
            UpdateDockSwatches();
            DockColorChanged?.Invoke(value);
        }

        private void PickDockColor_Click(object sender, RoutedEventArgs e)
        {
            PickDockColor();
        }

        private void ResetDockColor_Click(object sender, RoutedEventArgs e)
        {
            ApplyDockColor(null);
        }

        private void PickDockColor()
        {
            Color current = ParseColor(_settings.DockColor, DefaultDockSwatch);
            using (var dialog = new System.Windows.Forms.ColorDialog
            {
                FullOpen = true,
                Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B),
            })
            {
                var owner = new Win32Window(new WindowInteropHelper(this).Handle);
                if (dialog.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK)
                {
                    ApplyDockColor(ToHex(Color.FromRgb(dialog.Color.R, dialog.Color.G, dialog.Color.B)));
                }
            }
        }

        private static string IconSizeLabel(int size)
        {
            string name = size <= AppSettings.MinIconSize ? "Small"
                : size >= AppSettings.MaxIconSize ? "Extra large"
                : size == AppSettings.DefaultIconSize ? "Medium" : "Large";
            return name + ", " + size + " px";
        }

        private void BuildSwatches()
        {
            foreach (Color color in Presets)
            {
                Color captured = color;
                var button = new Button
                {
                    Style = (Style)FindResource("Swatch"),
                    Background = new SolidColorBrush(captured),
                };
                button.Click += (_, __) => ApplyColor(captured);

                SwatchPanel.Children.Add(button);
                _swatchButtons.Add(button);
            }

            _customSwatch = new Button
            {
                Style = (Style)FindResource("Swatch"),
                Background = (Brush)FindResource("Rainbow"),
                ToolTip = "Custom color",
            };
            _customSwatch.Click += (_, __) => PickCustomColor();
            SwatchPanel.Children.Add(_customSwatch);

            UpdateSwatches();
        }

        private void UpdateSwatches()
        {
            for (int i = 0; i < Presets.Length; i++)
            {
                SetSwatchSelected(_swatchButtons[i], Presets[i] == _currentColor,
                    IsLight(Presets[i]) ? Brushes.Black : Brushes.White);
            }

            bool custom = Array.IndexOf(Presets, _currentColor) < 0;
            SetSwatchSelected(_customSwatch, custom, custom ? Brushes.Black : Brushes.White);

            ColorValueText.Text = "Current color   " + ToHex(_currentColor);
        }

        private static void SetSwatchSelected(Button button, bool selected, Brush checkBrush)
        {
            button.Tag = selected ? "1" : null;
            button.BorderBrush = selected ? Brushes.White : Brushes.Transparent;
            button.Foreground = checkBrush;
        }

        private void BuildSoundPickers()
        {
            RingtonePicker.Populate(FocusSoundCombo, _settings.FocusSound, 18);

            foreach (SoundOption option in _soundOptions)
            {
                ReminderSoundCombo.Items.Add(option.Name);
            }

            ReminderSoundCombo.SelectedIndex = SoundIndex(_settings.ReminderSound, BellSynth.DefaultReminder);

            FocusSoundCombo.SelectionChanged += FocusSoundChanged;
            ReminderSoundCombo.SelectionChanged += ReminderSoundChanged;
        }

        private int SoundIndex(string key, string fallback)
        {
            int fallbackIndex = 0;
            for (int i = 0; i < _soundOptions.Count; i++)
            {
                if (string.Equals(_soundOptions[i].Key, fallback, StringComparison.OrdinalIgnoreCase))
                {
                    fallbackIndex = i;
                }

                if (string.Equals(_soundOptions[i].Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return fallbackIndex;
        }

        private SoundOption SoundAt(int index)
        {
            return index >= 0 && index < _soundOptions.Count ? _soundOptions[index] : default;
        }

        private string SelectedSoundKey(ComboBox combo, string fallback)
        {
            SoundOption option = SoundAt(combo.SelectedIndex);
            return string.IsNullOrEmpty(option.Key) ? fallback : option.Key;
        }

        private string SoundName(string key)
        {
            foreach (SoundOption option in _soundOptions)
            {
                if (string.Equals(option.Key, key, StringComparison.OrdinalIgnoreCase)) return option.Name;
            }

            return key;
        }

        private void FocusSoundChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;

            string key = RingtonePicker.SelectedKey(FocusSoundCombo);
            if (key == null) return;

            if (RingtonePicker.IsBrowse(key))
            {
                string picked = RingtonePicker.Browse(this, _settings.FocusSound);
                _loading = true;
                try
                {
                    if (picked != null)
                    {
                        _settings.FocusSound = picked;
                        SettingsStore.Save(_settings);
                        RingtonePicker.Populate(FocusSoundCombo, picked, 18);
                    }
                    else
                    {
                        RingtonePicker.Select(FocusSoundCombo, _settings.FocusSound);
                    }
                }
                finally
                {
                    _loading = false;
                }

                if (picked == null) return;
                key = picked;
            }
            else
            {
                if (string.Equals(key, _settings.FocusSound, StringComparison.OrdinalIgnoreCase)) return;
                _settings.FocusSound = key;
                SettingsStore.Save(_settings);
            }

            _services?.Sounds?.PreviewRingtone(key);
            ReportPlayback("Focus and break ringtone set to " + Ringtones.DisplayName(key) + ".", false);
        }

        private void ReminderSoundChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;

            SoundOption option = SoundAt(ReminderSoundCombo.SelectedIndex);
            if (string.IsNullOrEmpty(option.Key) || option.Key == _settings.ReminderSound) return;

            _settings.ReminderSound = option.Key;
            SettingsStore.Save(_settings);
            _services?.Sounds?.PreviewReminder(option.Key);
            ReportPlayback("Reminder sound set to " + option.Name + ", one ring.");
        }

        private void PreviewFocusSound_Click(object sender, RoutedEventArgs e)
        {
            string key = RingtonePicker.SelectedKey(FocusSoundCombo);
            if (key == null || RingtonePicker.IsBrowse(key)) key = _settings.FocusSound;
            _services?.Sounds?.PreviewFocus(key);
            ReportPlayback("Playing " + Ringtones.DisplayName(key) + ", three rings, as at the end of a session.", false);
        }

        private void PreviewReminderSound_Click(object sender, RoutedEventArgs e)
        {
            string key = SelectedSoundKey(ReminderSoundCombo, BellSynth.DefaultReminder);
            _services?.Sounds?.PreviewReminder(key);
            ReportPlayback("Playing " + SoundName(key) + ", one ring.");
        }

        private void ReportPlayback(string message, bool followsNotifications = true)
        {
            if (followsNotifications && _settings != null && !_settings.NotificationsEnabled)
            {
                message += " Notifications are off, so live alerts stay silent.";
            }

            SetStatus(SoundStatus, message, true);
        }

        private void RebuildModulesPage()
        {
            ModulesList.Children.Clear();

            List<ModuleEntry> entries = _modules?.OrderedEntries() ?? new List<ModuleEntry>();
            ModulesEmptyText.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            foreach (ModuleEntry entry in entries)
            {
                ModulesList.Children.Add(BuildModuleRow(entry));
            }
        }

        private UIElement BuildModuleRow(ModuleEntry entry)
        {
            var row = new Grid { Margin = new Thickness(2, 0, 2, 14) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var iconHost = new ContentControl
            {
                Width = 18,
                Height = 18,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };

            FrameworkElement icon = IconRepository.CreateIconElement(
                ModuleIconKey(entry), 18, CreateFrozenBrush(ModuleColor(entry)));
            if (icon != null) iconHost.Content = icon;

            var iconTile = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(10),
                Background = Palette.Control,
                BorderBrush = Palette.Border,
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 0, 12, 0),
                Opacity = entry.State.IsEnabled ? 1.0 : 0.5,
                Child = iconHost,
            };

            row.Children.Add(iconTile);

            var text = new StackPanel { Opacity = entry.State.IsEnabled ? 1.0 : 0.55 };

            text.Children.Add(new TextBlock
            {
                Text = entry.Module.Name,
                Foreground = Palette.Text,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
            });

            if (!string.IsNullOrWhiteSpace(entry.Module.Description))
            {
                text.Children.Add(new TextBlock
                {
                    Text = entry.Module.Description,
                    Foreground = Palette.TextMuted,
                    FontSize = 10.5,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 12, 0),
                });
            }

            var links = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };

            var visibility = new Button
            {
                Style = (Style)FindResource("LinkButton"),
                Content = entry.State.IsVisible ? "Hide from dock" : "Show in dock",
                Margin = new Thickness(0, 0, 12, 0),
            };

            visibility.Click += (_, __) =>
            {
                _modules.SetVisible(entry.Module.Id, !entry.State.IsVisible);
                RebuildModulesPage();
            };

            links.Children.Add(visibility);

            bool expanded = string.Equals(_expandedModuleId, entry.Module.Id, StringComparison.OrdinalIgnoreCase);

            var customize = new Button
            {
                Style = (Style)FindResource("LinkButton"),
                Content = expanded ? "Hide icon options" : "Customize icon…",
            };

            customize.Click += (_, __) =>
            {
                _expandedModuleId = expanded ? null : entry.Module.Id;
                RebuildModulesPage();
            };

            links.Children.Add(customize);

            text.Children.Add(links);

            Grid.SetColumn(text, 1);
            row.Children.Add(text);

            var toggle = new ToggleButton
            {
                Style = (Style)FindResource("ToggleSwitch"),
                VerticalAlignment = VerticalAlignment.Top,
                IsChecked = entry.State.IsEnabled,
            };

            toggle.Checked += (_, __) =>
            {
                _modules.SetEnabled(entry.Module.Id, true);
                RebuildModulesPage();
            };

            toggle.Unchecked += (_, __) =>
            {
                _modules.SetEnabled(entry.Module.Id, false);
                RebuildModulesPage();
            };

            Grid.SetColumn(toggle, 2);
            row.Children.Add(toggle);

            if (expanded)
            {
                FrameworkElement panel = BuildAppearancePanel(entry);
                Grid.SetColumnSpan(panel, 3);
                Grid.SetRow(panel, 1);
                row.Children.Add(panel);
            }

            return row;
        }

        private FrameworkElement BuildAppearancePanel(ModuleEntry entry)
        {
            var panel = new Border
            {
                Background = Palette.Window,
                BorderBrush = Palette.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 9, 10, 9),
                Margin = new Thickness(0, 8, 0, 0),
            };

            var stack = new StackPanel();
            panel.Child = stack;

            Color current = ModuleColor(entry);

            var iconRow = new Grid();
            iconRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            iconRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            iconRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var preview = new ContentControl
            {
                Width = 26,
                Height = 26,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 9, 0),
            };

            FrameworkElement previewIcon = IconRepository.CreateIconElement(
                ModuleIconKey(entry), 20, CreateFrozenBrush(current));
            if (previewIcon != null) preview.Content = previewIcon;
            iconRow.Children.Add(preview);

            var iconLabel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            iconLabel.Children.Add(new TextBlock
            {
                Text = "Icon",
                Foreground = Palette.Text,
                FontSize = 11.5,
            });
            iconLabel.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(entry.State.IconKey) ? "Module default" : "Custom glyph",
                Foreground = Palette.TextMuted,
                FontSize = 10,
                Margin = new Thickness(0, 1, 0, 0),
            });
            Grid.SetColumn(iconLabel, 1);
            iconRow.Children.Add(iconLabel);

            var iconLinks = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
            };

            var choose = new Button
            {
                Style = (Style)FindResource("LinkButton"),
                Content = "Choose icon…",
                Margin = new Thickness(0, 0, 10, 0),
            };
            choose.Click += (_, __) => ChooseModuleIcon(entry);
            iconLinks.Children.Add(choose);

            if (!string.IsNullOrWhiteSpace(entry.State.IconKey))
            {
                var resetIcon = new Button
                {
                    Style = (Style)FindResource("LinkButton"),
                    Content = "Default icon",
                };
                resetIcon.Click += (_, __) =>
                {
                    _modules.SetAppearance(entry.Module.Id, null, entry.State.IconColor, entry.State.IconSize);
                    RebuildModulesPage();
                };
                iconLinks.Children.Add(resetIcon);
            }

            Grid.SetColumn(iconLinks, 2);
            iconRow.Children.Add(iconLinks);
            stack.Children.Add(iconRow);

            stack.Children.Add(new Border
            {
                Height = 1,
                Background = Palette.Divider,
                Margin = new Thickness(0, 9, 0, 9),
            });

            var colorRow = new Grid();
            colorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            colorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            colorRow.Children.Add(new TextBlock
            {
                Text = "Color",
                Foreground = Palette.Text,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
            });

            var colorLinks = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
            };

            var customColor = new Button
            {
                Style = (Style)FindResource("LinkButton"),
                Content = "Custom color…",
            };
            customColor.Click += (_, __) => PickModuleColor(entry);
            colorLinks.Children.Add(customColor);

            if (!string.IsNullOrWhiteSpace(entry.State.IconColor))
            {
                var defaultColor = new Button
                {
                    Style = (Style)FindResource("LinkButton"),
                    Content = "Default color",
                    Margin = new Thickness(10, 0, 0, 0),
                };
                defaultColor.Click += (_, __) =>
                {
                    _modules.SetAppearance(entry.Module.Id, entry.State.IconKey, null, entry.State.IconSize);
                    RebuildModulesPage();
                };
                colorLinks.Children.Add(defaultColor);
            }

            Grid.SetColumn(colorLinks, 1);
            colorRow.Children.Add(colorLinks);
            stack.Children.Add(colorRow);

            var swatches = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (Color preset in Presets)
            {
                Color value = preset;
                var swatch = new Button
                {
                    Style = (Style)FindResource("MiniSwatch"),
                    Background = CreateFrozenBrush(value),
                    Tag = SameColor(current, value) ? "1" : null,
                };
                swatch.Click += (_, __) =>
                {
                    _modules.SetAppearance(entry.Module.Id, entry.State.IconKey, ToHex(value), entry.State.IconSize);
                    RebuildModulesPage();
                };
                swatches.Children.Add(swatch);
            }

            stack.Children.Add(swatches);

            stack.Children.Add(new Border
            {
                Height = 1,
                Background = Palette.Divider,
                Margin = new Thickness(0, 9, 0, 9),
            });

            var sizeRow = new Grid();
            sizeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sizeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sizeRow.Children.Add(new TextBlock
            {
                Text = "Size",
                Foreground = Palette.Text,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
            });

            var sizeCombo = new ComboBox
            {
                Style = (Style)FindResource("SoundCombo"),
                Width = 168,
            };
            sizeCombo.Items.Add("Default, " + AppSettings.NormalizeIconSize(_settings.IconSize) + " px");
            foreach (int size in AppSettings.IconSizeOptions) sizeCombo.Items.Add(IconSizeLabel(size));

            int sizeIndex = entry.State.IconSize > 0
                ? Array.IndexOf(AppSettings.IconSizeOptions, AppSettings.NormalizeIconSize(entry.State.IconSize)) + 1
                : 0;
            sizeCombo.SelectedIndex = sizeIndex < 0 ? 0 : sizeIndex;

            sizeCombo.SelectionChanged += (_, __) =>
            {
                int size = sizeCombo.SelectedIndex <= 0
                    ? 0
                    : AppSettings.IconSizeOptions[sizeCombo.SelectedIndex - 1];
                if (size == entry.State.IconSize) return;

                _modules.SetAppearance(entry.Module.Id, entry.State.IconKey, entry.State.IconColor, size);
                Dispatcher.BeginInvoke(new Action(RebuildModulesPage));
            };

            Grid.SetColumn(sizeCombo, 1);
            sizeRow.Children.Add(sizeCombo);
            stack.Children.Add(sizeRow);

            if (!string.IsNullOrWhiteSpace(entry.State.IconKey)
                || !string.IsNullOrWhiteSpace(entry.State.IconColor)
                || entry.State.IconSize > 0)
            {
                var reset = new Button
                {
                    Style = (Style)FindResource("LinkButton"),
                    Content = "Reset module icon",
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 10, 0, 0),
                };

                reset.Click += (_, __) =>
                {
                    _modules.SetAppearance(entry.Module.Id, null, null, 0);
                    RebuildModulesPage();
                };

                stack.Children.Add(reset);
            }

            return panel;
        }

        private string ModuleIconKey(ModuleEntry entry)
        {
            return string.IsNullOrWhiteSpace(entry.State.IconKey) ? entry.Module.IconKey : entry.State.IconKey;
        }

        private Color ModuleColor(ModuleEntry entry)
        {
            return string.IsNullOrWhiteSpace(entry.State.IconColor)
                ? _currentColor
                : ParseColor(entry.State.IconColor, _currentColor);
        }

        private static bool SameColor(Color a, Color b)
        {
            return a.R == b.R && a.G == b.G && a.B == b.B;
        }

        private void ChooseModuleIcon(ModuleEntry entry)
        {
            var picker = new IconPickerWindow(
                ModuleIconKey(entry),
                entry.Module.Name,
                null,
                ModuleColor(entry),
                allowAppIcon: false)
            {
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                MaxHeight = MaxHeight,
            };

            if (picker.ShowDialog() == true)
            {
                _modules.SetAppearance(entry.Module.Id, picker.SelectedKey, entry.State.IconColor, entry.State.IconSize);
                RebuildModulesPage();
            }
        }

        private void PickModuleColor(ModuleEntry entry)
        {
            Color current = ModuleColor(entry);

            using (var dialog = new System.Windows.Forms.ColorDialog
            {
                FullOpen = true,
                Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B),
            })
            {
                var owner = new Win32Window(new WindowInteropHelper(this).Handle);
                if (dialog.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK)
                {
                    Color picked = Color.FromRgb(dialog.Color.R, dialog.Color.G, dialog.Color.B);
                    _modules.SetAppearance(entry.Module.Id, entry.State.IconKey, ToHex(picked), entry.State.IconSize);
                    RebuildModulesPage();
                }
            }
        }

        private void ApplyColor(Color color)
        {
            _currentColor = Color.FromRgb(color.R, color.G, color.B);
            _iconBrush = CreateFrozenBrush(_currentColor);
            _settings.IconColor = ToHex(_currentColor);
            SettingsStore.Save(_settings);

            UpdateSwatches();
            RebuildModulesPage();
            IconColorChanged?.Invoke(_currentColor);
        }

        private void PickCustom_Click(object sender, RoutedEventArgs e)
        {
            PickCustomColor();
        }

        private void PickCustomColor()
        {
            using (var dialog = new System.Windows.Forms.ColorDialog
            {
                FullOpen = true,
                Color = System.Drawing.Color.FromArgb(_currentColor.R, _currentColor.G, _currentColor.B),
            })
            {
                var owner = new Win32Window(new WindowInteropHelper(this).Handle);
                if (dialog.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK)
                {
                    ApplyColor(Color.FromRgb(dialog.Color.R, dialog.Color.G, dialog.Color.B));
                }
            }
        }

        private void AutoHideToggled(object sender, RoutedEventArgs e)
        {
            if (_loading) return;

            bool enabled = AutoHideToggle.IsChecked == true;
            _settings.AutoHide = enabled;
            SettingsStore.Save(_settings);
            AutoHideChanged?.Invoke(enabled);
        }

        private void NotificationsToggled(object sender, RoutedEventArgs e)
        {
            if (_loading) return;

            _settings.NotificationsEnabled = NotificationsToggle.IsChecked == true;
            SettingsStore.Save(_settings);
            NotificationStatus.Visibility = Visibility.Collapsed;
            SoundStatus.Visibility = Visibility.Collapsed;
        }

        private void TestNotification_Click(object sender, RoutedEventArgs e)
        {
            bool shown = _services?.Notifications.Show(
                "RightDock", "Notifications are working. This is a test message.") == true;

            NotificationStatus.Text = shown ? "Test notification sent." : "Notifications are disabled.";
            NotificationStatus.Foreground = new SolidColorBrush(shown
                ? Color.FromRgb(0x1F, 0xD8, 0xA0)
                : Color.FromRgb(0xFF, 0x6B, 0x78));
            NotificationStatus.Visibility = Visibility.Visible;
        }

        private void StartupToggled(object sender, RoutedEventArgs e)
        {
            if (_loading) return;

            bool enabled = StartupToggle.IsChecked == true;

            try
            {
                StartupRegistration.SetEnabled(enabled);
                StartupError.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                StartupError.Text = "Could not update Windows startup: " + ex.Message;
                StartupError.Visibility = Visibility.Visible;

                _loading = true;
                StartupToggle.IsChecked = !enabled;
                _loading = false;
            }
        }

        private void Tab_Click(object sender, RoutedEventArgs e)
        {
            if (sender == TabGeneral) SelectTab(0);
            else if (sender == TabAppearance) SelectTab(1);
            else if (sender == TabModules) SelectTab(2);
            else if (sender == TabNotifications) SelectTab(3);
            else if (sender == TabData) SelectTab(4);
            else SelectTab(5);
        }

        private void SelectTab(int index)
        {
            PageGeneral.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
            PageAppearance.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
            PageModules.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
            PageNotifications.Visibility = index == 3 ? Visibility.Visible : Visibility.Collapsed;
            PageData.Visibility = index == 4 ? Visibility.Visible : Visibility.Collapsed;
            PageStartup.Visibility = index == 5 ? Visibility.Visible : Visibility.Collapsed;

            UpdatePillHint();

            TabGeneral.Tag = index == 0 ? "1" : null;
            TabAppearance.Tag = index == 1 ? "1" : null;
            TabModules.Tag = index == 2 ? "1" : null;
            TabNotifications.Tag = index == 3 ? "1" : null;
            TabData.Tag = index == 4 ? "1" : null;
            TabStartup.Tag = index == 5 ? "1" : null;
        }

        private void RefreshDataSummary()
        {
            try
            {
                BackupInfo info = _backup.GetCurrentInfo();
                DataSummaryText.Text = info.SchemaVersion > 0
                    ? "SQLite, version " + info.SchemaVersion + ", " + BackupInfo.FormatBytes(info.DatabaseBytes)
                        + ", " + info.TotalRows.ToString("N0") + " rows"
                    : "Database unavailable" + (string.IsNullOrWhiteSpace(_services.Data.LastError)
                        ? "."
                        : ": " + _services.Data.LastError);
            }
            catch (Exception ex)
            {
                DataSummaryText.Text = "Could not read the database: " + ex.Message;
            }
        }

        private void RunDiagnostics_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                BackupInfo info = _backup.GetCurrentInfo();
                bool ok = string.Equals(info.Integrity, "ok", StringComparison.OrdinalIgnoreCase);

                SetStatus(DataStatusText,
                    ok
                        ? "Integrity check passed. Version " + info.SchemaVersion + ", "
                            + BackupInfo.FormatBytes(info.DatabaseBytes) + ", "
                            + info.TotalRows.ToString("N0") + " rows"
                        : "Integrity check failed: " + info.Integrity,
                    ok);

                _diagnostics = BuildDiagnosticsReport(info);
                RefreshDataSummary();
            }
            catch (Exception ex)
            {
                SetStatus(DataStatusText, "Diagnostics failed: " + ex.Message, false);
            }
        }

        private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(PinStore.DataFolder);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + PinStore.DataFolder + "\"")
                {
                    UseShellExecute = true,
                });
            }
            catch (Exception ex)
            {
                SetStatus(DataStatusText, "Could not open the data folder: " + ex.Message, false);
            }
        }

        private string BackupFolder => _settings.AutoBackupFolder ?? DataBackupService.BackupsFolder;

        private void RefreshAutoBackup(AutoBackupResult result = null)
        {
            AutoBackupPanel.Visibility = _settings.AutoBackupEnabled ? Visibility.Visible : Visibility.Collapsed;

            bool own = _settings.AutoBackupFolder == null;
            AutoBackupFolderText.Text = own ? "Saved in RightDock's own folder on this computer." : "Saved in " + _settings.AutoBackupFolder;
            ResetBackupFolderButton.Visibility = own ? Visibility.Collapsed : Visibility.Visible;
            AutoBackupHint.Visibility = own ? Visibility.Visible : Visibility.Collapsed;

            if (result?.Error != null)
            {
                SetStatus(AutoBackupLastText, "The last backup failed: " + result.Error, false);
                return;
            }

            List<string> files = AutoBackup.List(BackupFolder);
            List<string> rescued = own || files.Count > 0 && AutoBackup.DateOf(files[0]) == DateTime.Today
                ? new List<string>()
                : AutoBackup.List(DataBackupService.BackupsFolder);
            if (rescued.Count > 0 && AutoBackup.DateOf(rescued[0]) == DateTime.Today && !Directory.Exists(BackupFolder))
            {
                SetStatus(AutoBackupLastText,
                    "This folder could not be opened, so today's backup went to RightDock's own folder.", false);
                return;
            }

            AutoBackupLastText.ClearValue(TextBlock.ForegroundProperty);
            AutoBackupLastText.Visibility = Visibility.Visible;
            if (files.Count == 0)
            {
                AutoBackupLastText.Text = "No backup here yet. The first one is made within a minute.";
                return;
            }

            AutoBackupLastText.Text = "Last backup: " + ModuleUtil.FormatHistoryTime(File.GetLastWriteTimeUtc(files[0]))
                + ". " + files.Count + (files.Count == 1 ? " backup" : " backups") + " kept.";
        }

        private void OnBackupRan(AutoBackupResult result)
        {
            RefreshAutoBackup(result);
        }

        private void AutoBackupToggled(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _settings.AutoBackupEnabled = AutoBackupToggle.IsChecked == true;
            SettingsStore.Save(_settings);
            _services.ScheduleBackups();
            RefreshAutoBackup();
        }

        private void ChooseBackupFolder_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog
            {
                Title = "Choose where RightDock saves its daily backups",
                InitialDirectory = Directory.Exists(BackupFolder) ? BackupFolder : null,
            };
            if (dialog.ShowDialog(this) == true) SetBackupFolder(dialog.FolderName);
        }

        private void ResetBackupFolder_Click(object sender, RoutedEventArgs e)
        {
            SetBackupFolder(null);
        }

        private void SetBackupFolder(string folder)
        {
            _settings.AutoBackupFolder = folder;
            SettingsStore.Save(_settings);
            RefreshAutoBackup();

            // The first backup goes there right away, so a folder that does not work shows now.
            _services.RunBackup();
        }

        private void OpenBackupFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_settings.AutoBackupFolder == null) Directory.CreateDirectory(BackupFolder);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + BackupFolder + "\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                SetStatus(AutoBackupLastText, "Could not open the folder: " + ex.Message, false);
            }
        }

        private void CreateBackup_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                Title = "Create RightDock backup",
                Filter = "RightDock backup (*.zip)|*.zip|All files (*.*)|*.*",
                DefaultExt = ".zip",
                AddExtension = true,
                FileName = "RightDock-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            };

            if (dialog.ShowDialog(this) != true) return;

            try
            {
                BackupInfo info = _backup.CreateBackup(dialog.FileName);
                SetStatus(BackupStatusText,
                    "Backup created: " + info.Summary + ", " + Path.GetFileName(dialog.FileName), true);
            }
            catch (Exception ex)
            {
                SetStatus(BackupStatusText, "Backup failed: " + ex.Message, false);
            }
        }

        private void RestoreBackup_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Restore RightDock backup",
                Filter = "RightDock backup (*.zip)|*.zip|All files (*.*)|*.*",
                CheckFileExists = true,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            };

            if (dialog.ShowDialog(this) != true) return;

            try
            {
                BackupInfo info = _backup.InspectBackup(dialog.FileName);

                MessageBoxResult result = MessageBox.Show(this,
                    "Restore this backup?\n\n"
                    + info.Summary + "\nCreated "
                    + info.CreatedUtc.ToLocalTime().ToString("MMM d, yyyy HH:mm") + "\n\n"
                    + "RightDock will restart and replace your current data. A safety copy of the "
                    + "current database is kept in the backup folder.",
                    "Restore RightDock data", MessageBoxButton.OKCancel, MessageBoxImage.Warning);

                if (result != MessageBoxResult.OK) return;

                _backup.StageRestore(dialog.FileName);
                SetStatus(RestoreStatusText, "Restore prepared. Restarting RightDock…", true);
                RestartForRestore();
            }
            catch (Exception ex)
            {
                SetStatus(RestoreStatusText, "Restore failed: " + ex.Message, false);
            }
        }

        private void CopyDiagnostics_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrEmpty(_diagnostics))
                {
                    _diagnostics = BuildDiagnosticsReport(_backup.GetCurrentInfo());
                }

                Clipboard.SetText(_diagnostics);
                SetStatus(DataStatusText, "Diagnostics copied to the clipboard.", true);
            }
            catch (Exception ex)
            {
                SetStatus(DataStatusText, "Could not copy diagnostics: " + ex.Message, false);
            }
        }

        private string BuildDiagnosticsReport(BackupInfo info)
        {
            var report = new StringBuilder();
            report.AppendLine("RightDock " + DataBackupService.AppVersion);
            report.AppendLine("OS: " + Environment.OSVersion.VersionString);
            report.AppendLine("Framework: .NET " + Environment.Version);
            report.AppendLine("Database: " + (info.SourcePath ?? PinStore.DataFolder));
            report.AppendLine("Schema: v" + info.SchemaVersion);
            report.AppendLine("Integrity: " + info.Integrity);
            report.AppendLine("Size: " + BackupInfo.FormatBytes(info.DatabaseBytes));
            report.AppendLine("Rows: " + info.TotalRows.ToString("N0"));

            if (_modules != null)
            {
                int enabled = 0;
                int visible = 0;
                foreach (ModuleEntry entry in _modules.Entries)
                {
                    if (entry.State.IsEnabled) enabled++;
                    if (entry.State.IsEnabled && entry.State.IsVisible) visible++;
                }

                report.AppendLine("Modules: " + _modules.Entries.Count + " registered, "
                    + enabled + " enabled, " + visible + " in dock");
            }

            foreach (KeyValuePair<string, long> count in info.Counts)
            {
                report.AppendLine(count.Key + ": " + count.Value);
            }

            return report.ToString().TrimEnd();
        }

        private void RestartForRestore()
        {
            string executable = Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrEmpty(executable))
            {
                SetStatus(RestoreStatusText,
                    "Restore is staged. Close and reopen RightDock to apply it.", false);
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo(executable, "--restart") { UseShellExecute = true });
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                SetStatus(RestoreStatusText,
                    "Restore is staged. Close and reopen RightDock to apply it. " + ex.Message, false);
            }
        }

        private static void SetStatus(TextBlock block, string text, bool success)
        {
            block.Text = text;
            block.Foreground = new SolidColorBrush(success
                ? Color.FromRgb(0x1F, 0xD8, 0xA0)
                : Color.FromRgb(0xFF, 0x6B, 0x78));
            block.Visibility = Visibility.Visible;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private static string ToHex(Color color)
        {
            return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        }

        private static bool IsLight(Color color)
        {
            return 0.299 * color.R + 0.587 * color.G + 0.114 * color.B > 150;
        }

        private static Brush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static Color ParseColor(string value, Color fallback)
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
                // Fall through to the fallback color.
            }

            return fallback;
        }

        private sealed class Win32Window : System.Windows.Forms.IWin32Window
        {
            public Win32Window(IntPtr handle)
            {
                Handle = handle;
            }

            public IntPtr Handle { get; }
        }
    }
}
