using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using RightDock.Data;

namespace RightDock.Modules.Reminders
{
    public partial class RemindersExpandedView : UserControl, IPanelHeadline
    {
        private readonly RemindersModule _module;
        private string _editingId;
        private string _recurrence = "none";
        private int _customDays = 3;
        private string _view = "active";
        private bool _deleteArmed;
        private bool _syncing;

        internal RemindersExpandedView(RemindersModule module)
        {
            _module = module;
            InitializeComponent();

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        public string Headline { get; private set; }

        public string HeadlineDetail { get; private set; }

        public event Action HeadlineChanged;

        private void SetHeadline(string headline, string detail)
        {
            Headline = headline;
            HeadlineDetail = detail;
            HeadlineChanged?.Invoke();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _module.Changed += Refresh;

            string pending = _module.TakePendingEdit();
            if (!string.IsNullOrWhiteSpace(pending))
            {
                LoadEditor(pending);
            }
            else
            {
                ClearEditor();
            }

            Refresh();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _module.Changed -= Refresh;
        }

        private void Refresh()
        {
            _syncing = true;
            try
            {
                ViewActive.IsChecked = _view == "active";
                ViewHistory.IsChecked = _view == "history";

                ReminderPanel.Children.Clear();

                List<ReminderItem> active = _module.Active();
                SetHeadline(ReminderUi.Headline(active), ReminderUi.HeadlineDetail(active));

                if (_view == "history")
                {
                    List<ReminderItem> history = _module.History();
                    EmptyText.Text = "Completed reminders appear here.";
                    EmptyText.Visibility = history.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                    foreach (ReminderItem item in history)
                    {
                        ReminderPanel.Children.Add(BuildHistoryRow(item));
                    }
                }
                else
                {
                    EmptyText.Text = "No active reminders.";
                    EmptyText.Visibility = active.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                    foreach (ReminderItem item in active)
                    {
                        bool selected = string.Equals(item.Id, _editingId, StringComparison.Ordinal);
                        ReminderPanel.Children.Add(ReminderUi.Row(this, item, selected,
                            () =>
                            {
                                if (!_syncing) _module.Complete(item.Id);
                            },
                            minutes => _module.Snooze(item.Id, minutes),
                            () =>
                            {
                                LoadEditor(item.Id);
                                Refresh();
                            }));
                    }
                }

                if (!string.IsNullOrEmpty(_editingId))
                {
                    ReminderItem editing = _module.Get(_editingId);
                    if (editing == null || editing.IsCompleted) ClearEditor();
                }
            }
            finally
            {
                _syncing = false;
            }
        }

        private FrameworkElement BuildHistoryRow(ReminderItem item)
        {
            var parts = new List<string>();
            if (item.CompletedUtc.HasValue)
            {
                parts.Add("Completed " + ModuleUtil.FormatHistoryTime(item.CompletedUtc.Value));
            }
            if (!string.IsNullOrWhiteSpace(item.Recurrence) && item.Recurrence != "none")
            {
                parts.Add(ModuleUtil.RecurrenceLabel(item.Recurrence));
            }

            var text = new StackPanel();
            text.Children.Add(PanelUi.Title(item.Title, done: true));
            text.Children.Add(PanelUi.Meta(string.Join(", ", parts)));

            return new Border
            {
                Background = Palette.Card,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 6),
                Child = text,
            };
        }

        private void LoadEditor(string reminderId)
        {
            ReminderItem item = _module.Get(reminderId);
            if (item == null || item.IsCompleted)
            {
                ClearEditor();
                return;
            }

            _editingId = item.Id;
            EditorTitle.Text = "Edit reminder";
            TitleInput.Text = item.Title ?? string.Empty;
            NotesInput.Text = item.Notes ?? string.Empty;
            DueInput.Text = item.EffectiveDueUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

            string rule = string.IsNullOrWhiteSpace(item.Recurrence) ? "none" : item.Recurrence;
            if (rule.StartsWith("custom:", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(rule.Substring("custom:".Length), out int days))
            {
                _recurrence = "custom";
                _customDays = Math.Max(1, days);
            }
            else
            {
                _recurrence = rule;
                _customDays = 3;
            }

            CustomDaysInput.Text = _customDays.ToString();
            UpdateRepeatChips();
            DisarmDelete();
            DeleteButton.IsEnabled = true;
            StatusText.Text = string.Empty;
            HideError();
        }

        private void ClearEditor()
        {
            _editingId = null;
            EditorTitle.Text = "New reminder";
            TitleInput.Text = string.Empty;
            NotesInput.Text = string.Empty;
            DueInput.Text = string.Empty;
            _recurrence = "none";
            _customDays = 3;
            CustomDaysInput.Text = "3";

            UpdateRepeatChips();
            DisarmDelete();
            DeleteButton.IsEnabled = false;
            StatusText.Text = string.Empty;
            HideError();
        }

        private void UpdateRepeatChips()
        {
            RepeatNone.IsChecked = _recurrence == "none";
            RepeatDaily.IsChecked = _recurrence == "daily";
            RepeatWeekly.IsChecked = _recurrence == "weekly";
            RepeatCustom.IsChecked = _recurrence == "custom";
            CustomDaysPanel.Visibility = _recurrence == "custom" ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            HideError();

            string title = TitleInput.Text.Trim();
            if (title.Length == 0)
            {
                ShowError("Give the reminder a title.");
                return;
            }

            string dueText = DueInput.Text.Trim();
            if (dueText.Length == 0)
            {
                ShowError("A reminder needs a due date.");
                return;
            }

            DateTime? parsed = ModuleUtil.ParseLocalDateTime(dueText);
            if (!parsed.HasValue)
            {
                ShowError("Could not read the due date. Try 14:30, 2026-11-20 09:00 or 11/20 18:00.");
                return;
            }

            string rule = RepeatDaily.IsChecked == true ? "daily"
                : RepeatWeekly.IsChecked == true ? "weekly"
                : RepeatCustom.IsChecked == true ? "custom"
                : "none";
            _recurrence = rule;

            if (rule == "custom")
            {
                if (!int.TryParse(CustomDaysInput.Text.Trim(), out int days) || days < 1 || days > 365)
                {
                    ShowError("Custom repetition needs a number of days between 1 and 365.");
                    return;
                }
                rule = "custom:" + days;
                _customDays = days;
            }

            var item = new ReminderItem
            {
                Id = _editingId,
                Title = title,
                Notes = NotesInput.Text,
                DueUtc = parsed.Value.ToUniversalTime(),
                Recurrence = rule,
            };

            string id = _module.Save(item);
            if (id == null)
            {
                ShowError("Could not save the reminder.");
                return;
            }

            _editingId = id;
            EditorTitle.Text = "Edit reminder";
            DeleteButton.IsEnabled = true;
            DisarmDelete();
            StatusText.Text = "Saved";
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            ClearEditor();
            TitleInput.Focus();
        }

        private void New_Click(object sender, RoutedEventArgs e)
        {
            ClearEditor();
            TitleInput.Focus();
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_editingId)) return;

            if (!_deleteArmed)
            {
                _deleteArmed = true;
                DeleteButton.Content = "Confirm delete";
                StatusText.Text = "Click delete again to remove this reminder.";
                return;
            }

            _module.Delete(_editingId);
            ClearEditor();
            StatusText.Text = "Reminder deleted";
        }

        private void DisarmDelete()
        {
            _deleteArmed = false;
            DeleteButton.Content = "Delete";
        }

        private void View_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            if (sender is FrameworkElement element && element.Tag is string view)
            {
                _view = view;
                Refresh();
            }
        }

        private void Repeat_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement element && element.Tag is string rule)
            {
                _recurrence = rule;
                UpdateRepeatChips();
                StatusText.Text = string.Empty;
            }
        }

        private void Editor_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncing) return;
            StatusText.Text = string.Empty;
            HideError();
        }

        private void ShowError(string message)
        {
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
        }

        private void HideError()
        {
            ErrorText.Visibility = Visibility.Collapsed;
        }
    }
}
