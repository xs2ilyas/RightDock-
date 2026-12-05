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

        internal string Message { get; set; } = string.Empty;
    }

    internal static class TypingTiming
    {
        internal const int MinIntervalMs = 10;
        internal const int MaxIntervalMs = 500;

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
