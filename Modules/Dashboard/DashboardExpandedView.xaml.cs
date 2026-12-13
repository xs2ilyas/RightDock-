using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RightDock.Data;

namespace RightDock.Modules.Dashboard
{
    public partial class DashboardExpandedView : UserControl
    {
        private readonly DashboardModule _module;

        internal DashboardExpandedView(DashboardModule module)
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

            string tasks = snapshot.Tasks.DueToday == 0
                ? "no tasks due"
                : DashboardUi.Plural(snapshot.Tasks.DueToday, "task", "tasks") + " due";
            string reminders = snapshot.RemindersActive == 0
                ? "no reminders"
                : DashboardUi.Plural(snapshot.RemindersActive, "reminder", "reminders");
            SummaryText.Text = now.ToString("dddd, MMMM d") + "  ·  " + tasks + ", " + reminders
                + ", " + ModuleUtil.FormatMinutes(snapshot.FocusSecondsToday) + " focused";

            BuildTiles(snapshot);
            BuildWeek(snapshot);
            BuildTasks(snapshot);
            BuildReminders(snapshot);
            BuildNotes(snapshot);
        }

        private void BuildTiles(DashboardSnapshot snapshot)
        {
            TileGrid.Children.Clear();

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:timer", Palette.Accent, Palette.AccentSoft,
                ModuleUtil.FormatMinutes(snapshot.FocusSecondsToday), "Focus today",
                DashboardUi.Plural(snapshot.FocusSessionsToday, "session", "sessions"),
                () => _module.OpenModule("focus"), 20));

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:clipboard-list", Palette.Info, Palette.InfoSoft,
                snapshot.Tasks.DueToday.ToString(), "Tasks due",
                snapshot.Tasks.Overdue > 0 ? snapshot.Tasks.Overdue + " overdue" : "None overdue",
                () => _module.OpenModule("tasks"), 20));

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:check", Palette.Accent, Palette.AccentSoft,
                snapshot.Tasks.CompletedToday.ToString(), "Done today", "Completed tasks",
                () => _module.OpenModule("tasks"), 20));

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:bell", Palette.Warning, Palette.WarningSoft,
                snapshot.RemindersActive.ToString(), "Reminders",
                snapshot.RemindersOverdue > 0 ? snapshot.RemindersOverdue + " overdue" : "All on time",
                () => _module.OpenModule("reminders"), 20));

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:notebook-pen", Palette.Lilac, Palette.LilacSoft,
                snapshot.NotesActive.ToString(), "Notes",
                snapshot.NotesPinned + " pinned · " + snapshot.NotesArchived + " archived",
                () => _module.OpenModule("notes"), 20));

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:sparkles", Palette.Rose, Palette.RoseSoft,
                snapshot.PromptCount.ToString(), "Prompts",
                DashboardUi.Plural(snapshot.ClipboardCount, "clip saved", "clips saved"),
                () => _module.OpenPanel("prompts"), 20));
        }

        private void BuildWeek(DashboardSnapshot snapshot)
        {
            WeekGrid.Children.Clear();

            int[] values = snapshot.FocusWeekSeconds ?? new int[7];
            int max = values.Length == 0 ? 0 : values.Max();
            int total = values.Sum();
            WeekTotalText.Text = total > 0 ? ModuleUtil.FormatMinutes(total) + " total" : "No focus time yet";

            for (int i = 0; i < values.Length; i++)
            {
                int value = values[i];
                bool today = i == values.Length - 1;
                double height = max <= 0 ? 4 : Math.Max(4, 74.0 * value / max);

                var bars = new Grid { Height = 92, VerticalAlignment = VerticalAlignment.Bottom };
                bars.Children.Add(new Border
                {
                    Width = 24,
                    Height = 78,
                    CornerRadius = new CornerRadius(7),
                    Background = Palette.Track,
                    VerticalAlignment = VerticalAlignment.Bottom,
                });
                bars.Children.Add(new Border
                {
                    Width = 24,
                    Height = height,
                    CornerRadius = new CornerRadius(7),
                    Background = value > 0 ? (today ? Palette.Accent : Palette.AccentSoftStrong) : Brushes.Transparent,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    ToolTip = value > 0 ? ModuleUtil.FormatMinutes(value) : "No focus",
                });
                bars.Children.Add(new TextBlock
                {
                    Text = value > 0 ? (value / 60) + "m" : string.Empty,
                    FontSize = 9.5,
                    Foreground = Palette.TextMuted,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                });

                var column = new StackPanel();
                column.Children.Add(bars);
                column.Children.Add(new TextBlock
                {
                    Text = ModuleUtil.FormatDay(DateTime.Today.AddDays(i - 6)),
                    FontSize = 10.5,
                    FontWeight = today ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = today ? Palette.Text : Palette.TextMuted,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 6, 0, 0),
                });

                WeekGrid.Children.Add(column);
            }
        }

        private void BuildTasks(DashboardSnapshot snapshot)
        {
            TaskPanel.Children.Clear();

            if (snapshot.TodayTasks.Count == 0)
            {
                TaskPanel.Children.Add(DashboardUi.Empty("Nothing due today. Add tasks in the Tasks module."));
                return;
            }

            foreach (TaskItem task in snapshot.TodayTasks)
            {
                TaskPanel.Children.Add(DashboardUi.Row(this, task.Title, DashboardUi.TaskMeta(task),
                    task.IsCompleted ? Palette.TextMuted : ModuleUtil.PriorityBrush(task.Priority),
                    task.IsCompleted ? "Done" : ModuleUtil.PriorityName(task.Priority),
                    task.IsCompleted ? Palette.Accent : Palette.TextSecondary,
                    task.IsCompleted ? Palette.AccentSoft : Palette.Control,
                    () => _module.OpenModule("tasks"),
                    strike: task.IsCompleted,
                    metaBrush: task.IsOverdue ? Palette.Danger : null));
            }
        }

        private void BuildReminders(DashboardSnapshot snapshot)
        {
            ReminderPanel.Children.Clear();

            if (snapshot.UpcomingReminders.Count == 0)
            {
                ReminderPanel.Children.Add(DashboardUi.Empty("No active reminders."));
                return;
            }

            foreach (ReminderItem reminder in snapshot.UpcomingReminders)
            {
                bool overdue = reminder.IsOverdue;
                ReminderPanel.Children.Add(DashboardUi.Row(this, reminder.Title,
                    ModuleUtil.FormatDue(reminder.EffectiveDueUtc),
                    overdue ? Palette.Danger : Palette.Warning,
                    overdue ? "Overdue" : ModuleUtil.RecurrenceLabel(reminder.Recurrence),
                    overdue ? Palette.Danger : Palette.TextSecondary,
                    overdue ? Palette.DangerSoft : Palette.Control,
                    () => _module.OpenModule("reminders")));
            }
        }

        private void BuildNotes(DashboardSnapshot snapshot)
        {
            NotePanel.Children.Clear();

            if (snapshot.RecentNotes.Count == 0)
            {
                NotePanel.Children.Add(DashboardUi.Empty("No notes yet."));
                return;
            }

            foreach (NoteItem note in snapshot.RecentNotes)
            {
                string meta = (string.IsNullOrWhiteSpace(note.Category) ? string.Empty : note.Category + " · ")
                    + ModuleUtil.FormatHistoryTime(note.UpdatedUtc);
                NotePanel.Children.Add(DashboardUi.Row(this, note.DisplayTitle, meta, Palette.Lilac,
                    note.IsPinned ? "Pinned" : null, Palette.Lilac, Palette.LilacSoft,
                    () => _module.OpenModule("notes")));
            }
        }

        private void StartFocus_Click(object sender, RoutedEventArgs e)
        {
            _module.OpenFocusTimer();
        }

        private void Refresh_Click(object sender, RoutedEventArgs e)
        {
            _module.Refresh();
        }

        private void OpenTasks_Click(object sender, RoutedEventArgs e)
        {
            _module.OpenModule("tasks");
        }

        private void OpenReminders_Click(object sender, RoutedEventArgs e)
        {
            _module.OpenModule("reminders");
        }

        private void OpenNotes_Click(object sender, RoutedEventArgs e)
        {
            _module.OpenModule("notes");
        }
    }
}
