using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using RightDock.Modules;

namespace RightDock
{
    /// <summary>
    /// "Module colors" on the Appearance page: every module its own color, or one for all. One
    /// row of swatches serves both; it paints the module picked above it, or all of them.
    /// </summary>
    public partial class SettingsWindow
    {
        private static readonly (string Hex, string Name)[] ModulePresets =
        {
            ("#1FD8A0", "Mint"),
            ("#4FD5DE", "Aqua"),
            ("#4FB8FF", "Sky blue"),
            ("#8FA2FF", "Periwinkle"),
            ("#C39BFF", "Lilac"),
            ("#FF94C6", "Pink"),
            ("#FF8A80", "Coral"),
            ("#FFA14D", "Orange"),
            ("#FFD75E", "Yellow"),
            ("#B4E45C", "Lime"),
            ("#B8C1CF", "Silver"),
        };

        private readonly List<Button> _moduleSwatches = new List<Button>();
        private Button _moduleCustomSwatch;
        private string _colorModuleId;

        private void BuildModuleColors()
        {
            foreach ((string hex, string name) in ModulePresets)
            {
                Button swatch = ModuleSwatch(CreateFrozenBrush(ParseColor(hex, Colors.White)), name);
                swatch.Click += (_, __) => SetModuleColor(hex);
                _moduleSwatches.Add(swatch);
            }

            _moduleCustomSwatch = ModuleSwatch((Brush)FindResource("Rainbow"), "Custom color");
            _moduleCustomSwatch.Click += (_, __) => PickPanelColor();
            ShowModuleColors();
        }

        private Button ModuleSwatch(Brush color, string name)
        {
            var button = new Button
            {
                Style = (Style)FindResource("Swatch"),
                Background = color,
                ToolTip = name,
                Margin = new Thickness(0, 3, 0, 3),
            };
            AutomationProperties.SetName(button, name + " module color");
            ModuleSwatchPanel.Children.Add(button);
            return button;
        }

        /// <summary>Opens the Appearance page with this module picked.</summary>
        internal void ShowPanelColor(string moduleId)
        {
            _colorModuleId = moduleId;
            ShowModuleColors();
            SelectTab(1);
            PageAppearance.ScrollToTop();
        }

        private void ShowModuleColors()
        {
            bool one = _settings.ModulesOneColor;
            ManyColorsChip.IsChecked = !one;
            OneColorChip.IsChecked = one;

            List<ModuleEntry> entries = _modules.OrderedEntries();
            ModuleEntry picked = entries.FirstOrDefault(entry => entry.Module.Id == _colorModuleId) ?? entries.FirstOrDefault();
            _colorModuleId = picked?.Module.Id;

            ModuleColorHint.Text = one
                ? "Every module uses the color below."
                : "Pick a module, then its color.";
            ModuleChipPanel.Visibility = one ? Visibility.Collapsed : Visibility.Visible;
            ModuleChipPanel.Children.Clear();
            foreach (ModuleEntry entry in entries) ModuleChipPanel.Children.Add(ModuleChip(entry, entry == picked));

            Color current = ModuleAccent.For(_colorModuleId).Color;
            int preset = Array.FindIndex(ModulePresets, item => SameColor(ParseColor(item.Hex, Colors.White), current));
            for (int i = 0; i < ModulePresets.Length; i++) SetSwatchSelected(_moduleSwatches[i], i == preset, Brushes.Black);
            SetSwatchSelected(_moduleCustomSwatch, preset < 0, Brushes.Black);
            _moduleCustomSwatch.Background = preset < 0 ? CreateFrozenBrush(current) : (Brush)FindResource("Rainbow");

            ModuleColorText.Text = (one ? "All modules" : picked?.Module.Name) + "   "
                + (preset < 0 ? ToHex(current) : ModulePresets[preset].Name);
            ModuleColorNote.Visibility = Visibility.Collapsed;

            bool changed = one
                ? !SameColor(current, ParseColor(AppSettings.DefaultModulesColor, current))
                : _colorModuleId != null && _settings.ModuleColors.ContainsKey(_colorModuleId);
            ResetModuleColorButton.Visibility = changed ? Visibility.Visible : Visibility.Collapsed;
            ResetAllModuleColorsButton.Visibility = !one && _settings.ModuleColors.Count > (changed ? 1 : 0)
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private ToggleButton ModuleChip(ModuleEntry entry, bool picked)
        {
            ModuleAccent accent = ModuleAccent.For(entry.Module.Id);
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = accent.Brush,
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
            content.Children.Add(new TextBlock { Text = entry.Module.Name });

            var chip = new ToggleButton
            {
                Style = (Style)FindResource("MdChip"),
                Content = content,
                IsChecked = picked,
                Padding = new Thickness(11, 5, 12, 5),
            };
            accent.ApplyTo(chip.Resources);
            AutomationProperties.SetName(chip, entry.Module.Name + " color");
            chip.Click += (_, __) =>
            {
                _colorModuleId = entry.Module.Id;
                ShowModuleColors();
            };
            return chip;
        }

        private void ModuleColorMode_Click(object sender, RoutedEventArgs e)
        {
            bool one = ReferenceEquals(sender, OneColorChip);
            if (one != _settings.ModulesOneColor)
            {
                _settings.ModulesOneColor = one;
                SaveModuleColors();
            }

            ShowModuleColors();
        }

        /// <summary>Paints the picked module, or all of them; null goes back to the default.</summary>
        private void SetModuleColor(string hex)
        {
            Color wanted = ParseColor(hex, Colors.White);
            Color used = ModuleAccent.Readable(wanted);
            string value = hex == null ? null : ToHex(used);

            if (_settings.ModulesOneColor) _settings.ModulesColor = value ?? AppSettings.DefaultModulesColor;
            else if (_colorModuleId == null) return;
            else if (value == null || SameColor(used, ModuleAccent.For(_colorModuleId).Default)) _settings.ModuleColors.Remove(_colorModuleId);
            else _settings.ModuleColors[_colorModuleId] = value;

            SaveModuleColors();
            ShowModuleColors();
            if (hex != null && !SameColor(wanted, used)) ModuleColorNote.Visibility = Visibility.Visible;
        }

        private void SaveModuleColors()
        {
            SettingsStore.Save(_settings);
            ModuleAccent.Use(_settings);
        }

        private void PickPanelColor_Click(object sender, RoutedEventArgs e)
        {
            PickPanelColor();
        }

        private void PickPanelColor()
        {
            PickColor(ModuleAccent.For(_colorModuleId).Color, color => SetModuleColor(ToHex(color)));
        }

        private void ResetModuleColor_Click(object sender, RoutedEventArgs e)
        {
            SetModuleColor(null);
        }

        private void ResetAllModuleColors_Click(object sender, RoutedEventArgs e)
        {
            _settings.ModuleColors.Clear();
            SaveModuleColors();
            ShowModuleColors();
        }

        /// <summary>The Windows color picker.</summary>
        private void PickColor(Color current, Action<Color> apply)
        {
            using (var dialog = new System.Windows.Forms.ColorDialog
            {
                FullOpen = true,
                Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B),
            })
            {
                var owner = new Win32Window(new WindowInteropHelper(this).Handle);
                if (dialog.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK)
                {
                    apply(Color.FromRgb(dialog.Color.R, dialog.Color.G, dialog.Color.B));
                }
            }
        }
    }
}
