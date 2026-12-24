using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using RightDock.Data;

namespace RightDock.Modules.Reminders
{
    public partial class RemindersCompactView : UserControl, IPanelHeadline
    {
        private readonly RemindersModule _module;
        private bool _syncing;

        internal RemindersCompactView(RemindersModule module)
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
                List<ReminderItem> items = _module.Active();
                SetHeadline(ReminderUi.Headline(items), ReminderUi.HeadlineDetail(items));
                EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                ReminderPanel.Children.Clear();
                foreach (ReminderItem item in items)
                {
                    ReminderPanel.Children.Add(ReminderUi.Row(this, item, false,
                        () =>
                        {
                            if (!_syncing) _module.Complete(item.Id);
                        },
                        minutes => _module.Snooze(item.Id, minutes),
                        () => _module.EditFromCompact(item.Id)));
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
