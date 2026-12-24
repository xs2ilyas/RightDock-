using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using RightDock.Data;
using RightDock.Modules.Notes;
using RightDock.Modules.Reminders;
using RightDock.Modules.Tasks;
using RightDock.Services;

namespace RightDock.Modules.QuickAdd
{
    /// <summary>
    /// One line that becomes a reminder, a task or a note. The painted strip always shows what
    /// Enter will save, before it is saved.
    /// </summary>
    public partial class QuickAddWindow : Window
    {
        private const double PanelWidth = 644;

        private sealed class Kind
        {
            internal QuickAddKind Value;
            internal string Name;
            internal string Icon;
            internal ModuleAccent Accent;
            internal IProductivityModule Module;
            internal ToggleButton Chip;
        }

        /// <summary>Text left behind by clicking elsewhere, given back the next time it opens.</summary>
        private static string _draft = string.Empty;

        private readonly List<Kind> _kinds = new List<Kind>();
        private readonly bool _dayFirst = QuickAddParser.DayComesFirst(CultureInfo.CurrentCulture);
        private readonly DispatcherTimer _closeTimer;
        private QuickAddResult _result = new QuickAddResult();
        private QuickAddKind? _chosen;
        private QuickAddKind? _painted;
        private bool _closing;

        /// <param name="find">Gives a module that is switched on, or null.</param>
        internal QuickAddWindow(Func<string, IProductivityModule> find)
        {
            InitializeComponent();

            AddKind(QuickAddKind.Reminder, "Reminder", ModuleAccent.Reminders, find("reminders"));
            AddKind(QuickAddKind.Task, "Task", ModuleAccent.Tasks, find("tasks"));
            AddKind(QuickAddKind.Note, "Note", ModuleAccent.Notes, find("notes"));

            _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1100) };
            _closeTimer.Tick += (_, __) => Dismiss();

            Input.Text = _draft;
            Input.SelectAll();
            Input.IsEnabled = _kinds.Count > 0;
            Update();

            Deactivated += (_, __) => Dismiss();
            Closed += (_, __) => _closeTimer.Stop();
        }

        /// <summary>Shows the line in the upper part of the screen the mouse is on.</summary>
        internal void Present()
        {
            ScreenFit.Area area = ScreenFit.AtCursor();
            double factor = ScreenFit.ShrinkToFit(PanelWidth, 260, area.Width, area.Height);
            Fit.ScaleX = factor;
            Fit.ScaleY = factor;
            ScreenFit.Place(this, area, () => ScreenFit.MoveTo(this, area,
                (area.Width - ActualWidth) / 2, Math.Max(0, area.Height * 0.2 - 22)));

            Activate();
            Input.Focus();

            if (SystemParameters.ClientAreaAnimation)
            {
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
            }
        }

        private void AddKind(QuickAddKind value, string name, ModuleAccent accent, IProductivityModule module)
        {
            if (module == null) return;

            var chip = new ToggleButton
            {
                Style = (Style)FindResource("MdChip"),
                Content = name,
                FontSize = 12,
                Padding = new Thickness(13, 5, 13, 5),
            };
            AutomationProperties.SetName(chip, "Save as a " + name.ToLowerInvariant());
            chip.Click += (_, __) => Choose(value);
            KindPanel.Children.Add(chip);
            _kinds.Add(new Kind { Value = value, Name = name, Icon = module.IconKey, Accent = accent, Module = module, Chip = chip });
        }

        private Kind Current => _kinds.FirstOrDefault(kind => kind.Value == _result.Kind) ?? _kinds.FirstOrDefault();

        private void Choose(QuickAddKind kind)
        {
            _chosen = kind;
            Update();
            Input.Focus();
        }

        private void Input_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_closeTimer == null) return;
            _closeTimer.Stop();
            if (Input.Text.Length == 0) _chosen = null;
            Update();
        }

        private void Update()
        {
            Hint.Visibility = Input.Text.Length == 0 && _kinds.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            if (_kinds.Count == 0)
            {
                ModuleAccent.Dashboard.ApplyTo(Resources);
                WhenText.Text = "Nothing to add to";
                WhatText.Text = "Turn on Tasks, Reminders or Notes under Settings, Modules.";
                SaveButton.Visibility = Visibility.Collapsed;
                KeysHint.Text = "Esc closes";
                return;
            }

            DateTime now = DateTime.Now;
            _result = QuickAddParser.Parse(Input.Text, now, _dayFirst, _chosen);
            if (_kinds.All(kind => kind.Value != _result.Kind))
            {
                _result = QuickAddParser.Parse(Input.Text, now, _dayFirst, _kinds[0].Value);
            }

            Kind current = Current;
            Paint(current);

            bool empty = _result.Title.Length == 0;
            SaveText.Text = "Save " + current.Name.ToLowerInvariant();
            SaveButton.IsEnabled = !empty;
            WhenText.Text = empty ? "Quick add" : Headline(current, now);
            WhatText.Text = empty
                ? "Write what to remember, with a day or time if it has one."
                : SmartClipboard.SmartClipboardModule.Preview(_result.Title, 160);
        }

        private string Headline(Kind current, DateTime now)
        {
            if (current.Value == QuickAddKind.Note) return "New note";

            string when = QuickAddParser.Describe(_result, now);
            if (when.Length == 0) return "New task, no date";
            return _result.DueLocal < now ? when + ", already past" : when;
        }

        private void Paint(Kind current)
        {
            foreach (Kind kind in _kinds) kind.Chip.IsChecked = kind == current;
            if (_painted == current.Value) return;

            _painted = current.Value;
            current.Accent.ApplyTo(Resources);
            FrameworkElement mark = IconRepository.CreateIconElement(current.Icon, 112, current.Accent.Ink);
            if (mark is Shape shape) shape.StrokeThickness = 112 / 13.0;
            Mark.Content = mark;
        }

        private void Input_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Input.Text = string.Empty;
                Dismiss();
            }
            else if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift)
            {
                e.Handled = true;
                Save();
            }
            else if (e.Key == Key.Tab && _kinds.Count > 1)
            {
                e.Handled = true;
                int step = Keyboard.Modifiers == ModifierKeys.Shift ? _kinds.Count - 1 : 1;
                Choose(_kinds[(_kinds.IndexOf(Current) + step) % _kinds.Count].Value);
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            Save();
        }

        private void Save()
        {
            Kind current = Current;
            if (current == null || _result.Title.Length == 0) return;

            QuickAddResult result = _result;
            string headline = WhenText.Text;
            DateTime? due = result.DueLocal.HasValue
                ? DateTime.SpecifyKind(result.DueLocal.Value, DateTimeKind.Local).ToUniversalTime()
                : (DateTime?)null;

            string id = null;
            switch (current.Module)
            {
                case RemindersModule reminders:
                    id = reminders.Save(new ReminderItem
                    {
                        Title = result.Title,
                        DueUtc = due ?? DateTime.UtcNow.AddHours(1),
                        Recurrence = result.Recurrence,
                    });
                    break;
                case TasksModule tasks:
                    id = tasks.Save(new TaskItem
                    {
                        Title = result.Title,
                        DueUtc = due,
                        Priority = 2,
                        Recurrence = result.Recurrence,
                    });
                    break;
                case NotesModule notes:
                    id = notes.Capture(result.Title);
                    break;
            }

            if (id == null)
            {
                WhenText.Text = "Could not save it";
                WhatText.Text = "The text is still here. Try again, or check Settings, Data.";
                return;
            }

            // The strip confirms it for a moment; typing on starts the next one instead of closing.
            Input.Text = string.Empty;
            _chosen = null;
            WhenText.Text = current.Name + " saved";
            WhatText.Text = current.Value == QuickAddKind.Note
                ? SmartClipboard.SmartClipboardModule.Preview(result.Title, 160)
                : headline.StartsWith("New ", StringComparison.Ordinal) ? result.Title : result.Title + ", " + InSentence(headline);
            _painted = null;
            Paint(current);
            SaveText.Text = "Save " + current.Name.ToLowerInvariant();
            _closeTimer.Start();
        }

        /// <summary>"Tomorrow at 17:00" after a comma; names of days and months keep their capital.</summary>
        private static string InSentence(string when)
        {
            return when.StartsWith("To", StringComparison.Ordinal) ? "to" + when.Substring(2) : when;
        }

        private void Dismiss()
        {
            if (_closing) return;
            _closing = true;

            // Losing focus can arrive while the window is already closing.
            Dispatcher.BeginInvoke(new Action(Close));
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            _closing = true;
            _draft = Input.Text;
            base.OnClosing(e);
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
