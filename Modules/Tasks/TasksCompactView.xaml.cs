using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using RightDock.Data;

namespace RightDock.Modules.Tasks
{
    public partial class TasksCompactView : UserControl, IPanelHeadline
    {
        private readonly TasksModule _module;
        private bool _syncing;

        internal TasksCompactView(TasksModule module)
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
                List<TaskItem> tasks = _module.QueryToday();
                SetHeadline(TaskUi.TodayHeadline(tasks), TaskUi.TodayDetail(tasks));
                EmptyText.Visibility = tasks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                TaskPanel.Children.Clear();
                foreach (TaskItem task in tasks)
                {
                    TaskPanel.Children.Add(TaskUi.Row(this, task, false, _module.FocusStateOf(task),
                        done =>
                        {
                            if (!_syncing) _module.ToggleCompleted(task.Id, done);
                        },
                        () => _module.ToggleFocus(task),
                        () => _module.EditFromCompact(task.Id)));
                }
            }
            finally
            {
                _syncing = false;
            }
        }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            SubmitQuickAdd();
        }

        private void QuickAdd_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                SubmitQuickAdd();
            }
        }

        private void SubmitQuickAdd()
        {
            string title = QuickAdd.Text;
            if (string.IsNullOrWhiteSpace(title)) return;

            _module.AddQuick(title);
            QuickAdd.Text = string.Empty;
            QuickAdd.Focus();
        }

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            _module.OpenDashboard();
        }
    }
}
