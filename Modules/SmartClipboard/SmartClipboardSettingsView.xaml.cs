using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using RightDock.Services;

namespace RightDock.Modules.SmartClipboard
{
    public partial class SmartClipboardSettingsView : UserControl
    {
        private static readonly int[] HistoryLimits = { 25, 50, 100 };
        private static readonly int[] SpeedValues = { 10, 30, 50, 80, 120, 200 };

        private static readonly string[] DelayLabels =
        {
            "1 second", "2 seconds", "3 seconds", "4 seconds", "5 seconds",
        };

        private static readonly string[] SpeedLabels =
        {
            "10 ms", "30 ms", "50 ms", "80 ms", "120 ms", "200 ms",
        };

        private static readonly string[] IntensityLabels = { "Low", "Medium", "High" };

        private readonly SmartClipboardModule _module;
        private bool _loading;

        internal SmartClipboardSettingsView(SmartClipboardModule module)
        {
            _module = module;
            InitializeComponent();

            HistoryLimitCombo.ItemsSource = HistoryLimits;
            DelayCombo.ItemsSource = DelayLabels;
            SpeedCombo.ItemsSource = SpeedLabels;
            IntensityCombo.ItemsSource = IntensityLabels;
            HotkeyCombo.ItemsSource = SmartClipboardDefaults.Hotkeys;

            Loaded += (_, __) => LoadFromConfig();
        }

        private void LoadFromConfig()
        {
            _loading = true;

            SmartClipboardConfig config = _module.Config;

            MonitorChip.IsChecked = config.MonitoringEnabled;
            HotkeyChip.IsChecked = config.HotkeyEnabled;
            RandomChip.IsChecked = config.RandomVariation;
            PunctuationChip.IsChecked = config.PunctuationPauses;
            ParagraphChip.IsChecked = config.ParagraphPauses;
            PreviewsChip.IsChecked = config.ShowPreviews;
            TimestampsChip.IsChecked = config.ShowTimestamps;

            ExclusionsInput.Text = string.Join(Environment.NewLine, config.ExcludedApps ?? new System.Collections.Generic.List<string>());

            int limitIndex = Array.IndexOf(HistoryLimits, config.HistoryLimit);
            HistoryLimitCombo.SelectedIndex = limitIndex >= 0
                ? limitIndex
                : Array.IndexOf(HistoryLimits, 100);

            DelayCombo.SelectedIndex = Math.Max(0, Math.Min(DelayLabels.Length - 1,
                config.StartDelaySeconds - 1));

            int speedIndex = Array.IndexOf(SpeedValues, config.IntervalMs);
            SpeedCombo.SelectedIndex = speedIndex;

            CustomSpeedInput.Text = config.IntervalMs.ToString(CultureInfo.InvariantCulture);

            IntensityCombo.SelectedIndex = string.Equals(config.VariationIntensity, "low", StringComparison.OrdinalIgnoreCase)
                ? 0
                : string.Equals(config.VariationIntensity, "high", StringComparison.OrdinalIgnoreCase) ? 2 : 1;

            HotkeyCombo.SelectedItem = SmartClipboardDefaults.FindHotkey(config.Hotkey);

            _loading = false;
            UpdateShortcutSummary();
        }

        private void SpeedCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || SpeedCombo.SelectedIndex < 0) return;

            int index = SpeedCombo.SelectedIndex;
            if (index < SpeedValues.Length)
            {
                CustomSpeedInput.Text = SpeedValues[index].ToString(CultureInfo.InvariantCulture);
            }
        }

        private void SaveGeneral_Click(object sender, RoutedEventArgs e)
        {
            int limit = HistoryLimitCombo.SelectedItem is int value ? value : 100;
            HotkeyOption option = HotkeyCombo.SelectedItem as HotkeyOption
                ?? SmartClipboardDefaults.Hotkeys[0];

            _module.SaveGeneralSettings(
                MonitorChip.IsChecked == true,
                limit,
                HotkeyChip.IsChecked == true,
                option.Key,
                ExclusionsInput.Text);

            UpdateShortcutSummary();
            ShowStatus(GeneralStatus, "General settings saved.", false);
        }

        private void SaveTyping_Click(object sender, RoutedEventArgs e)
        {
            int delay = DelayCombo.SelectedIndex < 0 ? 1 : DelayCombo.SelectedIndex + 1;

            if (!int.TryParse(CustomSpeedInput.Text?.Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out int interval))
            {
                ShowStatus(TypingStatus, "Enter a custom speed between 10 and 500 milliseconds.", true);
                return;
            }

            interval = TypingTiming.ClampInterval(interval);
            CustomSpeedInput.Text = interval.ToString(CultureInfo.InvariantCulture);

            string intensity = IntensityCombo.SelectedIndex == 0
                ? "low"
                : IntensityCombo.SelectedIndex == 2 ? "high" : "medium";

            _module.SaveTypingSettings(
                delay,
                interval,
                RandomChip.IsChecked == true,
                intensity,
                PunctuationChip.IsChecked == true,
                ParagraphChip.IsChecked == true);

            ShowStatus(TypingStatus, "Typing settings saved.", false);
        }

        private void SaveInterface_Click(object sender, RoutedEventArgs e)
        {
            _module.SaveInterfaceSettings(
                PreviewsChip.IsChecked == true,
                TimestampsChip.IsChecked == true);

            ShowStatus(InterfaceStatus, "Interface settings saved.", false);
        }

        private void UpdateShortcutSummary()
        {
            HotkeyOption option = HotkeyCombo.SelectedItem as HotkeyOption
                ?? SmartClipboardDefaults.Hotkeys[0];

            ShortcutSummary.Text = HotkeyChip.IsChecked == true
                ? "The panel opens with " + option.Label
                    + ". Esc closes an open panel, or stops a running typing job."
                : "The keyboard shortcut is off. Open the panel from the dock. Esc still stops a running typing job.";
        }

        private static void ShowStatus(TextBlock target, string text, bool error)
        {
            target.Text = text;
            target.Foreground = ModuleUtil.Brush(error ? "#FF9A9A" : "#9CC7E9");
            target.Visibility = Visibility.Visible;
        }
    }
}
