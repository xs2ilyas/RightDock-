using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using RightDock.Data;

namespace RightDock.Modules.Dashboard
{
    internal sealed class DashboardSnapshot
    {
        internal DateTime UpdatedLocal { get; set; }

        internal int FocusSessionsToday { get; set; }

        internal int FocusSecondsToday { get; set; }

        internal int[] FocusWeekSeconds { get; set; } = new int[7];

        internal TaskCounts Tasks { get; set; } = new TaskCounts();

        internal List<TaskItem> TodayTasks { get; set; } = new List<TaskItem>();

        internal int RemindersActive { get; set; }

        internal int RemindersOverdue { get; set; }

        internal string NextReminderText { get; set; } = "No active reminders";

        internal List<ReminderItem> UpcomingReminders { get; set; } = new List<ReminderItem>();

        internal int NotesActive { get; set; }

        internal int NotesPinned { get; set; }

        internal int NotesArchived { get; set; }

        internal List<NoteItem> RecentNotes { get; set; } = new List<NoteItem>();

        internal int PromptCount { get; set; }

        internal int ClipboardCount { get; set; }
    }

    /// <summary>Daily overview across focus, tasks, reminders, notes, prompts and the clipboard.</summary>
    internal sealed class DashboardModule : ProductivityModule
    {
        private ModuleContext _context;
        private TaskStore _tasks;
        private FocusStore _focus;
        private ReminderStore _reminders;
        private NoteStore _notes;
        private PromptStore _prompts;
        private ClipboardStore _clipboard;

        internal event Action Changed;

        internal DashboardSnapshot Snapshot { get; private set; } = new DashboardSnapshot();

        public override string Id => "dashboard";

        public override string Name => "Dashboard";

        public override string Description => "Your day at a glance: focus time, tasks, reminders and notes.";

        public override string IconKey => "lucide:layout-dashboard";

        public override void Initialize(ModuleContext context)
        {
            _context = context;
            _tasks = new TaskStore(context.Database);
            _focus = new FocusStore(context.Database);
            _reminders = new ReminderStore(context.Database);
            _notes = new NoteStore(context.Database);
            _prompts = new PromptStore(context.Database);
            _clipboard = new ClipboardStore(context.Database);
        }

        public override void Activate()
        {
            Refresh();
        }

        public override FrameworkElement CreateCompactView()
        {
            return new DashboardCompactView(this);
        }

        public override FrameworkElement CreateExpandedView()
        {
            return new DashboardExpandedView(this);
        }

        internal void Refresh()
        {
            try
            {
                var snapshot = new DashboardSnapshot { UpdatedLocal = DateTime.Now };

                FocusStats focus = _focus?.GetStats() ?? new FocusStats();
                snapshot.FocusSessionsToday = focus.TodaySessions;
                snapshot.FocusSecondsToday = focus.TodaySeconds;
                snapshot.FocusWeekSeconds = focus.DailySecondsOldestFirst;

                snapshot.Tasks = _tasks?.Counts(DateTime.Today) ?? new TaskCounts();
                snapshot.TodayTasks = (_tasks?.Query("today", null) ?? new List<TaskItem>())
                    .OrderBy(task => task.IsCompleted)
                    .ThenByDescending(task => task.IsOverdue)
                    .ThenByDescending(task => task.Priority)
                    .Take(6)
                    .ToList();

                List<ReminderItem> reminders = _reminders?.Active() ?? new List<ReminderItem>();
                DateTime now = DateTime.UtcNow;
                snapshot.RemindersActive = reminders.Count;
                snapshot.RemindersOverdue = reminders.Count(reminder => reminder.EffectiveDueUtc < now);
                snapshot.UpcomingReminders = reminders.OrderBy(reminder => reminder.EffectiveDueUtc).Take(5).ToList();

                ReminderItem nextReminder = reminders
                    .Where(reminder => reminder.EffectiveDueUtc >= now)
                    .OrderBy(reminder => reminder.EffectiveDueUtc)
                    .FirstOrDefault()
                    ?? reminders.FirstOrDefault();
                snapshot.NextReminderText = nextReminder == null
                    ? "No active reminders"
                    : nextReminder.Title + " · " + ModuleUtil.FormatDue(nextReminder.EffectiveDueUtc);

                List<NoteItem> notes = _notes?.Query(null) ?? new List<NoteItem>();
                snapshot.NotesActive = notes.Count;
                snapshot.NotesPinned = notes.Count(note => note.IsPinned);
                snapshot.NotesArchived = _notes?.CountArchived() ?? 0;
                snapshot.RecentNotes = notes
                    .OrderByDescending(note => note.IsPinned)
                    .ThenByDescending(note => note.UpdatedUtc)
                    .Take(4)
                    .ToList();

                snapshot.PromptCount = _prompts?.Query().Count ?? 0;
                snapshot.ClipboardCount = _clipboard?.Count() ?? 0;

                Snapshot = snapshot;
            }
            catch (Exception ex)
            {
                Services.Log.Error("Could not build the dashboard overview.", ex);
            }

            Changed?.Invoke();
        }

        internal static string Greeting(DateTime local)
        {
            if (local.Hour < 5) return "Good night";
            if (local.Hour < 12) return "Good morning";
            if (local.Hour < 17) return "Good afternoon";
            return "Good evening";
        }

        /// <summary>Opens another module's panel next to the dock (or its full view when it has no panel).</summary>
        internal void OpenModule(string moduleId)
        {
            _context?.OpenExpanded?.Invoke(moduleId);
        }

        /// <summary>Opens a module's small panel (used for modules without a full view).</summary>
        internal void OpenPanel(string moduleId)
        {
            _context?.ToggleCompact?.Invoke(moduleId);
        }

        internal void OpenFocusTimer()
        {
            _context?.ToggleCompact?.Invoke("focus");
        }

        internal void OpenDashboard()
        {
            _context?.OpenExpanded?.Invoke(Id);
        }
    }
}
