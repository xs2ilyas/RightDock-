using System;
using System.Text.Json;

namespace RightDock.Modules.Focus
{
    internal sealed class ScreenBreaksConfig
    {
        public bool ScreenBreakEnabled { get; set; }

        public int ScreenBreakMinutes { get; set; } = 30;

        public string LastBreakDate { get; set; } = string.Empty;

        public int BreaksToday { get; set; }
    }

    /// <summary>Reminders to look away from the screen, separate from the focus timer.</summary>
    internal sealed class ScreenBreaks
    {
        private const string Key = "focus:screenbreak";

        private readonly ModuleContext _context;
        private readonly Func<bool> _onBreak;
        private readonly Action _open;
        private readonly ScreenBreaksConfig _config;
        private DateTime _nextUtc;

        /// <param name="onBreak">True while a focus break runs; a reminder is not needed then.</param>
        internal ScreenBreaks(ModuleContext context, Func<bool> onBreak, Action open)
        {
            _context = context;
            _onBreak = onBreak;
            _open = open;
            _config = Load(context);
        }

        internal event Action Changed;

        internal bool Enabled => _config.ScreenBreakEnabled;

        internal int Minutes => _config.ScreenBreakMinutes;

        internal string Status
        {
            get
            {
                if (!Enabled) return "Off";
                int today = _config.LastBreakDate == Today ? _config.BreaksToday : 0;
                return "Next at " + _nextUtc.ToLocalTime().ToString("HH:mm") + (today == 0 ? string.Empty : ", " + today + " today");
            }
        }

        internal void Start()
        {
            _context?.Scheduler?.Cancel(Key);
            if (!Enabled) return;

            TimeSpan interval = TimeSpan.FromMinutes(Minutes);
            _nextUtc = DateTime.UtcNow.Add(interval);
            _context?.Scheduler?.Schedule(Key, _nextUtc, () =>
            {
                _nextUtc = DateTime.UtcNow.Add(interval);
                if (_onBreak()) Changed?.Invoke();
                else RemindNow();
            }, interval);
        }

        internal void Stop()
        {
            _context?.Scheduler?.Cancel(Key);
        }

        internal void SetEnabled(bool enabled)
        {
            _config.ScreenBreakEnabled = enabled;
            Restart();
        }

        internal void SetMinutes(int minutes)
        {
            _config.ScreenBreakMinutes = Clamp(minutes);
            Restart();
        }

        internal void RemindNow()
        {
            _context?.Notifications?.Show("Screen break",
                "Look 20 feet away for 20 seconds, then stand up and stretch.", _open);
            if (_config.LastBreakDate != Today) _config.BreaksToday = 0;
            _config.LastBreakDate = Today;
            _config.BreaksToday++;
            Save();
            Changed?.Invoke();
        }

        private static string Today => DateTime.Today.ToString("yyyy-MM-dd");

        private static int Clamp(int minutes) => Math.Max(1, Math.Min(240, minutes));

        private void Restart()
        {
            Save();
            Start();
            Changed?.Invoke();
        }

        private void Save()
        {
            _context?.SaveModuleConfig?.Invoke("focus", JsonSerializer.Serialize(_config));
        }

        /// <summary>Until 2.2 these settings belonged to Quick Tools, so the first start takes them over.</summary>
        internal static ScreenBreaksConfig Load(ModuleContext context)
        {
            foreach (string owner in new[] { "focus", "quicktools" })
            {
                try
                {
                    string json = context?.LoadModuleConfig?.Invoke(owner);
                    if (json == null || !json.Contains(nameof(ScreenBreaksConfig.ScreenBreakMinutes))) continue;

                    ScreenBreaksConfig config = JsonSerializer.Deserialize<ScreenBreaksConfig>(json);
                    config.ScreenBreakMinutes = Clamp(config.ScreenBreakMinutes);
                    return config;
                }
                catch (JsonException ex)
                {
                    context.LogError("Could not load the screen break settings.", ex);
                }
            }

            return new ScreenBreaksConfig();
        }
    }
}
