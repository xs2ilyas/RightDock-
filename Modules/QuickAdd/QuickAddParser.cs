using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace RightDock.Modules.QuickAdd
{
    internal enum QuickAddKind
    {
        Task,
        Reminder,
        Note,
    }

    internal sealed class QuickAddResult
    {
        internal QuickAddKind Kind { get; set; }

        /// <summary>The text without the date and time; for notes the text as typed.</summary>
        internal string Title { get; set; } = string.Empty;

        internal DateTime? DueLocal { get; set; }

        /// <summary>False when only a day was given and the time is the usual one for its kind.</summary>
        internal bool HasTime { get; set; }

        internal string Recurrence { get; set; } = "none";
    }

    /// <summary>
    /// Turns one typed line, such as "Call Ali tomorrow 5pm", into a task, a reminder or a note.
    /// A clock time makes it a reminder, a day alone gives a task its due date, and "note:",
    /// "todo" or "remind me" at the start decide it outright. Words that only look like a date
    /// ("Prepare weekly report", "today's news") stay in the text.
    /// </summary>
    internal static class QuickAddParser
    {
        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        /// <summary>Marks where a date or time was taken out, so the words around it can be tidied.</summary>
        private const string Gap = "\u0001";

        private const string FullDays = "monday|tuesday|wednesday|thursday|friday|saturday|sunday";
        private const string ShortDays = "mon|tues|tue|wed|thurs|thur|thu|fri|sat|sun";
        private const string Months = "january|february|march|april|may|june|july|august|september|october|november|december"
            + "|jan|feb|mar|apr|jun|jul|aug|sept|sep|oct|nov|dec";
        private const string Lead = @"(?:\b(?:on|by|for|from|starting|due)\s+)?";
        private const string Part = @"(?:\s+(?:in\s+the\s+)?(?<part>morning|afternoon|evening|night)\b)?";
        private const string NotOwner = @"(?!['’]s\b)";

        // What may follow a bare weekday or hour for it to count: the end, punctuation or a time.
        private const string TimeAhead = @"(?:at\s+)?\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm|a\.m\.|p\.m\.)?(?=\s*(?:$|[,.;!?\u0001]))";

        private static readonly Regex Typed = new Regex(@"^\s*(?:(?<kind>note|task|to-?do|reminder)\s*:\s*|(?<kind>to-?do)\s+)", Options);
        private static readonly Regex RemindMe = new Regex(@"^\s*(?:please\s+)?remind\s+me\s+(?:(?:to|about|that|of)\s+)?", Options);

        private static readonly Regex Every = new Regex(
            @"\bevery\s+(?:(?<unit>day|week|month)|(?<other>other\s+day)|(?<count>\d{1,3})\s+(?<many>days|weeks)|(?<day>" + FullDays + "|" + ShortDays + @"))\b" + NotOwner + Part, Options);
        private static readonly Regex Adverb = new Regex(@"\s(?<unit>daily|weekly|monthly)(?=\s*(?:$|[,.;!?\u0001]|at\s+\d|\d{1,2}(?::\d{2})?\s*(?:am|pm)\b))", Options);

        private static readonly Regex Relative = new Regex(
            @"\bin\s+(?<count>half\s+an|an?|\d{1,4}(?:[.,]\d)?)\s*(?<unit>minutes?|mins?|hours?|hrs?|h|days?|weeks?|months?)\b", Options);

        private static readonly Regex DayWord = new Regex(
            Lead + @"\b(?:the\s+)?(?<day>day\s+after\s+tomorrow|tomorrow|tmrw|tmr|today|tonight)\b" + NotOwner + Part, Options);
        private static readonly Regex Weekday = new Regex(
            @"(?:\b(?<lead>on|by|for|next|this|(?:on|by|for)\s+(?:next|this))\s+(?<day>" + FullDays + "|" + ShortDays + @")\b" + NotOwner + Part
            + @")|(?:\b(?<day>" + FullDays + "|" + ShortDays + @")\b" + NotOwner
            + @"(?:\s+(?:in\s+the\s+)?(?<part>morning|afternoon|evening|night)\b|(?=\s*(?:$|[,.;!?\u0001]))|(?=\s+(?:" + TimeAhead + @"|\u0001))))", Options);
        private static readonly Regex NextSpan = new Regex(@"\b" + Lead + @"next\s+(?<unit>week|month)\b" + NotOwner, Options);
        private static readonly Regex PartOnly = new Regex(@"\b(?:this|in\s+the)\s+(?<part>morning|afternoon|evening)\b|\bat\s+(?<part>night)\b", Options);

        private static readonly Regex DayMonth = new Regex(
            Lead + @"\b(?:the\s+)?(?<day>\d{1,2})(?:st|nd|rd|th)?\s+(?:of\s+)?(?<month>" + Months + @")\b\.?(?:,?\s+(?<year>20\d{2})\b)?" + Part, Options);
        private static readonly Regex MonthDay = new Regex(
            Lead + @"\b(?<month>" + Months + @")\b\.?\s+(?<day>\d{1,2})(?:st|nd|rd|th)?\b(?![:.]\d)(?!\s*(?:am|pm)\b)(?:,?\s+(?<year>20\d{2})\b)?" + Part, Options);
        private static readonly Regex Iso = new Regex(Lead + @"\b(?<year>20\d{2})-(?<month>\d{1,2})-(?<day>\d{1,2})\b" + Part, Options);
        private static readonly Regex Numeric = new Regex(
            Lead + @"\b(?<a>\d{1,2})(?<mark>[/.-])(?<b>\d{1,2})\k<mark>(?<year>(?:20)?\d{2})\b" + Part, Options);
        private static readonly Regex ShortNumeric = new Regex(@"\b(?:on|by)\s+(?<a>\d{1,2})/(?<b>\d{1,2})\b" + Part, Options);
        private static readonly Regex DayOfMonth = new Regex(@"\b(?:on|by)\s+the\s+(?<day>\d{1,2})(?:st|nd|rd|th)\b" + Part, Options);

        private static readonly Regex ClockSuffix = new Regex(
            @"(?:\b(?:at|by|from)\s+|@\s*)?\b(?<hour>1[0-2]|0?[1-9])(?:[:.](?<minute>[0-5]\d))?\s*(?<half>am|pm|a\.m\.|p\.m\.)(?!\w)", Options);
        private static readonly Regex Clock = new Regex(
            @"(?:\b(?:at|by|from)\s+|@\s*)?\b(?<hour>[01]?\d|2[0-3]):(?<minute>[0-5]\d)\b(?!:)", Options);
        private static readonly Regex BareHour = new Regex(
            @"(?:\bat\s+|@\s*)(?<hour>[01]?\d|2[0-3])(?:\s*o['’]?clock)?(?=\s*(?:$|[,.;!?\u0001]|(?:to|with|for|and|about)\b))", Options);
        private static readonly Regex Named = new Regex(@"\b(?:at\s+|by\s+)?(?<name>noon|midday|midnight)\b", Options);

        internal static bool DayComesFirst(CultureInfo culture)
        {
            string pattern = (culture ?? CultureInfo.InvariantCulture).DateTimeFormat.ShortDatePattern;
            return pattern.IndexOf('d') < pattern.IndexOf('M');
        }

        internal static QuickAddResult Parse(string input, DateTime now, bool dayFirst, QuickAddKind? chosen = null)
        {
            string text = (input ?? string.Empty).Trim();
            QuickAddKind? kind = null;

            Match typed = Typed.Match(text);
            if (typed.Success)
            {
                string word = typed.Groups["kind"].Value.ToLowerInvariant();
                kind = word == "note" ? QuickAddKind.Note : word == "reminder" ? QuickAddKind.Reminder : QuickAddKind.Task;
                text = text.Substring(typed.Length).Trim();
            }
            else
            {
                Match remind = RemindMe.Match(text);
                if (remind.Success)
                {
                    kind = QuickAddKind.Reminder;
                    text = text.Substring(remind.Length).Trim();
                }
            }

            // Picking a kind by hand beats every guess.
            kind = chosen ?? kind;
            if (kind == null && (text.IndexOf('\n') >= 0 || text.Length > 160)) kind = QuickAddKind.Note;
            if (kind == QuickAddKind.Note) return new QuickAddResult { Kind = QuickAddKind.Note, Title = text };

            var when = new When(now, dayFirst);
            string rest = when.Read(text);

            var result = new QuickAddResult
            {
                Kind = kind ?? (when.HasTime ? QuickAddKind.Reminder : QuickAddKind.Task),
                Recurrence = when.Recurrence,
                HasTime = when.HasTime,
            };

            string title = Tidy(rest);
            result.Title = title.Length == 0 ? Capital(text) : Capital(title);
            result.DueLocal = when.Resolve(result.Kind);
            if (result.Kind == QuickAddKind.Reminder && !when.Found)
            {
                // Like the reminder panel: nothing said means in an hour.
                result.DueLocal = Minute(now.AddHours(1));
                result.HasTime = true;
            }

            return result;
        }

        /// <summary>"Tomorrow at 17:00", "Friday", "Jan 8 at 09:30, every week".</summary>
        internal static string Describe(QuickAddResult result, DateTime now)
        {
            if (result?.DueLocal == null) return string.Empty;

            DateTime due = result.DueLocal.Value;
            int days = (due.Date - now.Date).Days;
            string day = days == 0 ? "Today"
                : days == 1 ? "Tomorrow"
                : days > 1 && days < 7 ? due.ToString("dddd", CultureInfo.InvariantCulture)
                : due.Year == now.Year || days >= 0 && days < 90 ? due.ToString("ddd, MMM d", CultureInfo.InvariantCulture)
                : due.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);

            string text = result.HasTime || result.Kind == QuickAddKind.Reminder
                ? day + " at " + due.ToString("HH:mm", CultureInfo.InvariantCulture)
                : day;

            switch (result.Recurrence)
            {
                case "none": return text;
                case "daily": return text + ", every day";
                case "weekly": return text + ", every week";
                case "monthly": return text + ", every month";
                default: return text + ", " + ModuleUtil.RecurrenceLabel(result.Recurrence).ToLowerInvariant();
            }
        }

        private static DateTime Minute(DateTime value)
        {
            return new DateTime(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0, value.Kind);
        }

        private static string Tidy(string text)
        {
            string tidy = Regex.Replace(text, @"\s*" + Gap + @"[\s,;]*(?=" + Gap + ")", string.Empty);
            tidy = Regex.Replace(tidy, @"\s*[,;–-]?\s*" + Gap + @"\s*$", string.Empty);
            tidy = Regex.Replace(tidy, @"^\s*" + Gap + @"\s*[,;:–-]?\s*(?:(?:to|that)\s+)?", string.Empty);
            tidy = Regex.Replace(tidy, @"\s*" + Gap + @"\s*(?=[,.;!?])", string.Empty);
            tidy = tidy.Replace(Gap, " ");
            tidy = Regex.Replace(tidy, @"\s{2,}", " ");
            return tidy.Trim().Trim(',', ';', ':').Trim();
        }

        private static string Capital(string text)
        {
            if (string.IsNullOrEmpty(text) || !char.IsLower(text[0])) return text;

            // "iPhone" and "eBay" keep their own spelling.
            if (text.Length > 1 && char.IsUpper(text[1])) return text;
            return char.ToUpper(text[0], CultureInfo.CurrentCulture) + text.Substring(1);
        }

        /// <summary>Collects the date and time while reading the text once per kind of expression.</summary>
        private sealed class When
        {
            private readonly DateTime _now;
            private readonly bool _dayFirst;
            private DateTime? _exact;
            private DateTime? _day;
            private bool _dayMayBeToday;
            private TimeSpan? _time;
            private bool _hourIsVague;
            private string _part;

            internal When(DateTime now, bool dayFirst)
            {
                _now = now;
                _dayFirst = dayFirst;
            }

            internal string Recurrence { get; private set; } = "none";

            internal bool HasTime => _exact.HasValue || _time.HasValue || _part != null;

            internal bool Found => HasTime || _day.HasValue || Recurrence != "none";

            internal string Read(string text)
            {
                // Clock times first: "Friday 5pm" needs the time out of the way to see the weekday.
                text = Take(text, ClockSuffix, match =>
                {
                    int hour = int.Parse(match.Groups["hour"].Value) % 12;
                    if (char.ToLowerInvariant(match.Groups["half"].Value[0]) == 'p') hour += 12;
                    return SetTime(hour, MinuteOf(match), false);
                });
                text = Take(text, Clock, match =>
                {
                    string typed = match.Groups["hour"].Value;
                    int hour = int.Parse(typed);
                    return SetTime(hour, MinuteOf(match), hour >= 1 && hour <= 11 && typed[0] != '0');
                });
                text = Take(text, Named, match =>
                {
                    bool midnight = match.Groups["name"].Value.Equals("midnight", StringComparison.OrdinalIgnoreCase);
                    return SetTime(midnight ? 24 : 12, 0, false);
                });

                text = Take(text, Every, ReadEvery);
                text = Take(text, Relative, ReadRelative);
                text = Take(text, DayWord, match =>
                {
                    string word = Regex.Replace(match.Groups["day"].Value.ToLowerInvariant(), @"\s+", " ");
                    int ahead = word == "day after tomorrow" ? 2 : word == "today" || word == "tonight" ? 0 : 1;
                    if (!SetDay(_now.Date.AddDays(ahead), match)) return false;
                    if (word == "tonight") _part = "night";
                    return true;
                });
                text = Take(text, Iso, match => ReadDate(match, "year", Number(match, "month"), Number(match, "day")));
                text = Take(text, Numeric, ReadNumeric);
                text = Take(text, ShortNumeric, ReadNumeric);
                text = Take(text, DayMonth, match => ReadDate(match, "year", MonthOf(match), Number(match, "day")));
                text = Take(text, MonthDay, match => ReadDate(match, "year", MonthOf(match), Number(match, "day")));
                text = Take(text, DayOfMonth, ReadDayOfMonth);
                text = Take(text, NextSpan, match => SetDay(
                    match.Groups["unit"].Value.StartsWith("w", StringComparison.OrdinalIgnoreCase)
                        ? _now.Date.AddDays(7)
                        : _now.Date.AddMonths(1), match));
                text = Take(text, Weekday, match => SetDay(
                    NextWeekday(match.Groups["day"].Value, match.Groups["lead"].Value), match, mayBeToday: true));
                text = Take(text, PartOnly, match =>
                {
                    if (_part != null) return false;
                    _part = match.Groups["part"].Value.ToLowerInvariant();
                    return true;
                });
                text = Take(text, BareHour, match =>
                {
                    string typed = match.Groups["hour"].Value;
                    int hour = int.Parse(typed);
                    return SetTime(hour, 0, hour >= 1 && hour <= 11 && typed[0] != '0');
                });
                text = Take(text, Adverb, match =>
                {
                    if (Recurrence != "none") return false;
                    Recurrence = match.Groups["unit"].Value.ToLowerInvariant();
                    return true;
                });
                return text;
            }

            internal DateTime? Resolve(QuickAddKind kind)
            {
                if (_exact.HasValue) return _exact;
                if (!Found) return null;

                TimeSpan? time = TimeOfDay();
                if (time.HasValue)
                {
                    DateTime due = (_day ?? _now.Date) + time.Value;

                    // Only a time that has passed today means tomorrow; so does today's weekday next week.
                    if (due <= _now && !_day.HasValue) due = due.AddDays(1);
                    else if (due <= _now && _dayMayBeToday) due = due.AddDays(7);
                    return due;
                }

                DateTime day = _day ?? _now.Date;
                if (_dayMayBeToday && day == _now.Date) day = day.AddDays(7);
                DateTime usual = day.AddHours(kind == QuickAddKind.Reminder ? 9 : 17);
                if (usual > _now || day < _now.Date) return usual;
                return kind == QuickAddKind.Reminder ? Minute(_now.AddHours(1)) : day.AddHours(23).AddMinutes(59);
            }

            private TimeSpan? TimeOfDay()
            {
                if (_time.HasValue)
                {
                    TimeSpan time = _time.Value;
                    if (!_hourIsVague) return time;

                    // "At 5" is the afternoon and "at 8" the morning, unless the text says otherwise.
                    bool late = _part == null ? time.Hours <= 6 : _part != "morning";
                    return late ? time.Add(TimeSpan.FromHours(12)) : time;
                }

                switch (_part)
                {
                    case "morning": return TimeSpan.FromHours(9);
                    case "afternoon": return TimeSpan.FromHours(15);
                    case "evening": return TimeSpan.FromHours(18);
                    case "night": return TimeSpan.FromHours(20);
                    default: return null;
                }
            }

            /// <summary>Takes out the first match that makes sense; the rest of the text stays as it is.</summary>
            private static string Take(string text, Regex pattern, Func<Match, bool> read)
            {
                foreach (Match match in pattern.Matches(text))
                {
                    if (read(match)) return text.Remove(match.Index, match.Length).Insert(match.Index, Gap);
                }

                return text;
            }

            private bool SetTime(int hour, int minute, bool vague)
            {
                if (_time.HasValue || _exact.HasValue) return false;
                _time = new TimeSpan(hour, minute, 0);
                _hourIsVague = vague;
                return true;
            }

            private bool SetDay(DateTime day, Match match, bool mayBeToday = false)
            {
                if (_day.HasValue || _exact.HasValue) return false;
                _day = day;
                _dayMayBeToday = mayBeToday;
                ReadPart(match);
                return true;
            }

            private void ReadPart(Match match)
            {
                string part = match.Groups["part"].Value;
                if (part.Length > 0) _part = part.ToLowerInvariant();
            }

            private bool ReadEvery(Match match)
            {
                if (Recurrence != "none") return false;

                if (match.Groups["day"].Success)
                {
                    if (!SetDay(NextWeekday(match.Groups["day"].Value, string.Empty), match, mayBeToday: true)) return false;
                    Recurrence = "weekly";
                    return true;
                }

                if (match.Groups["other"].Success) Recurrence = "custom:2";
                else if (match.Groups["count"].Success)
                {
                    int count = Number(match, "count");
                    if (match.Groups["many"].Value.StartsWith("w", StringComparison.OrdinalIgnoreCase)) count *= 7;
                    if (count < 1) return false;
                    Recurrence = count == 1 ? "daily" : count == 7 ? "weekly" : "custom:" + count;
                }
                else
                {
                    string unit = match.Groups["unit"].Value.ToLowerInvariant();
                    Recurrence = unit == "day" ? "daily" : unit + "ly";
                }

                ReadPart(match);
                return true;
            }

            private bool ReadRelative(Match match)
            {
                if (_day.HasValue || _exact.HasValue) return false;

                string typed = match.Groups["count"].Value.ToLowerInvariant();
                double count = typed.StartsWith("half", StringComparison.Ordinal) ? 0.5
                    : typed[0] == 'a' ? 1
                    : double.Parse(typed.Replace(',', '.'), CultureInfo.InvariantCulture);
                if (count <= 0) return false;

                string unit = match.Groups["unit"].Value.ToLowerInvariant();
                if (unit.StartsWith("mi", StringComparison.Ordinal)) _exact = Minute(_now.AddMinutes(count));
                else if (unit[0] == 'h') _exact = Minute(_now.AddHours(count));
                else if (unit[0] == 'd') return SetDay(_now.Date.AddDays(Math.Ceiling(count)), match);
                else if (unit[0] == 'w') return SetDay(_now.Date.AddDays(Math.Ceiling(count * 7)), match);
                else return SetDay(_now.Date.AddMonths((int)Math.Ceiling(count)), match);

                return !_time.HasValue || Undo();
            }

            /// <summary>"In 2 hours at 5pm" makes no sense; the clock time stays and the rest is text.</summary>
            private bool Undo()
            {
                _exact = null;
                return false;
            }

            private bool ReadNumeric(Match match)
            {
                int first = Number(match, "a");
                int second = Number(match, "b");
                bool dayFirst = first > 12 || (second <= 12 && _dayFirst);
                return ReadDate(match, "year", dayFirst ? second : first, dayFirst ? first : second);
            }

            private bool ReadDate(Match match, string yearGroup, int month, int day)
            {
                bool hasYear = match.Groups[yearGroup].Success;
                int year = hasYear ? Number(match, yearGroup) : _now.Year;
                if (year < 100) year += 2000;
                if (month < 1 || month > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return false;

                var date = new DateTime(year, month, day);
                if (!hasYear && date < _now.Date)
                {
                    if (day > DateTime.DaysInMonth(year + 1, month)) return false;
                    date = new DateTime(year + 1, month, day);
                }

                return SetDay(date, match);
            }

            private bool ReadDayOfMonth(Match match)
            {
                int day = Number(match, "day");
                if (day < 1 || day > 31) return false;

                var month = new DateTime(_now.Year, _now.Month, 1);
                for (int i = 0; i < 4; i++, month = month.AddMonths(1))
                {
                    if (day > DateTime.DaysInMonth(month.Year, month.Month)) continue;
                    DateTime date = month.AddDays(day - 1);
                    if (date >= _now.Date) return SetDay(date, match);
                }

                return false;
            }

            private DateTime NextWeekday(string name, string lead)
            {
                string start = name.Substring(0, 2).ToLowerInvariant();
                int wanted = Array.IndexOf(new[] { "su", "mo", "tu", "we", "th", "fr", "sa" }, start);
                int ahead = (wanted - (int)_now.DayOfWeek + 7) % 7;

                if (lead.IndexOf("next", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    // "Next Friday" is the Friday of next week, with weeks starting on Monday.
                    int sinceMonday = ((int)_now.DayOfWeek + 6) % 7;
                    int target = (wanted + 6) % 7;
                    ahead = 7 - sinceMonday + target;
                }

                return _now.Date.AddDays(ahead);
            }

            private static int MonthOf(Match match)
            {
                string name = match.Groups["month"].Value.Substring(0, 3).ToLowerInvariant();
                return Array.IndexOf(new[] { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" }, name) + 1;
            }

            private static int MinuteOf(Match match)
            {
                return match.Groups["minute"].Success ? Number(match, "minute") : 0;
            }

            private static int Number(Match match, string group)
            {
                return int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);
            }
        }
    }
}
