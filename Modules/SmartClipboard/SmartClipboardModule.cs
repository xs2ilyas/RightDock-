using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using RightDock.Data;
using RightDock.Services;

namespace RightDock.Modules.SmartClipboard
{
    internal sealed class SmartClipboardModule : ProductivityModule
    {
        private ModuleContext _context;
        private ClipboardStore _history;
        private SnippetStore _snippets;

        private ClipboardMonitorService _monitor;
        private ForegroundTracker _foreground;
        private GlobalKeyboardHookService _hook;
        private TypingEngine _typing;

        private SmartClipboardConfig _config = new SmartClipboardConfig();
        private ClipboardPillWindow _pill;
        private DispatcherTimer _pillTimer;
        private DispatcherTimer _traceTimer;

        private bool _active;
        private string _requestedTab;

        internal event Action Changed;

        internal event Action TypingChanged;

        public override string Id => "smart-clipboard";

        public override string Name => "Smart Clipboard";

        public override string Description =>
            "Clipboard history and reusable snippets with a human-like typing engine.";

        public override string IconKey => "lucide:clipboard-list";

        internal SmartClipboardConfig Config => _config;

        /// <summary>True while the module is switched on.</summary>
        internal bool IsActive => _active;

        internal bool IsTyping => _typing != null && _typing.IsActive;

        internal string HotkeyLabel => SmartClipboardDefaults.FindHotkey(_config.Hotkey).Label;

        public override void Initialize(ModuleContext context)
        {
            _context = context;
            _history = new ClipboardStore(context.Database);
            _snippets = new SnippetStore(context.Database);
            _snippets.EnsureSeeded();

            _monitor = new ClipboardMonitorService();
            _monitor.TextCaptured += OnTextCaptured;

            _foreground = new ForegroundTracker();

            _hook = new GlobalKeyboardHookService();
            _hook.ChordPressed += OnHotkeyPressed;
            _hook.EscapePressed += OnEscapePressed;

            _typing = new TypingEngine();
            _typing.Progress += OnTypingProgress;

            _pillTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
            _pillTimer.Tick += (_, __) =>
            {
                _pillTimer.Stop();
                _pill?.Rest();
                ApplyPillSetting();
            };

            _traceTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _traceTimer.Tick += (_, __) =>
            {
                _traceTimer.Stop();
                _context?.CaptureScreenText?.Invoke();
            };

            LoadConfig();
        }

        public override void Activate()
        {
            _active = true;

            try
            {
                _foreground?.Start();
                _hook?.Start(_config.HotkeyEnabled
                    ? SmartClipboardDefaults.FindHotkey(_config.Hotkey).Keys
                    : Array.Empty<uint>());
                ApplyMonitoring();
            }
            catch (Exception ex)
            {
                Log.Error("Could not start Smart Clipboard services.", ex);
            }

            ApplyPillSetting();
            Changed?.Invoke();
        }

        public override void Deactivate()
        {
            _active = false;

            _typing?.Stop("Right Dock closed the typing job.");
            _traceTimer?.Stop();
            ClosePill();

            _hook?.Stop();
            _foreground?.Stop();
            _monitor?.Stop();
        }

        public override FrameworkElement CreateCompactView()
        {
            return new SmartClipboardCompactView(this);
        }

        public override FrameworkElement CreateExpandedView()
        {
            return new SmartClipboardExpandedView(this);
        }

        public override FrameworkElement CreateSettingsView()
        {
            return new SmartClipboardSettingsView(this);
        }

        internal void OpenSettings()
        {
            OpenManager("settings");
        }

        internal void OpenManager()
        {
            OpenManager("history");
        }

        internal void OpenManager(string tab)
        {
            _requestedTab = tab;
            _context?.OpenExpanded?.Invoke(Id);
        }

        internal string ConsumeRequestedTab()
        {
            string tab = _requestedTab;
            _requestedTab = null;
            return tab;
        }

        internal List<ClipboardEntry> QueryHistory(string search)
        {
            return _history?.Query(search, ClipboardStore.MaxHistoryLimit)
                ?? new List<ClipboardEntry>();
        }

        internal int HistoryCount()
        {
            return _history?.Count() ?? 0;
        }

        internal bool CopyHistory(ClipboardEntry entry, out string error)
        {
            return TryCopy(entry?.Content, out error);
        }

        internal bool CopyText(string text, out string error)
        {
            return TryCopy(text, out error);
        }

        internal void SetHistoryPinned(string entryId, bool pinned)
        {
            if (_history != null && _history.SetPinned(entryId, pinned))
            {
                Changed?.Invoke();
            }
        }

        internal bool DeleteHistory(string entryId)
        {
            bool deleted = _history != null && _history.Delete(entryId);
            if (deleted) Changed?.Invoke();
            return deleted;
        }

        internal int ClearHistory()
        {
            int removed = _history?.DeleteAll() ?? 0;
            if (removed > 0) Changed?.Invoke();
            return removed;
        }

        internal string SaveHistoryAsSnippet(ClipboardEntry entry, out string error)
        {
            error = null;
            if (entry == null || string.IsNullOrEmpty(entry.Content))
            {
                error = "There is nothing to save.";
                return null;
            }

            var item = new SnippetItem
            {
                Title = null,
                Content = entry.Content,
                CategoryId = null,
                IsPinned = false,
            };

            string id = _snippets?.Save(item);
            if (id == null)
            {
                error = "Could not save the snippet.";
                return null;
            }

            Changed?.Invoke();
            return id;
        }

        internal List<SnippetItem> QuerySnippets(string search, string categoryId, string tagId)
        {
            return _snippets?.Query(search, categoryId, tagId) ?? new List<SnippetItem>();
        }

        internal SnippetItem GetSnippet(string snippetId)
        {
            return _snippets?.Get(snippetId);
        }

        internal string SaveSnippet(string snippetId, string title, string content,
            string categoryId, bool pinned, string tags, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(content))
            {
                error = "Write the snippet content first.";
                return null;
            }

            var item = new SnippetItem
            {
                Id = string.IsNullOrWhiteSpace(snippetId) ? null : snippetId,
                Title = title,
                Content = content,
                CategoryId = string.IsNullOrWhiteSpace(categoryId) ? null : categoryId,
                IsPinned = pinned,
                Tags = ParseTags(tags),
            };

            string id = _snippets?.Save(item);
            if (id == null)
            {
                error = "Could not save the snippet.";
                return null;
            }

            Changed?.Invoke();
            return id;
        }

        internal bool DeleteSnippet(string snippetId)
        {
            bool deleted = _snippets != null && _snippets.Delete(snippetId);
            if (deleted) Changed?.Invoke();
            return deleted;
        }

        internal string DuplicateSnippet(string snippetId)
        {
            string id = _snippets?.Duplicate(snippetId);
            if (id != null) Changed?.Invoke();
            return id;
        }

        internal void SetSnippetPinned(string snippetId, bool pinned)
        {
            if (_snippets != null && _snippets.SetPinned(snippetId, pinned))
            {
                Changed?.Invoke();
            }
        }

        internal List<SnippetCategory> Categories()
        {
            return _snippets?.Categories() ?? new List<SnippetCategory>();
        }

        internal string AddCategory(string name, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(name))
            {
                error = "Enter a category name.";
                return null;
            }

            string id = _snippets?.AddCategory(name);
            if (id == null)
            {
                error = "That category name is already used.";
                return null;
            }

            Changed?.Invoke();
            return id;
        }

        internal bool RenameCategory(string categoryId, string name, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(name))
            {
                error = "Enter a category name.";
                return false;
            }

            if (_snippets == null || !_snippets.RenameCategory(categoryId, name))
            {
                error = "Could not rename the category. The name may already be used.";
                return false;
            }

            Changed?.Invoke();
            return true;
        }

        internal bool DeleteCategory(string categoryId, out string error)
        {
            error = null;
            if (_snippets == null || !_snippets.DeleteCategory(categoryId))
            {
                error = "Could not delete the category.";
                return false;
            }

            Changed?.Invoke();
            return true;
        }

        internal List<SnippetTag> Tags()
        {
            return _snippets?.Tags() ?? new List<SnippetTag>();
        }

        internal bool TryStartTyping(string text, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(text))
            {
                error = "There is nothing to type.";
                return false;
            }

            if (_typing == null || _typing.IsActive)
            {
                error = "A typing job is already running.";
                return false;
            }

            IntPtr target = _foreground?.LastExternalWindow ?? IntPtr.Zero;
            if (!ForegroundTracker.IsExternalWindow(target))
            {
                Log.Info("Typing request ignored: no external target window is focused.");
                error = "Click into the app you want to type in, then try again.";
                return false;
            }

            _context?.ClosePopup?.Invoke(Id);

            _pillTimer.Stop();
            EnsurePill().ShowTyping(new TypingProgress
            {
                State = TypingState.Countdown,
                Message = "Getting ready to type…",
            });
            TypingChanged?.Invoke();

            if (!_typing.Start(text, target, _config.TypingOptions()))
            {
                _pill?.Rest();
                ApplyPillSetting();
                error = "Typing could not start.";
                return false;
            }

            Log.Info("Typing started: " + text.Length + " characters to "
                + (ForegroundTracker.ProcessName(target) ?? "the target app") + ".");
            return true;
        }

        internal void StopTyping()
        {
            _typing?.Stop("Typing stopped.");
        }

        internal void PauseTyping()
        {
            _typing?.Pause();
        }

        internal void ResumeTyping()
        {
            _typing?.Resume();
        }

        internal void SaveGeneralSettings(bool monitoring, int historyLimit, bool hotkeyEnabled,
            string hotkeyKey, string excludedApps)
        {
            _config.MonitoringEnabled = monitoring;
            _config.HistoryLimit = historyLimit;
            _config.HotkeyEnabled = hotkeyEnabled;
            _config.Hotkey = hotkeyKey;
            _config.ExcludedApps = (excludedApps ?? string.Empty)
                .Split(new[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(name => name.Trim())
                .Where(name => name.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            _config = SmartClipboardDefaults.Normalize(_config);
            SaveConfig();

            _history?.EnforceLimit(_config.HistoryLimit);
            ApplyMonitoring();

            if (_hook != null)
            {
                _hook.SetChord(_config.HotkeyEnabled
                    ? SmartClipboardDefaults.FindHotkey(_config.Hotkey).Keys
                    : Array.Empty<uint>());
            }

            Changed?.Invoke();
        }

        internal void SaveTypingSettings(int startDelaySeconds, int intervalMs, bool randomVariation,
            string intensity, bool punctuationPauses, bool paragraphPauses, bool naturalPauses, string mistakes)
        {
            _config.NaturalPauses = naturalPauses;
            _config.TypingMistakes = mistakes;
            _config.StartDelaySeconds = startDelaySeconds;
            _config.IntervalMs = intervalMs;
            _config.RandomVariation = randomVariation;
            _config.VariationIntensity = intensity;
            _config.PunctuationPauses = punctuationPauses;
            _config.ParagraphPauses = paragraphPauses;

            _config = SmartClipboardDefaults.Normalize(_config);
            SaveConfig();
            Changed?.Invoke();
        }

        internal void SaveInterfaceSettings(bool showPreviews, bool showTimestamps)
        {
            _config.ShowPreviews = showPreviews;
            _config.ShowTimestamps = showTimestamps;
            SaveConfig();
            Changed?.Invoke();
        }

        private void OnTextCaptured(string text)
        {
            if (!_active || !_config.MonitoringEnabled || string.IsNullOrWhiteSpace(text)) return;

            try
            {
                if (IsForegroundExcluded()) return;

                ClipboardEntry latest = _history?.Latest();
                if (latest != null && string.Equals(latest.Content, text, StringComparison.Ordinal))
                {
                    return;
                }

                if (_history?.Add(text, _config.HistoryLimit) != null)
                {
                    Changed?.Invoke();
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not record clipboard text.", ex);
            }
        }

        private bool IsForegroundExcluded()
        {
            if (_config.ExcludedApps == null || _config.ExcludedApps.Count == 0) return false;

            string process = ForegroundTracker.ProcessName(NativeMethods.GetForegroundWindow());
            if (string.IsNullOrWhiteSpace(process)) return false;

            return _config.ExcludedApps.Any(name =>
                string.Equals(StripExeSuffix(name), process, StringComparison.OrdinalIgnoreCase));
        }

        private static string StripExeSuffix(string name)
        {
            string trimmed = (name ?? string.Empty).Trim();
            return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? trimmed.Substring(0, trimmed.Length - 4)
                : trimmed;
        }

        private void OnHotkeyPressed()
        {
            if (!_active || !_config.HotkeyEnabled) return;
            TypeLastCopied();
        }

        /// <summary>
        /// The shortcut: types what the pill shows, where the cursor is right now. Without anything
        /// copied the pill opens and says so.
        /// </summary>
        internal void TypeLastCopied()
        {
            if (IsTyping) return;

            string text = LastCopied()?.Content;
            if (string.IsNullOrEmpty(text))
            {
                _pillTimer.Stop();
                EnsurePill().OpenCard();
                return;
            }

            // With the cursor in RightDock itself, the text would land in whichever app was used before.
            string error = "Click into the app you want to type in, then press " + HotkeyLabel + " again.";
            if (ForegroundTracker.IsExternalWindow(NativeMethods.GetForegroundWindow()))
            {
                _foreground.CaptureCurrent();
                if (TryStartTyping(text, out error)) return;
            }

            EnsurePill();
            OnTypingProgress(new TypingProgress { State = TypingState.Failed, Message = error });
        }

        private void OnEscapePressed()
        {
            if (_typing != null && _typing.IsActive) _typing.Stop("Typing stopped with Escape.");
            else _pill?.Rest();
        }

        private void OnTypingProgress(TypingProgress progress)
        {
            if (progress == null) return;

            _pill?.ShowTyping(progress);

            bool terminal = progress.State == TypingState.Completed
                || progress.State == TypingState.Stopped
                || progress.State == TypingState.Failed;

            if (terminal)
            {
                TypingChanged?.Invoke();
                _pillTimer.Stop();
                _pillTimer.Interval = TimeSpan.FromMilliseconds(progress.State == TypingState.Failed ? 5000 : 1600);
                _pillTimer.Start();
            }
        }

        // ---- Pill --------------------------------------------------------------------------

        /// <summary>
        /// The pill rests at the bottom of the screen when it is switched on in Settings. Typing
        /// always borrows it to show progress, and then it goes away again if it is switched off.
        /// </summary>
        internal void ApplyPillSetting()
        {
            if (_typing != null && _typing.IsActive) return;

            if (_active && _context?.Settings?.ClipboardPillEnabled == true) EnsurePill();
            else ClosePill();
        }

        internal void TurnOffPill()
        {
            if (_context?.Settings == null) return;
            _context.Settings.ClipboardPillEnabled = false;
            SettingsStore.Save(_context.Settings);
            ApplyPillSetting();
        }

        /// <summary>
        /// The last text copied anywhere: not pinned items and not snippets. Null when there is none.
        /// </summary>
        internal ClipboardEntry LastCopied()
        {
            if (_config.MonitoringEnabled) return _history?.Latest();

            // Without a history the clipboard itself is the only place to look.
            try
            {
                if (ClipboardPrivacy.IsCurrentPrivate()) return null;
                string text = Clipboard.ContainsText() ? Clipboard.GetText() : null;
                return string.IsNullOrWhiteSpace(text) ? null : new ClipboardEntry { Content = text };
            }
            catch (COMException)
            {
                return null;
            }
        }

        /// <summary>Out of the way while a picture of the screen is taken.</summary>
        internal void SetPillHidden(bool hidden)
        {
            if (_pill == null) return;
            if (hidden) _pill.Hide();
            else _pill.Show();
        }

        /// <summary>
        /// Trace on the pill: closes the card, and a second later does the same as the shortcut
        /// for copying text from the screen.
        /// </summary>
        internal void TraceScreen()
        {
            _traceTimer.Stop();
            _traceTimer.Start();
            _pill?.Rest();
        }

        /// <summary>Text read from the screen: copied, kept in the history and shown in the pill.</summary>
        internal void TakeScreenText(string text)
        {
            if (!TryCopy(text, out string error))
            {
                _context?.Notifications?.Show("Could not copy the text", error);
                return;
            }

            if (_config.MonitoringEnabled)
            {
                _history?.Add(text, _config.HistoryLimit);
                Changed?.Invoke();
            }

            if (IsTyping) return;
            _pillTimer.Stop();
            EnsurePill().OpenCard();
        }

        /// <summary>The pill shrank again; when it is switched off in Settings it was only borrowed.</summary>
        internal void OnPillRested()
        {
            if (_context?.Settings?.ClipboardPillEnabled == true || IsTyping) return;
            _pillTimer.Stop();
            _pillTimer.Interval = TimeSpan.FromMilliseconds(260);
            _pillTimer.Start();
        }

        private ClipboardPillWindow EnsurePill()
        {
            if (_pill != null) return _pill;

            var pill = new ClipboardPillWindow(this);
            pill.Closed += (_, __) =>
            {
                if (ReferenceEquals(_pill, pill)) _pill = null;
            };
            _pill = pill;
            pill.Present();
            return pill;
        }

        private void ClosePill()
        {
            _pillTimer?.Stop();
            ClipboardPillWindow pill = _pill;
            _pill = null;
            pill?.Close();
        }

        private void ApplyMonitoring()
        {
            if (_monitor == null) return;

            if (_active && _config.MonitoringEnabled)
            {
                _monitor.Start();
            }
            else
            {
                _monitor.Stop();
            }
        }

        private bool TryCopy(string text, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(text))
            {
                error = "There is nothing to copy.";
                return false;
            }

            _monitor?.SuppressNextCapture(TimeSpan.FromMilliseconds(600));

            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    Clipboard.SetText(text);
                    return true;
                }
                catch (COMException)
                {
                    Thread.Sleep(40);
                }
                catch (Exception ex)
                {
                    Log.Error("Could not copy text to the clipboard.", ex);
                    error = "The clipboard is busy. Try again.";
                    return false;
                }
            }

            error = "The clipboard is busy. Try again.";
            return false;
        }

        private static List<string> ParseTags(string tags)
        {
            return (tags ?? string.Empty)
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(tag => tag.Trim())
                .Where(tag => tag.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        internal static string Preview(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;

            string flat = string.Join(" ", text
                .Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(part => part.Trim())
                .Where(part => part.Length > 0));

            if (flat.Length == 0) return string.Empty;
            return flat.Length <= max ? flat : flat.Substring(0, Math.Max(0, max - 1)).TrimEnd() + "…";
        }

        internal static string TagSummary(SnippetItem snippet)
        {
            if (snippet?.Tags == null || snippet.Tags.Count == 0) return string.Empty;
            return string.Join(", ", snippet.Tags);
        }

        /// <summary>What it asks for, its category and its tags, as far as it has them.</summary>
        internal static string SnippetMeta(SnippetItem snippet)
        {
            return string.Join(", ", new[] { TextBlanks.Describe(snippet?.Content), CategoryAndTags(snippet) }
                .Where(part => part.Length > 0));
        }

        internal static string CategoryAndTags(SnippetItem snippet)
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(snippet?.CategoryName)) parts.Add(snippet.CategoryName);
            if (snippet?.Tags != null && snippet.Tags.Count > 0)
            {
                parts.Add(string.Join(", ", snippet.Tags));
            }

            return string.Join(", ", parts);
        }

        private void LoadConfig()
        {
            try
            {
                string json = _context?.LoadModuleConfig?.Invoke(Id);
                if (!string.IsNullOrWhiteSpace(json))
                {
                    SmartClipboardConfig config =
                        JsonSerializer.Deserialize<SmartClipboardConfig>(json);
                    if (config != null) _config = config;
                }
            }
            catch (Exception ex)
            {
                _context?.LogError(
                    "Could not load Smart Clipboard settings; defaults will be used.", ex);
            }

            _config = SmartClipboardDefaults.Normalize(_config);
        }

        private void SaveConfig()
        {
            try
            {
                _context?.SaveModuleConfig?.Invoke(Id, JsonSerializer.Serialize(_config));
            }
            catch (Exception ex)
            {
                _context?.LogError("Could not save Smart Clipboard settings.", ex);
            }
        }
    }
}
