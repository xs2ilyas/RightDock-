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
    public partial class SmartClipboardCompactView : UserControl
    {
        private static readonly Brush TitleBrush = ModuleUtil.Brush("#EDEDED");
        private static readonly Brush BodyBrush = ModuleUtil.Brush("#C8C8C8");
        private static readonly Brush MetaBrush = ModuleUtil.Brush("#8C8C8C");
        private static readonly Brush DividerBrush = ModuleUtil.Brush("#1AFFFFFF");
        private static readonly Brush PinBrush = ModuleUtil.Brush("#9CC7E9");

        private readonly SmartClipboardModule _module;
        private readonly DispatcherTimer _statusTimer;
        private readonly HashSet<string> _expandedIds = new HashSet<string>(StringComparer.Ordinal);

        private string _activeTab = "history";
        private string _pendingDeleteId;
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

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!_subscribed)
            {
                _module.Changed += OnModuleChanged;
                _subscribed = true;
            }

            UpdateSearchHint();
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
            UpdateSearchHint();
            _pendingDeleteId = null;
            Refresh();
        }

        private void UpdateSearchHint()
        {
            SearchHint.Visibility = string.IsNullOrEmpty(SearchInput.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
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

            CountText.Text = total + (total == 1 ? " entry" : " entries")
                + " · keeps " + _module.Config.HistoryLimit + " unpinned";
            CountText.Visibility = Visibility.Visible;

            HintText.Text = "Copy puts the item back on the clipboard. Type sends it "
                + "to the last app you used, one character at a time.";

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

            CountText.Text = items.Count + (items.Count == 1 ? " snippet" : " snippets");
            CountText.Visibility = Visibility.Visible;

            HintText.Text = "Snippets are reusable text. The full manager adds categories, "
                + "tags and editing.";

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
                ItemPanel.Children.Add(BuildSnippetRow(items[index], index + 1));
            }
        }

        private FrameworkElement BuildHistoryRow(ClipboardEntry entry, int position)
        {
            var stack = new StackPanel();
            bool expanded = _expandedIds.Contains(entry.Id);
            bool longText = IsLongText(entry.Content);
            bool armed = string.Equals(_pendingDeleteId, entry.Id, StringComparison.Ordinal);

            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var preview = new TextBlock
            {
                Text = SmartClipboardModule.Preview(entry.Content, 220),
                Foreground = BodyBrush,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 34,
            };
            head.Children.Add(preview);

            if (entry.IsPinned)
            {
                var pin = new TextBlock
                {
                    Text = "\uE718",
                    FontFamily = new FontFamily("Segoe Fluent Icons"),
                    FontSize = 10,
                    Foreground = PinBrush,
                    Margin = new Thickness(6, 1, 0, 0),
                    VerticalAlignment = VerticalAlignment.Top,
                };
                AutomationProperties.SetName(pin, "Pinned");
                Grid.SetColumn(pin, 1);
                head.Children.Add(pin);
            }

            stack.Children.Add(head);

            if (expanded)
            {
                stack.Children.Add(new TextBox
                {
                    Text = entry.Content,
                    IsReadOnly = true,
                    IsReadOnlyCaretVisible = false,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = BodyBrush,
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    MaxHeight = 130,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Margin = new Thickness(0, 5, 0, 0),
                    Padding = new Thickness(0),
                });
            }

            string metaText = _module.Config.ShowTimestamps
                ? ModuleUtil.FormatHistoryTime(entry.CreatedUtc)
                : string.Empty;

            if (metaText.Length > 0)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = metaText,
                    Foreground = MetaBrush,
                    FontSize = 10,
                    Margin = new Thickness(0, 3, 0, 0),
                });
            }

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 0),
            };

            actions.Children.Add(MakeAction("Copy", "MdGhostButton",
                "Copy clipboard item " + position, (_, __) => CopyHistory(entry), bold: true));
            actions.Children.Add(MakeAction("Type", "MdGhostButton",
                "Type clipboard item " + position, (_, __) => TypeHistory(entry)));
            actions.Children.Add(MakeAction("Save", "MdGhostButton",
                "Save clipboard item " + position + " as a snippet", (_, __) => SaveAsSnippet(entry)));
            actions.Children.Add(MakeAction(entry.IsPinned ? "Unpin" : "Pin", "MdGhostButton",
                (entry.IsPinned ? "Unpin" : "Pin") + " clipboard item " + position,
                (_, __) => _module.SetHistoryPinned(entry.Id, !entry.IsPinned)));
            actions.Children.Add(MakeAction(armed ? "Confirm" : "Delete", "MdDangerButton",
                (armed ? "Confirm delete of" : "Delete") + " clipboard item " + position,
                (_, __) => DeleteHistory(entry)));

            if (longText)
            {
                actions.Children.Add(MakeAction(expanded ? "Less" : "More", "MdGhostButton",
                    (expanded ? "Collapse" : "Expand") + " clipboard item " + position,
                    (_, __) =>
                    {
                        if (expanded) _expandedIds.Remove(entry.Id);
                        else _expandedIds.Add(entry.Id);
                        Refresh();
                    }));
            }

            stack.Children.Add(actions);

            var border = new Border
            {
                BorderBrush = DividerBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 7, 0, 8),
                Child = stack,
            };
            AutomationProperties.SetAutomationId(border, "ClipboardHistoryRow");
            return border;
        }

        private FrameworkElement BuildSnippetRow(SnippetItem snippet, int position)
        {
            bool armed = string.Equals(_pendingDeleteId, snippet.Id, StringComparison.Ordinal);

            var head = new TextBlock
            {
                Text = snippet.Title,
                Foreground = TitleBrush,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };

            var body = new StackPanel();

            string meta = SmartClipboardModule.CategoryAndTags(snippet);
            if (_module.Config.ShowTimestamps)
            {
                string time = ModuleUtil.FormatHistoryTime(snippet.UpdatedUtc);
                meta = meta.Length == 0 ? time : meta + " · " + time;
            }

            if (meta.Length > 0)
            {
                body.Children.Add(new TextBlock
                {
                    Text = meta,
                    Foreground = MetaBrush,
                    FontSize = 10,
                    Margin = new Thickness(0, 2, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
            }

            if (_module.Config.ShowPreviews)
            {
                body.Children.Add(new TextBlock
                {
                    Text = SmartClipboardModule.Preview(snippet.Content, 170),
                    Foreground = BodyBrush,
                    FontSize = 11,
                    Margin = new Thickness(0, 3, 0, 0),
                    TextWrapping = TextWrapping.Wrap,
                    MaxHeight = 32,
                });
            }

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 0),
            };

            actions.Children.Add(MakeAction("Copy", "MdGhostButton",
                "Copy snippet " + snippet.Title, (_, __) => CopySnippet(snippet), bold: true));
            actions.Children.Add(MakeAction("Type", "MdGhostButton",
                "Type snippet " + snippet.Title, (_, __) => TypeSnippet(snippet)));
            actions.Children.Add(MakeAction("Edit", "MdGhostButton",
                "Edit snippet " + snippet.Title, (_, __) => _module.OpenManager("snippets")));
            actions.Children.Add(MakeAction(snippet.IsPinned ? "Unpin" : "Pin", "MdGhostButton",
                (snippet.IsPinned ? "Unpin" : "Pin") + " snippet " + snippet.Title,
                (_, __) => _module.SetSnippetPinned(snippet.Id, !snippet.IsPinned)));
            actions.Children.Add(MakeAction(armed ? "Confirm" : "Delete", "MdDangerButton",
                (armed ? "Confirm delete of" : "Delete") + " snippet " + snippet.Title,
                (_, __) => DeleteSnippet(snippet)));

            body.Children.Add(actions);

            var root = new StackPanel();
            root.Children.Add(head);
            root.Children.Add(body);

            var border = new Border
            {
                BorderBrush = DividerBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 7, 0, 8),
                Child = root,
            };
            AutomationProperties.SetAutomationId(border, "ClipboardSnippetRow");
            return border;
        }

        private Button MakeAction(string text, string styleKey, string automationName,
            RoutedEventHandler handler, bool bold = false)
        {
            var button = new Button
            {
                Style = (Style)FindResource(styleKey),
                Content = text,
                FontSize = 10,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Padding = new Thickness(2, 1, 2, 1),
                Margin = new Thickness(0, 0, 9, 0),
            };
            AutomationProperties.SetName(button, automationName);
            button.Click += handler;
            return button;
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

            string error;
            bool copied = _module.CopyText(snippet.Content, out error);
            ShowStatus(copied ? "Copied \"" + snippet.Title + "\"." : error, !copied);
            Refresh();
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
            string error;
            if (!_module.TryStartTyping(snippet.Content, out error))
            {
                ShowStatus(error, true);
            }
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
                ShowStatus("Click \"Confirm\" to delete this clipboard item.");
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
                ShowStatus("Click \"Confirm\" to delete this snippet.");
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

        private void Manager_Click(object sender, RoutedEventArgs e)
        {
            _module.OpenManager();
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
            StatusText.Text = text ?? string.Empty;
            StatusText.Foreground = error
                ? ModuleUtil.Brush("#FF9A9A")
                : ModuleUtil.Brush("#9CC7E9");
            StatusText.Visibility = Visibility.Visible;

            _statusTimer.Stop();
            _statusTimer.Start();
        }
    }
}
