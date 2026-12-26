using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using RightDock.Data;

namespace RightDock.Modules.SmartClipboard
{
    public partial class SmartClipboardCompactView : UserControl, IPanelHeadline
    {
        private readonly SmartClipboardModule _module;
        private readonly DispatcherTimer _statusTimer;
        private readonly HashSet<string> _expandedIds = new HashSet<string>(StringComparer.Ordinal);

        private string _activeTab = "history";
        private string _pendingDeleteId;
        private FillInCard _filling;
        private bool _clearArmed;
        private bool _subscribed;

        internal SmartClipboardCompactView(SmartClipboardModule module)
        {
            _module = module;
            InitializeComponent();

            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
            _statusTimer.Tick += (_, __) =>
            {
                _statusTimer.Stop();
                StatusText.Visibility = Visibility.Collapsed;
                ResetClearButton();
            };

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
            if (!_subscribed)
            {
                _module.Changed += OnModuleChanged;
                _subscribed = true;
            }

            Refresh();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (_subscribed)
            {
                _module.Changed -= OnModuleChanged;
                _subscribed = false;
            }

            _statusTimer.Stop();
        }

        private void OnModuleChanged()
        {
            if (IsVisible) Refresh();
        }

        private void Search_TextChanged(object sender, TextChangedEventArgs e)
        {
            _pendingDeleteId = null;
            Refresh();
        }

        private void HistoryTab_Click(object sender, RoutedEventArgs e)
        {
            SetTab("history");
        }

        private void SnippetsTab_Click(object sender, RoutedEventArgs e)
        {
            SetTab("snippets");
        }

        private void SetTab(string tab)
        {
            _activeTab = tab;
            _pendingDeleteId = null;
            ResetClearButton();

            HistoryTab.IsChecked = tab == "history";
            SnippetsTab.IsChecked = tab == "snippets";
            ClearButton.Visibility = tab == "history" ? Visibility.Visible : Visibility.Collapsed;

            Refresh();
        }

        private void Refresh()
        {
            string search = SearchInput.Text?.Trim() ?? string.Empty;
            ItemPanel.Children.Clear();

            if (_activeTab == "history")
            {
                RefreshHistory(search);
            }
            else
            {
                RefreshSnippets(search);
            }
        }

        private void RefreshHistory(string search)
        {
            List<ClipboardEntry> items = _module.QueryHistory(search);
            int total = _module.HistoryCount();

            SetHeadline(total == 0 ? "Nothing copied yet" : total + (total == 1 ? " clip" : " clips"),
                _module.Config.HotkeyEnabled
                    ? _module.HotkeyLabel + " types the last one"
                    : "Keeps your last " + _module.Config.HistoryLimit + " copies");
            HintText.Text = "Type sends the text to the last app you used, one key at a time.";

            if (items.Count == 0)
            {
                EmptyText.Text = search.Length == 0
                    ? "No clipboard text yet. Copy something and it will appear here."
                    : "No history matches \"" + search + "\".";
                EmptyText.Visibility = Visibility.Visible;
                return;
            }

            EmptyText.Visibility = Visibility.Collapsed;

            for (int index = 0; index < items.Count; index++)
            {
                ItemPanel.Children.Add(BuildHistoryRow(items[index], index + 1));
            }
        }

        private void RefreshSnippets(string search)
        {
            List<SnippetItem> items = _module.QuerySnippets(search, null, null);

            SetHeadline(items.Count + (items.Count == 1 ? " snippet" : " snippets"), "Text you keep and reuse");
            HintText.Text = "Open the full view to add categories and tags.";

            if (items.Count == 0)
            {
                EmptyText.Text = search.Length == 0
                    ? "No snippets yet. Save one from history or open the full manager."
                    : "No snippets match \"" + search + "\".";
                EmptyText.Visibility = Visibility.Visible;
                return;
            }

            EmptyText.Visibility = Visibility.Collapsed;

            for (int index = 0; index < items.Count; index++)
            {
                ItemPanel.Children.Add(_filling?.ItemId == items[index].Id ? _filling : BuildSnippetRow(items[index]));
            }
        }

        private FrameworkElement BuildHistoryRow(ClipboardEntry entry, int position)
        {
            bool expanded = _expandedIds.Contains(entry.Id);
            bool armed = string.Equals(_pendingDeleteId, entry.Id, StringComparison.Ordinal);
            string item = "clipboard item " + position;

            var icons = new List<UIElement>();
            if (IsLongText(entry.Content))
            {
                icons.Add(PanelUi.IconButton(this, expanded ? PanelUi.GlyphLess : PanelUi.GlyphMore,
                    expanded ? "Show less" : "Show all of it", (expanded ? "Collapse " : "Expand ") + item,
                    () =>
                    {
                        if (expanded) _expandedIds.Remove(entry.Id);
                        else _expandedIds.Add(entry.Id);
                        Refresh();
                    }));
            }
            icons.Add(PanelUi.IconButton(this, PanelUi.GlyphSave, "Save as a snippet", "Save " + item + " as a snippet",
                () => SaveAsSnippet(entry)));
            icons.Add(ClipboardUi.PinButton(this, entry.IsPinned, item, () => _module.SetHistoryPinned(entry.Id, !entry.IsPinned)));
            icons.Add(PanelUi.DeleteButton(this, armed, item, () => DeleteHistory(entry)));

            Border card = ClipboardUi.Card(this, null, entry.Content, expanded,
                _module.Config.ShowTimestamps ? ModuleUtil.FormatHistoryTime(entry.CreatedUtc) : null,
                entry.IsPinned, item, () => CopyHistory(entry), () => TypeHistory(entry), icons);
            AutomationProperties.SetAutomationId(card, "ClipboardHistoryRow");
            return card;
        }

        private FrameworkElement BuildSnippetRow(SnippetItem snippet)
        {
            bool armed = string.Equals(_pendingDeleteId, snippet.Id, StringComparison.Ordinal);
            string item = "snippet " + snippet.Title;

            string meta = SmartClipboardModule.SnippetMeta(snippet);
            if (meta.Length == 0 && _module.Config.ShowTimestamps)
            {
                meta = ModuleUtil.FormatHistoryTime(snippet.UpdatedUtc);
            }

            var icons = new List<UIElement>
            {
                PanelUi.IconButton(this, PanelUi.GlyphEdit, "Edit in the full view", "Edit " + item,
                    () => _module.OpenManager("snippets")),
                ClipboardUi.PinButton(this, snippet.IsPinned, item, () => _module.SetSnippetPinned(snippet.Id, !snippet.IsPinned)),
                PanelUi.DeleteButton(this, armed, item, () => DeleteSnippet(snippet)),
            };

            Border card = ClipboardUi.Card(this, snippet.Title, _module.Config.ShowPreviews ? snippet.Content : null, false, meta,
                snippet.IsPinned, item, () => CopySnippet(snippet), () => TypeSnippet(snippet), icons);
            AutomationProperties.SetAutomationId(card, "ClipboardSnippetRow");
            return card;
        }

        private void CopyHistory(ClipboardEntry entry)
        {
            _pendingDeleteId = null;

            string error;
            bool copied = _module.CopyHistory(entry, out error);
            ShowStatus(copied ? "Copied to the clipboard." : error, !copied);
            Refresh();
        }

        private void CopySnippet(SnippetItem snippet)
        {
            _pendingDeleteId = null;
            UseSnippet(snippet, false);
        }

        private void TypeHistory(ClipboardEntry entry)
        {
            string error;
            if (!_module.TryStartTyping(entry.Content, out error))
            {
                ShowStatus(error, true);
            }
        }

        private void TypeSnippet(SnippetItem snippet)
        {
            UseSnippet(snippet, true);
        }

        /// <summary>Copies or types a snippet; one with blanks turns into a small form first.</summary>
        private void UseSnippet(SnippetItem snippet, bool type)
        {
            _filling = null;
            if (TextBlanks.ToAsk(snippet.Content).Count > 0)
            {
                _filling = new FillInCard(this, snippet.Id, snippet.Title, snippet.Content, type,
                    (text, typeIt) => SendSnippet(snippet, text, typeIt),
                    () =>
                    {
                        _filling = null;
                        Refresh();
                    });
                Refresh();
                return;
            }

            SendSnippet(snippet, TextBlanks.Fill(snippet.Content, null, DateTime.Now), type);
        }

        private void SendSnippet(SnippetItem snippet, string text, bool type)
        {
            string error;
            bool done = type ? _module.TryStartTyping(text, out error) : _module.CopyText(text, out error);
            if (done) _filling = null;
            if (!done) ShowStatus(error, true);
            else if (!type) ShowStatus("Copied \"" + snippet.Title + "\".");
            Refresh();
        }

        private void SaveAsSnippet(ClipboardEntry entry)
        {
            _pendingDeleteId = null;

            string error;
            if (_module.SaveHistoryAsSnippet(entry, out error) == null)
            {
                ShowStatus(error ?? "Could not save the snippet.", true);
            }
            else
            {
                ShowStatus("Saved as a snippet. The history entry is unchanged.");
            }

            Refresh();
        }

        private void DeleteHistory(ClipboardEntry entry)
        {
            if (!string.Equals(_pendingDeleteId, entry.Id, StringComparison.Ordinal))
            {
                _pendingDeleteId = entry.Id;
                ShowStatus("Click \"Confirm delete\" to remove this clipboard item.");
                Refresh();
                return;
            }

            _pendingDeleteId = null;
            _module.DeleteHistory(entry.Id);
            ShowStatus("Clipboard item deleted.");
            Refresh();
        }

        private void DeleteSnippet(SnippetItem snippet)
        {
            if (!string.Equals(_pendingDeleteId, snippet.Id, StringComparison.Ordinal))
            {
                _pendingDeleteId = snippet.Id;
                ShowStatus("Click \"Confirm delete\" to remove this snippet.");
                Refresh();
                return;
            }

            _pendingDeleteId = null;
            _module.DeleteSnippet(snippet.Id);
            ShowStatus("Snippet deleted.");
            Refresh();
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            if (!_clearArmed)
            {
                _clearArmed = true;
                ClearButton.Content = "Confirm clear";
                ShowStatus("Click again to remove all clipboard history. Pinned items are removed too.");
                return;
            }

            _clearArmed = false;
            ClearButton.Content = "Clear all";
            int removed = _module.ClearHistory();
            ShowStatus(removed + (removed == 1 ? " entry cleared." : " entries cleared."));
            Refresh();
        }

        private void ResetClearButton()
        {
            _clearArmed = false;
            ClearButton.Content = "Clear all";
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            _module.OpenSettings();
        }

        private static bool IsLongText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (text.Length > 220) return true;
            return text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0;
        }

        private void ShowStatus(string text, bool error = false)
        {
            PanelUi.SetStatus(StatusText, text, error);
            StatusText.Visibility = Visibility.Visible;

            _statusTimer.Stop();
            _statusTimer.Start();
        }
    }
}
