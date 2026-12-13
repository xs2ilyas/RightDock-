using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using RightDock.Data;

namespace RightDock.Modules.Dashboard
{
    public partial class DashboardCompactView : UserControl
    {
        private readonly DashboardModule _module;

        internal DashboardCompactView(DashboardModule module)
        {
            _module = module;
            InitializeComponent();

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _module.Changed += Refresh;
            _module.Refresh();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _module.Changed -= Refresh;
        }

        private void Refresh()
        {
            DashboardSnapshot snapshot = _module.Snapshot;
            DateTime now = snapshot.UpdatedLocal == default ? DateTime.Now : snapshot.UpdatedLocal;

            GreetingText.Text = DashboardModule.Greeting(now);
            DateText.Text = now.ToString("dddd, MMMM d");
            UpdatedText.Text = "Updated " + now.ToString("HH:mm");

            BuildTiles(snapshot);
            BuildTasks(snapshot);
            BuildReminder(snapshot);
        }

        private void BuildTiles(DashboardSnapshot snapshot)
        {
            TileGrid.Children.Clear();

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:timer", Palette.Accent, Palette.AccentSoft,
                ModuleUtil.FormatMinutes(snapshot.FocusSecondsToday), "Focus today",
                DashboardUi.Plural(snapshot.FocusSessionsToday, "session", "sessions"),
                () => _module.OpenFocusTimer(), 19));

            TaskCounts tasks = snapshot.Tasks;
            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:clipboard-list", Palette.Info, Palette.InfoSoft,
                tasks.DueToday.ToString(), "Tasks due",
                tasks.Overdue > 0 ? tasks.Overdue + " overdue" : tasks.CompletedToday + " done today",
                () => _module.OpenModule("tasks"), 19));

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:bell", Palette.Warning, Palette.WarningSoft,
                snapshot.RemindersActive.ToString(), "Reminders",
                snapshot.RemindersOverdue > 0 ? snapshot.RemindersOverdue + " overdue" : "All on time",
                () => _module.OpenModule("reminders"), 19));

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:notebook-pen", Palette.Lilac, Palette.LilacSoft,
                snapshot.NotesActive.ToString(), "Notes",
                snapshot.NotesPinned > 0 ? snapshot.NotesPinned + " pinned" : "None pinned",
                () => _module.OpenModule("notes"), 19));
        }

        private void BuildTasks(DashboardSnapshot snapshot)
        {
            TaskPanel.Children.Clear();

            var open = snapshot.TodayTasks.Where(task => !task.IsCompleted).Take(3).ToList();
            TaskCountText.Text = snapshot.Tasks.CompletedToday > 0
                ? snapshot.Tasks.CompletedToday + " done"
                : string.Empty;

            if (open.Count == 0)
            {
                TaskPanel.Children.Add(DashboardUi.Empty(snapshot.Tasks.CompletedToday > 0
                    ? "Everything for today is done. Nice work."
                    : "Nothing due today."));
                return;
            }

            foreach (TaskItem task in open)
            {
                TaskPanel.Children.Add(DashboardUi.Row(this, task.Title, DashboardUi.TaskMeta(task),
                    ModuleUtil.PriorityBrush(task.Priority), null, null, null,
                    () => _module.OpenModule("tasks"),
                    metaBrush: task.IsOverdue ? Palette.Danger : null));
            }
        }

        private void BuildReminder(DashboardSnapshot snapshot)
        {
            ReminderPanel.Children.Clear();

            ReminderItem next = snapshot.UpcomingReminders.FirstOrDefault();
            if (next == null)
            {
                ReminderPanel.Children.Add(DashboardUi.Empty("No active reminders."));
                return;
            }

            bool overdue = next.IsOverdue;
            ReminderPanel.Children.Add(DashboardUi.Row(this, next.Title, ModuleUtil.FormatDue(next.EffectiveDueUtc),
                overdue ? Palette.Danger : Palette.Warning,
                overdue ? "Overdue" : ModuleUtil.RecurrenceLabel(next.Recurrence),
                overdue ? Palette.Danger : Palette.TextSecondary,
                overdue ? Palette.DangerSoft : Palette.Control,
                () => _module.OpenModule("reminders")));
        }

        private void StartFocus_Click(object sender, RoutedEventArgs e)
        {
            _module.OpenFocusTimer();
        }
    }
}
