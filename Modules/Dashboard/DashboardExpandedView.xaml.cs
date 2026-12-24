using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RightDock.Data;

namespace RightDock.Modules.Dashboard
{
    public partial class DashboardExpandedView : UserControl, IPanelHeadline
    {
        private readonly DashboardModule _module;

        internal DashboardExpandedView(DashboardModule module)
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
            _module.Refresh();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _module.Changed -= Refresh;
            ModuleAccent.Changed -= Refresh;
        }

        private void Refresh()
        {
            DashboardSnapshot snapshot = _module.Snapshot;
            DateTime now = snapshot.UpdatedLocal == default ? DateTime.Now : snapshot.UpdatedLocal;

            SetHeadline(DashboardModule.Greeting(now),
                now.ToString("dddd, MMMM d") + ". " + DashboardUi.DaySummary(snapshot) + ".");

            BuildTiles(snapshot);
            BuildWeek(snapshot);
            BuildTasks(snapshot);
            BuildReminders(snapshot);
            BuildNotes(snapshot);
        }

        private void BuildTiles(DashboardSnapshot snapshot)
        {
            TileGrid.Children.Clear();

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:timer", ModuleAccent.Focus,
                ModuleUtil.FormatMinutes(snapshot.FocusSecondsToday), "Focus today",
                DashboardUi.Plural(snapshot.FocusSessionsToday, "session", "sessions"),
                () => _module.OpenModule("focus")));

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:clipboard-list", ModuleAccent.Tasks,
                snapshot.Tasks.DueToday.ToString(), "Tasks due",
                snapshot.Tasks.Overdue > 0 ? snapshot.Tasks.Overdue + " overdue" : "None overdue",
                () => _module.OpenModule("tasks")));

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:check", ModuleAccent.QuickTools,
                snapshot.Tasks.CompletedToday.ToString(), "Done today", "Completed tasks",
                () => _module.OpenModule("tasks")));

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:bell", ModuleAccent.Reminders,
                snapshot.RemindersActive.ToString(), "Reminders",
                snapshot.RemindersOverdue > 0 ? snapshot.RemindersOverdue + " overdue" : "All on time",
                () => _module.OpenModule("reminders")));

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:notebook-pen", ModuleAccent.Notes,
                snapshot.NotesActive.ToString(), "Notes",
                snapshot.NotesPinned + " pinned",
                () => _module.OpenModule("notes")));

            TileGrid.Children.Add(DashboardUi.StatTile(this, "lucide:sparkles", ModuleAccent.Prompts,
                snapshot.PromptCount.ToString(), "Prompts",
                DashboardUi.Plural(snapshot.ClipboardCount, "clip saved", "clips saved"),
                () => _module.OpenPanel("prompts")));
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
                    Background = value > 0 ? (today ? ModuleAccent.Focus.Brush : ModuleAccent.Focus.Line) : Brushes.Transparent,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    ToolTip = value > 0 ? ModuleUtil.FormatMinutes(value) : "No focus",
                });
                bars.Children.Add(new TextBlock
                {
                    Text = value > 0 ? (value / 60) + "m" : string.Empty,
                    FontSize = 10.5,
                    Foreground = Palette.TextMuted,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                });

                var column = new StackPanel();
                column.Children.Add(bars);
                column.Children.Add(new TextBlock
                {
                    Text = ModuleUtil.FormatDay(DateTime.Today.AddDays(i - 6)),
                    FontSize = 11.5,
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
                TaskPanel.Children.Add(PanelUi.Empty("Nothing due today. Add tasks in the Tasks module."));
                return;
            }

            foreach (TaskItem task in snapshot.TodayTasks)
            {
                TaskPanel.Children.Add(DashboardUi.Row(this, task.Title, DashboardUi.TaskMeta(task),
                    task.IsCompleted ? Palette.TextMuted : ModuleUtil.PriorityBrush(task.Priority),
                    task.IsCompleted ? "Done" : ModuleUtil.PriorityName(task.Priority),
                    Palette.TextSecondary, Palette.Control,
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
                ReminderPanel.Children.Add(PanelUi.Empty("No active reminders."));
                return;
            }

            foreach (ReminderItem reminder in snapshot.UpcomingReminders)
            {
                bool overdue = reminder.IsOverdue;
                ReminderPanel.Children.Add(DashboardUi.Row(this, reminder.Title,
                    ModuleUtil.FormatDue(reminder.EffectiveDueUtc),
                    overdue ? Palette.Danger : ModuleAccent.Reminders.Brush,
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
                NotePanel.Children.Add(PanelUi.Empty("No notes yet."));
                return;
            }

            foreach (NoteItem note in snapshot.RecentNotes)
            {
                string meta = (string.IsNullOrWhiteSpace(note.Category) ? string.Empty : note.Category + ", ")
                    + ModuleUtil.FormatHistoryTime(note.UpdatedUtc);
                NotePanel.Children.Add(DashboardUi.Row(this, note.DisplayTitle, meta, ModuleAccent.Notes.Brush,
                    note.IsPinned ? "Pinned" : null, ModuleAccent.Notes.Brush, ModuleAccent.Notes.Soft,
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
