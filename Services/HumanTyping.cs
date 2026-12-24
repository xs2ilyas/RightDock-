using System;
using System.Collections.Generic;

namespace RightDock.Services
{
    internal enum KeyAction
    {
        Character,
        Enter,
        Tab,
        Backspace,

        /// <summary>Nothing to press: a character that has no key of its own, such as the CR of CRLF.</summary>
        None,
    }

    /// <summary>One key press and the wait after it.</summary>
    internal struct Keystroke
    {
        internal KeyAction Action;

        internal char Character;

        internal int DelayMs;

        /// <summary>How many characters of the text are finished once this key is pressed.</summary>
        internal int Done;
    }

    /// <summary>
    /// Plans how a person would type a text: an uneven rhythm, rests after sentences, the odd
    /// moment to think, and wrong keys that are noticed, removed with Backspace and typed again.
    /// The keys always add up to exactly the original text. Mistakes stay inside words of plain
    /// Latin letters, where one Backspace removes one letter in every app and autocorrect has not
    /// stepped in yet.
    /// </summary>
    internal static class HumanTyping
    {
        private const int MinDelayMs = 5;

        // Letters between two mistakes, so corrections never pile up.
        private const int MistakeGap = 9;

        private static readonly Dictionary<char, string> Neighbours = new Dictionary<char, string>
        {
            ['q'] = "wa", ['w'] = "qes", ['e'] = "wrd", ['r'] = "etf", ['t'] = "ryg", ['y'] = "tuh",
            ['u'] = "yij", ['i'] = "uok", ['o'] = "ipl", ['p'] = "ol", ['a'] = "qsz", ['s'] = "adw",
            ['d'] = "sfe", ['f'] = "dgr", ['g'] = "fht", ['h'] = "gjy", ['j'] = "hku", ['k'] = "jli",
            ['l'] = "ko", ['z'] = "xa", ['x'] = "zcs", ['c'] = "xvd", ['v'] = "cbf", ['b'] = "vng",
            ['n'] = "bmh", ['m'] = "nj",
        };

        internal static List<Keystroke> Plan(string text, TypingOptions options, Random random)
        {
            text ??= string.Empty;
            options ??= new TypingOptions();
            random ??= new Random();

            var plan = new List<Keystroke>(text.Length + 16);
            double mistakeRate = TypingTiming.MistakeRate(options.Mistakes);
            int lettersSinceMistake = 0;
            int wordsUntilThought = random.Next(7, 18);
            double tempo = 1;

            for (int index = 0; index < text.Length; index++)
            {
                char c = text[index];

                if (IsLetter(c) && mistakeRate > 0)
                {
                    lettersSinceMistake++;
                    if (lettersSinceMistake >= MistakeGap && random.NextDouble() < mistakeRate)
                    {
                        lettersSinceMistake = 0;
                        AddMistake(plan, text, index, options, tempo, random);
                    }
                }

                KeyAction action = c == '\n' ? KeyAction.Enter
                    : c == '\t' ? KeyAction.Tab
                    : c < 0x20 ? KeyAction.None
                    : KeyAction.Character;

                // A lone CR is a line break too; the CR of a CRLF pair is not pressed.
                if (c == '\r' && (index + 1 >= text.Length || text[index + 1] != '\n')) action = KeyAction.Enter;

                int delay = 0;
                if (action != KeyAction.None)
                {
                    delay = (int)Math.Round(Rhythm(options, random) * tempo * Effort(c, options));

                    char pauseAfter = action == KeyAction.Enter ? '\n' : c;
                    delay += TypingTiming.PunctuationPause(pauseAfter, options.IntervalMs,
                        options.PunctuationPauses, options.ParagraphPauses);

                    if (c == ' ')
                    {
                        delay += TypingTiming.WordPause(options.IntervalMs, options.RandomVariation);
                        if (options.NaturalPauses)
                        {
                            // Bursts and slower stretches: the pace drifts from word to word.
                            tempo = Clamp(tempo + (random.NextDouble() - 0.5) * 0.34, 0.8, 1.3);
                            if (--wordsUntilThought <= 0)
                            {
                                wordsUntilThought = random.Next(7, 18);
                                delay += Between(random, 4, 11, options.IntervalMs);
                            }
                            else if (index > 0 && IsSentenceEnd(text[index - 1]))
                            {
                                delay += Between(random, 2, 6, options.IntervalMs);
                            }
                        }
                    }
                }

                plan.Add(new Keystroke
                {
                    Action = action,
                    Character = c,
                    // The two halves of an emoji go out together.
                    DelayMs = action == KeyAction.None || char.IsHighSurrogate(c) ? 0 : Math.Max(MinDelayMs, delay),
                    Done = index + 1,
                });
            }

            MatchSpeed(plan, text.Length, options.IntervalMs);
            return plan;
        }

        internal static int TotalMs(IReadOnlyList<Keystroke> plan)
        {
            long total = 0;
            for (int i = 0; i < plan.Count; i++) total += plan[i].DelayMs;
            return (int)Math.Min(int.MaxValue, total);
        }

        /// <summary>Wrong keys, the moment of noticing, and the Backspaces. The right key comes next.</summary>
        private static void AddMistake(List<Keystroke> plan, string text, int index, TypingOptions options,
            double tempo, Random random)
        {
            char right = text[index];
            char next = index + 1 < text.Length ? text[index + 1] : '\0';
            int wrongKeys = 0;

            void Press(char c)
            {
                plan.Add(new Keystroke
                {
                    Action = KeyAction.Character,
                    Character = c,
                    DelayMs = Math.Max(MinDelayMs, (int)Math.Round(Rhythm(options, random) * tempo)),
                    Done = index,
                });
                wrongKeys++;
            }

            double kind = random.NextDouble();
            if (kind < 0.22 && IsLetter(next) && char.ToLowerInvariant(next) != char.ToLowerInvariant(right))
            {
                // Two letters in the wrong order: "teh".
                Press(next);
                Press(right);
            }
            else if (kind < 0.36)
            {
                // The key registers twice.
                Press(right);
                Press(right);
            }
            else
            {
                // The key next to the right one, sometimes noticed a few letters later.
                Press(Neighbour(right, random));
                int more = random.NextDouble() < 0.55 ? 0 : random.Next(1, 4);
                for (int ahead = 1; ahead <= more; ahead++)
                {
                    if (index + ahead >= text.Length || !IsLetter(text[index + ahead])) break;
                    Press(text[index + ahead]);
                }
            }

            Keystroke last = plan[plan.Count - 1];
            last.DelayMs += Between(random, 2, 5, options.IntervalMs);
            plan[plan.Count - 1] = last;

            for (int i = 0; i < wrongKeys; i++)
            {
                bool final = i == wrongKeys - 1;
                plan.Add(new Keystroke
                {
                    Action = KeyAction.Backspace,
                    DelayMs = Math.Max(MinDelayMs, (int)Math.Round(options.IntervalMs * (final ? 1.4 : 0.75))),
                    Done = index,
                });
            }
        }

        /// <summary>
        /// Pauses and corrections cost time; the keys in between go a little faster, so a whole
        /// text still comes out near the chosen speed.
        /// </summary>
        private static void MatchSpeed(List<Keystroke> plan, int characters, int intervalMs)
        {
            long total = TotalMs(plan);
            long wanted = (long)characters * TypingTiming.ClampInterval(intervalMs);
            if (total <= wanted || total == 0) return;

            double factor = Math.Max(0.55, (double)wanted / total);
            for (int i = 0; i < plan.Count; i++)
            {
                Keystroke stroke = plan[i];
                if (stroke.DelayMs == 0) continue;
                stroke.DelayMs = Math.Max(MinDelayMs, (int)Math.Round(stroke.DelayMs * factor));
                plan[i] = stroke;
            }
        }

        private static int Rhythm(TypingOptions options, Random random)
        {
            return TypingTiming.NextDelay(options.IntervalMs, options.RandomVariation, options.VariationIntensity, random);
        }

        /// <summary>Capitals, digits and symbols need a reach.</summary>
        private static double Effort(char c, TypingOptions options)
        {
            if (!options.NaturalPauses) return 1;
            if (char.IsUpper(c) || char.IsDigit(c)) return 1.35;
            return char.IsLetter(c) || c == ' ' ? 1 : 1.2;
        }

        /// <summary>A rest of a few key intervals, never absurdly short or long.</summary>
        private static int Between(Random random, int low, int high, int intervalMs)
        {
            double unit = Clamp(intervalMs, 40, 260);
            return (int)Math.Round(unit * (low + random.NextDouble() * (high - low)));
        }

        private static char Neighbour(char c, Random random)
        {
            string keys = Neighbours[char.ToLowerInvariant(c)];
            char wrong = keys[random.Next(keys.Length)];
            return char.IsUpper(c) ? char.ToUpperInvariant(wrong) : wrong;
        }

        private static bool IsLetter(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
        }

        private static bool IsSentenceEnd(char c)
        {
            return c == '.' || c == '!' || c == '?' || c == '…';
        }

        private static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(max, value));
        }
    }
}
