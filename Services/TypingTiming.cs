using System;

namespace RightDock.Services
{
    internal sealed class TypingOptions
    {
        internal int StartDelaySeconds { get; set; } = 1;

        internal int IntervalMs { get; set; } = 50;

        internal bool RandomVariation { get; set; } = true;

        internal string VariationIntensity { get; set; } = "medium";

        internal bool PunctuationPauses { get; set; } = true;

        internal bool ParagraphPauses { get; set; } = true;

        /// <summary>Stops to think now and then, and rests longer after a sentence.</summary>
        internal bool NaturalPauses { get; set; }

        /// <summary>How often a wrong key is hit and corrected: off, few, some or many.</summary>
        internal string Mistakes { get; set; } = TypingTiming.MistakesOff;
    }

    internal enum TypingState
    {
        Idle,
        Countdown,
        Typing,
        Paused,
        Completed,
        Stopped,
        Failed,
    }

    internal sealed class TypingProgress
    {
        internal TypingState State { get; set; }

        internal int Sent { get; set; }

        internal int Total { get; set; }

        /// <summary>Estimated time left; zero when unknown.</summary>
        internal int RemainingMs { get; set; }

        internal string Message { get; set; } = string.Empty;
    }

    internal static class TypingTiming
    {
        internal const int MinIntervalMs = 10;
        internal const int MaxIntervalMs = 500;

        internal const string MistakesOff = "off";
        internal const string MistakesFew = "few";
        internal const string MistakesSome = "some";
        internal const string MistakesMany = "many";

        // Typing speed counts five characters as one word.
        internal const int MinWordsPerMinute = 60000 / 5 / MaxIntervalMs;
        internal const int MaxWordsPerMinute = 60000 / 5 / MinIntervalMs;

        internal static int IntervalForSpeed(int wordsPerMinute)
        {
            int speed = Math.Max(MinWordsPerMinute, Math.Min(MaxWordsPerMinute, wordsPerMinute));
            return ClampInterval((int)Math.Round(60000.0 / 5 / speed));
        }

        internal static int SpeedForInterval(int intervalMs)
        {
            return (int)Math.Round(60000.0 / 5 / ClampInterval(intervalMs));
        }

        internal static string NormalizeMistakes(string level)
        {
            string value = (level ?? string.Empty).Trim().ToLowerInvariant();
            return value == MistakesFew || value == MistakesSome || value == MistakesMany ? value : MistakesOff;
        }

        /// <summary>Chance of a mistake on one letter.</summary>
        internal static double MistakeRate(string level)
        {
            switch (NormalizeMistakes(level))
            {
                case MistakesFew: return 0.012;
                case MistakesSome: return 0.028;
                case MistakesMany: return 0.055;
                default: return 0;
            }
        }

        internal static int ClampInterval(int milliseconds)
        {
            return Math.Max(MinIntervalMs, Math.Min(MaxIntervalMs, milliseconds));
        }

        internal static int ClampDelaySeconds(int seconds)
        {
            return Math.Max(0, Math.Min(10, seconds));
        }

        internal static double IntensityFactor(string intensity)
        {
            if (string.Equals(intensity, "low", StringComparison.OrdinalIgnoreCase)) return 0.25;
            if (string.Equals(intensity, "high", StringComparison.OrdinalIgnoreCase)) return 0.8;
            return 0.5;
        }

        internal static int NextDelay(int intervalMs, bool random, string intensity, Random rng)
        {
            int baseMs = ClampInterval(intervalMs);
            if (!random || rng == null) return baseMs;

            double factor = IntensityFactor(intensity);
            double multiplier = 1 + ((rng.NextDouble() * 2) - 1) * factor;
            return Math.Max(5, (int)Math.Round(baseMs * multiplier));
        }

        internal static int PunctuationPause(char c, int intervalMs, bool punctuation, bool paragraph)
        {
            int baseMs = ClampInterval(intervalMs);

            if (c == '\n') return paragraph ? Math.Max(120, baseMs * 3) : 0;
            if (!punctuation) return 0;

            if (c == '.' || c == '!' || c == '?' || c == '…') return Math.Max(90, baseMs * 2);
            if (c == ',' || c == ';' || c == ':') return Math.Max(50, baseMs);
            return 0;
        }

        internal static int WordPause(int intervalMs, bool random)
        {
            return random ? Math.Max(20, ClampInterval(intervalMs) / 2) : 0;
        }
    }
}
