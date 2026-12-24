using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using RightDock.Data;

namespace RightDock.Modules.Tasks
{
    public partial class TasksExpandedView : UserControl, IPanelHeadline
    {
        private readonly TasksModule _module;
        private string _editingId;
        private int _priority = 2;
        private string _recurrence = "none";
        private bool _deleteArmed;
        private bool _syncing;

        internal TasksExpandedView(TasksModule module)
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
            ModuleAccent.Changed += Refresh;

            SearchBox.Text = _module.SearchText;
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
            ModuleAccent.Changed -= Refresh;
        }

        private void Refresh()
        {
            _syncing = true;
            try
            {
                ViewToday.IsChecked = _module.CurrentView == "today";
                ViewUpcoming.IsChecked = _module.CurrentView == "upcoming";
                ViewCompleted.IsChecked = _module.CurrentView == "completed";
                ViewAll.IsChecked = _module.CurrentView == "all";

                List<TaskItem> tasks = _module.QueryCurrent();
                UpdateHeadline(tasks);
                EmptyText.Visibility = tasks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                TaskPanel.Children.Clear();
                foreach (TaskItem task in tasks)
                {
                    bool selected = string.Equals(task.Id, _editingId, StringComparison.Ordinal);
                    TaskPanel.Children.Add(TaskUi.Row(this, task, selected, _module.FocusStateOf(task),
                        done =>
                        {
                            if (!_syncing) _module.ToggleCompleted(task.Id, done);
                        },
                        () => _module.ToggleFocus(task),
                        () =>
                        {
                            LoadEditor(task.Id);
                            Refresh();
                        }));
                }

                if (!string.IsNullOrEmpty(_editingId) && _module.Get(_editingId) == null)
                {
                    ClearEditor();
                }
            }
            finally
            {
                _syncing = false;
            }
        }

        private void UpdateHeadline(List<TaskItem> shown)
        {
            List<TaskItem> today = _module.CurrentView == "today" && string.IsNullOrWhiteSpace(_module.SearchText)
                ? shown
                : _module.QueryToday();
            SetHeadline(TaskUi.TodayHeadline(today), TaskUi.TodayDetail(today));
        }

        private void LoadEditor(string taskId)
        {
            TaskItem task = _module.Get(taskId);
            if (task == null)
            {
                ClearEditor();
                return;
            }

            _editingId = task.Id;
            EditorTitle.Text = "Edit task";
            TitleInput.Text = task.Title ?? string.Empty;
            NotesInput.Text = task.Notes ?? string.Empty;
            DueInput.Text = task.DueUtc.HasValue
                ? task.DueUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                : string.Empty;
            CategoryInput.Text = task.CategoryName ?? string.Empty;
            ProjectInput.Text = task.ProjectName ?? string.Empty;
            _priority = task.Priority;
            _recurrence = string.IsNullOrWhiteSpace(task.Recurrence) ? "none" : task.Recurrence;

            UpdateChips();
            DisarmDelete();
            DeleteButton.IsEnabled = true;
            StatusText.Text = string.Empty;
            HideError();
        }

        private void ClearEditor()
        {
            _editingId = null;
            EditorTitle.Text = "New task";
            TitleInput.Text = string.Empty;
            NotesInput.Text = string.Empty;
            DueInput.Text = string.Empty;
            CategoryInput.Text = string.Empty;
            ProjectInput.Text = string.Empty;
            _priority = 2;
            _recurrence = "none";

            UpdateChips();
            DisarmDelete();
            DeleteButton.IsEnabled = false;
            StatusText.Text = string.Empty;
            HideError();
        }

        private void UpdateChips()
        {
            PriorityLow.IsChecked = _priority == 1;
            PriorityNormal.IsChecked = _priority == 2;
            PriorityHigh.IsChecked = _priority == 3;

            RepeatNone.IsChecked = _recurrence == "none";
            RepeatDaily.IsChecked = _recurrence == "daily";
            RepeatWeekly.IsChecked = _recurrence == "weekly";
            RepeatMonthly.IsChecked = _recurrence == "monthly";
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            HideError();

            string title = TitleInput.Text.Trim();
            if (title.Length == 0)
            {
                ShowError("Give the task a title before saving.");
                return;
            }

            _priority = PriorityHigh.IsChecked == true ? 3 : PriorityLow.IsChecked == true ? 1 : 2;
            _recurrence = RepeatDaily.IsChecked == true ? "daily"
                : RepeatWeekly.IsChecked == true ? "weekly"
                : RepeatMonthly.IsChecked == true ? "monthly"
                : "none";
            UpdateChips();

            DateTime? due = null;
            string dueText = DueInput.Text.Trim();
            if (dueText.Length > 0)
            {
                DateTime? parsed = ModuleUtil.ParseLocalDateTime(dueText);
                if (!parsed.HasValue)
                {
                    ShowError("Could not read the due date. Try 14:30, 2026-11-20 or 11/20 09:00.");
                    return;
                }
                due = parsed.Value.ToUniversalTime();
            }

            var task = new TaskItem
            {
                Id = _editingId,
                Title = title,
                Notes = NotesInput.Text,
                Priority = _priority,
                DueUtc = due,
                CategoryName = CategoryInput.Text.Trim(),
                ProjectName = ProjectInput.Text.Trim(),
                Recurrence = _recurrence,
            };

            string id = _module.Save(task);
            if (id == null)
            {
                ShowError("Could not save the task.");
                return;
            }

            _editingId = id;
            EditorTitle.Text = "Edit task";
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
                StatusText.Text = "Click delete again to remove this task.";
                return;
            }

            _module.DeleteTask(_editingId);
            ClearEditor();
            StatusText.Text = "Task deleted";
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
                _module.SetView(view);
            }
        }

        private void Priority_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement element && element.Tag is string tag
                && int.TryParse(tag, out int priority))
            {
                _priority = priority;
                UpdateChips();
                StatusText.Text = string.Empty;
            }
        }

        private void Repeat_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement element && element.Tag is string rule)
            {
                _recurrence = rule;
                UpdateChips();
                StatusText.Text = string.Empty;
            }
        }

        private void Search_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncing) return;
            _module.SetSearch(SearchBox.Text);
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
