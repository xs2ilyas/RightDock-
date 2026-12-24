using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace RightDock.Modules
{
    /// <summary>
    /// Blanks in reusable text: "Hi {name}, your order from {date} is ready." {date} and {time}
    /// fill themselves in, any other name is asked for. Braces in program code are left alone.
    /// </summary>
    internal static class TextBlanks
    {
        internal readonly struct Part
        {
            internal Part(string text, string name)
            {
                Text = text;
                Name = name;
            }

            /// <summary>The text as written, braces included for a blank.</summary>
            internal string Text { get; }

            /// <summary>The name of the blank, or null for ordinary text.</summary>
            internal string Name { get; }
        }

        // Not a blank: ${name}, {{name}}, f(x){name}, \textbf{name}, {"json"}, { spaced }.
        private static readonly Regex Pattern = new Regex(
            @"(?<![\$\{\)]|\\\p{L}+)\{(\p{L}(?:[\p{L}\p{M}\p{N} _'-]{0,38}[\p{L}\p{M}\p{N}])?)\}(?!\})",
            RegexOptions.CultureInvariant);

        internal static List<Part> Split(string text)
        {
            var parts = new List<Part>();
            int from = 0;
            foreach (Match match in Pattern.Matches(text ?? string.Empty))
            {
                if (match.Index > from) parts.Add(new Part(text.Substring(from, match.Index - from), null));
                parts.Add(new Part(match.Value, match.Groups[1].Value));
                from = match.Index + match.Length;
            }

            if (from < (text ?? string.Empty).Length) parts.Add(new Part(text.Substring(from), null));
            return parts;
        }

        /// <summary>The blanks to ask for, in the order they appear, each once.</summary>
        internal static List<string> ToAsk(string text)
        {
            return Split(text)
                .Where(part => part.Name != null && Automatic(part.Name, DateTime.MinValue, CultureInfo.InvariantCulture) == null)
                .Select(part => part.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>Fills in the answers; a blank without one stays as it was written.</summary>
        internal static string Fill(string text, IReadOnlyDictionary<string, string> answers, DateTime now, CultureInfo culture = null)
        {
            return string.Concat(Split(text).Select(part =>
                part.Name == null ? part.Text : Answer(part.Name, answers, now, culture) ?? part.Text));
        }

        /// <summary>What goes in a blank, or null while it is still open.</summary>
        internal static string Answer(string name, IReadOnlyDictionary<string, string> answers, DateTime now, CultureInfo culture = null)
        {
            string automatic = Automatic(name, now, culture ?? CultureInfo.CurrentCulture);
            if (automatic != null) return automatic;
            return answers != null && answers.TryGetValue(name, out string answer) && !string.IsNullOrEmpty(answer) ? answer : null;
        }

        /// <summary>"Asks for name and amount", or empty when nothing is asked.</summary>
        internal static string Describe(string text)
        {
            List<string> names = ToAsk(text);
            if (names.Count == 0) return string.Empty;
            if (names.Count == 1) return "Asks for " + names[0];
            if (names.Count > 3) return "Asks for " + names[0] + ", " + names[1] + " and " + (names.Count - 2) + " more";
            return "Asks for " + string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];
        }

        private static string Automatic(string name, DateTime now, CultureInfo culture)
        {
            if (string.Equals(name, "date", StringComparison.OrdinalIgnoreCase)) return now.ToString(DatePattern(culture), culture);
            if (string.Equals(name, "time", StringComparison.OrdinalIgnoreCase)) return now.ToString("t", culture);
            return null;
        }

        /// <summary>The long date of the computer's region without the weekday.</summary>
        private static string DatePattern(CultureInfo culture)
        {
            string pattern = Regex.Replace(culture.DateTimeFormat.LongDatePattern, @"[,\s]*dddd[,\s]*", " ").Trim();
            return pattern.Length > 1 ? pattern : "d MMMM yyyy";
        }
    }
}
