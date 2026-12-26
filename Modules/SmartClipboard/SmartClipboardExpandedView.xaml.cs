using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using RightDock.Data;

namespace RightDock.Modules.SmartClipboard
{
    public partial class SmartClipboardExpandedView : UserControl, IPanelHeadline
    {
        private sealed class CategoryChoice
        {
            internal string Id { get; set; }

            internal string Name { get; set; }

            public override string ToString() => Name ?? string.Empty;
        }

        private readonly SmartClipboardModule _module;
        private readonly DispatcherTimer _statusTimer;
        private readonly HashSet<string> _expandedIds = new HashSet<string>(StringComparer.Ordinal);

        private string _activeTab = "history";
        private string _pendingDeleteId;
        private string _pendingSnippetDeleteId;
        private FillInCard _filling;
        private bool _clearArmed;
        private bool _editorDeleteArmed;
        private bool _categoryDeleteArmed;
        private bool _suppressCategoryChange;
        private bool _subscribed;

        private string _selectedCategoryId;
        private string _selectedTagId;
        private string _editingSnippetId;
        private string _editorCategoryId;

        internal SmartClipboardExpandedView(SmartClipboardModule module)
        {
            _module = module;
            InitializeComponent();

            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _statusTimer.Tick += (_, __) =>
            {
                _statusTimer.Stop();
                StatusText.Visibility = Visibility.Collapsed;
                EditorStatus.Visibility = Visibility.Collapsed;
                CategoryStatus.Visibility = Visibility.Collapsed;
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

            SetTab(_module.ConsumeRequestedTab() ?? "history");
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
            if (!IsVisible) return;

            RefreshHeader();

            if (_activeTab == "history")
            {
                RefreshHistory();
            }
            else if (_activeTab == "snippets")
            {
                RefreshSnippets();
            }
        }

        private void HistoryTab_Click(object sender, RoutedEventArgs e)
        {
            SetTab("history");
        }

        private void SnippetsTab_Click(object sender, RoutedEventArgs e)
        {
            SetTab("snippets");
        }

        private void SettingsTab_Click(object sender, RoutedEventArgs e)
        {
            SetTab("settings");
        }

        private void SetTab(string tab)
        {
            _activeTab = tab;
            _pendingDeleteId = null;
            _pendingSnippetDeleteId = null;
            ResetClearButton();

            HistoryTab.IsChecked = tab == "history";
            SnippetsTab.IsChecked = tab == "snippets";
            SettingsTab.IsChecked = tab == "settings";

            HistoryPane.Visibility = tab == "history" ? Visibility.Visible : Visibility.Collapsed;
            SnippetsPane.Visibility = tab == "snippets" ? Visibility.Visible : Visibility.Collapsed;
            SettingsPane.Visibility = tab == "settings" ? Visibility.Visible : Visibility.Collapsed;

            if (tab == "history")
            {
                RefreshHistory();
            }
            else if (tab == "snippets")
            {
                RefreshSnippets();
            }
            else
            {
                if (SettingsHost.Content == null)
                {
                    SettingsHost.Content = new SmartClipboardSettingsView(_module);
                }
            }

            RefreshHeader();
        }

        private void RefreshHeader()
        {
            int entries = _module.HistoryCount();
            int snippets = _module.QuerySnippets(string.Empty, null, null).Count;
            if (_activeTab == "snippets")
            {
                SetHeadline(snippets + (snippets == 1 ? " snippet" : " snippets"), "Text you keep and reuse");
                return;
            }

            SetHeadline(entries == 0 ? "Nothing copied yet" : entries + (entries == 1 ? " clip" : " clips"),
                !_module.Config.MonitoringEnabled
                    ? "Clipboard history is paused"
                    : _module.Config.HotkeyEnabled
                        ? _module.HotkeyLabel + " types the last one where your cursor is"
                        : "Keeps your last " + _module.Config.HistoryLimit + " copies");
        }

        private void HistorySearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            _pendingDeleteId = null;
            RefreshHistory();
        }

        private void SnippetSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            _pendingSnippetDeleteId = null;
            RefreshSnippetList();
        }

        private void RefreshHistory()
        {
            string search = HistorySearch.Text?.Trim() ?? string.Empty;
            List<ClipboardEntry> items = _module.QueryHistory(search);

            HistoryLeft.Children.Clear();
            HistoryRight.Children.Clear();
            HistoryCount.Text = items.Count + (items.Count == 1 ? " item" : " items");

            if (items.Count == 0)
            {
                HistoryEmpty.Text = search.Length == 0
                    ? "No clipboard text captured yet."
                    : "No history matches \"" + search + "\".";
                HistoryEmpty.Visibility = Visibility.Visible;
                return;
            }

            HistoryEmpty.Visibility = Visibility.Collapsed;

            for (int index = 0; index < items.Count; index++)
            {
                StackPanel column = index % 2 == 0 ? HistoryLeft : HistoryRight;
                column.Children.Add(BuildHistoryRow(items[index], index + 1));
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
                        RefreshHistory();
                    }));
            }
            icons.Add(PanelUi.IconButton(this, PanelUi.GlyphSave, "Save as a snippet", "Save " + item + " as a snippet",
                () => SaveAsSnippet(entry)));
            icons.Add(ClipboardUi.PinButton(this, entry.IsPinned, item,
                () => _module.SetHistoryPinned(entry.Id, !entry.IsPinned)));
            icons.Add(PanelUi.DeleteButton(this, armed, item, () => DeleteHistory(entry)));

            Border card = ClipboardUi.Card(this, null, entry.Content, expanded,
                _module.Config.ShowTimestamps ? ModuleUtil.FormatHistoryTime(entry.CreatedUtc) : null,
                entry.IsPinned, item, () => CopyHistory(entry), () => TypeHistory(entry), icons);
            AutomationProperties.SetAutomationId(card, "ManagerHistoryRow");
            return card;
        }

        private void RefreshSnippets()
        {
            BuildCategories();
            BuildTags();
            BuildCategoryCombo();
            RefreshSnippetList();
        }

        private void RefreshSnippetList()
        {
            string search = SnippetSearch.Text?.Trim() ?? string.Empty;
            List<SnippetItem> items = _module.QuerySnippets(search, _selectedCategoryId, _selectedTagId);

            SnippetPanel.Children.Clear();
            if (items.Count == 0)
            {
                SnippetEmpty.Text = search.Length == 0 && _selectedCategoryId == null && _selectedTagId == null
                    ? "No snippets yet. Add one or save one from the history tab."
                    : "No snippets match the current search and filters.";
                SnippetEmpty.Visibility = Visibility.Visible;
                return;
            }

            SnippetEmpty.Visibility = Visibility.Collapsed;

            for (int index = 0; index < items.Count; index++)
            {
                SnippetPanel.Children.Add(_filling?.ItemId == items[index].Id ? _filling : BuildSnippetRow(items[index]));
            }
        }

        private FrameworkElement BuildSnippetRow(SnippetItem snippet)
        {
            bool armed = string.Equals(_pendingSnippetDeleteId, snippet.Id, StringComparison.Ordinal);
            string item = "snippet " + snippet.Title;

            string meta = SmartClipboardModule.SnippetMeta(snippet);
            if (_module.Config.ShowTimestamps)
            {
                string time = ModuleUtil.FormatHistoryTime(snippet.UpdatedUtc);
                meta = meta.Length == 0 ? time : meta + ", " + time;
            }

            var icons = new List<UIElement>
            {
                PanelUi.IconButton(this, PanelUi.GlyphEdit, "Edit", "Edit " + item, () => EditSnippet(snippet)),
                PanelUi.IconButton(this, PanelUi.GlyphDuplicate, "Duplicate", "Duplicate " + item,
                    () => DuplicateSnippet(snippet)),
                ClipboardUi.PinButton(this, snippet.IsPinned, item,
                    () => _module.SetSnippetPinned(snippet.Id, !snippet.IsPinned)),
                PanelUi.DeleteButton(this, armed, item, () => DeleteSnippet(snippet)),
            };

            Border card = ClipboardUi.Card(this, snippet.Title, _module.Config.ShowPreviews ? snippet.Content : null,
                false, meta, snippet.IsPinned, item, () => CopySnippet(snippet), () => TypeSnippet(snippet), icons);
            AutomationProperties.SetAutomationId(card, "ManagerSnippetRow");
            return card;
        }

        private void BuildCategories()
        {
            List<SnippetCategory> categories = _module.Categories();

            if (_selectedCategoryId != null
                && !categories.Exists(category => string.Equals(category.Id, _selectedCategoryId, StringComparison.Ordinal)))
            {
                _selectedCategoryId = null;
            }

            CategoryPanel.Children.Clear();
            CategoryPanel.Children.Add(BuildCategoryButton(null, "All categories"));
            foreach (SnippetCategory category in categories)
            {
                CategoryPanel.Children.Add(BuildCategoryButton(category.Id, category.Name));
            }
        }

        private Button BuildCategoryButton(string categoryId, string name)
        {
            bool selected = string.Equals(_selectedCategoryId, categoryId, StringComparison.Ordinal);

            var button = new Button
            {
                Style = (Style)FindResource("MdRowButton"),
                Content = name,
                FontSize = 11.5,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Foreground = Palette.Text,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                Margin = new Thickness(0, 0, 0, 2),
            };
            if (selected) button.SetResourceReference(Control.ForegroundProperty, PanelUi.AccentKey);
            AutomationProperties.SetName(button, "Filter snippets by " + name);
            AutomationProperties.SetAutomationId(button, "SnippetCategoryRow");

            button.Click += (_, __) =>
            {
                _selectedCategoryId = categoryId;
                _categoryDeleteArmed = false;
                CategoryDeleteButton.Content = "Delete";
                CategoryInput.Text = categoryId == null ? string.Empty : name;
                CategoryStatus.Visibility = Visibility.Collapsed;
                BuildCategories();
                RefreshSnippetList();
            };

            return button;
        }

        private void BuildTags()
        {
            List<SnippetTag> tags = _module.Tags();
            TagPanel.Children.Clear();

            if (_selectedTagId != null
                && !tags.Exists(tag => string.Equals(tag.Id, _selectedTagId, StringComparison.Ordinal)))
            {
                _selectedTagId = null;
            }

            TagPanel.Children.Add(BuildTagChip(null, "All tags"));
            foreach (SnippetTag tag in tags)
            {
                if (tag.Usage <= 0) continue;
                TagPanel.Children.Add(BuildTagChip(tag.Id, tag.Name + " (" + tag.Usage + ")"));
            }
        }

        private ToggleButton BuildTagChip(string tagId, string label)
        {
            var chip = new ToggleButton
            {
                Style = (Style)FindResource("MdChip"),
                Content = label,
                FontSize = 10.5,
                IsChecked = string.Equals(_selectedTagId, tagId, StringComparison.Ordinal),
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            AutomationProperties.SetName(chip, "Filter snippets by tag " + label);

            chip.Click += (_, __) =>
            {
                _selectedTagId = string.Equals(_selectedTagId, tagId, StringComparison.Ordinal)
                    ? null
                    : tagId;
                BuildTags();
                RefreshSnippetList();
            };

            return chip;
        }

        private void BuildCategoryCombo()
        {
            List<SnippetCategory> categories = _module.Categories();
            var choices = new List<CategoryChoice>
            {
                new CategoryChoice { Id = null, Name = "Uncategorised" },
            };

            foreach (SnippetCategory category in categories)
            {
                choices.Add(new CategoryChoice { Id = category.Id, Name = category.Name });
            }

            _suppressCategoryChange = true;
            SnippetCategoryCombo.ItemsSource = choices;

            CategoryChoice match = choices.Find(choice =>
                string.Equals(choice.Id, _editorCategoryId, StringComparison.Ordinal))
                ?? choices[0];
            SnippetCategoryCombo.SelectedItem = match;
            _suppressCategoryChange = false;
        }

        private void SnippetCategory_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressCategoryChange) return;
            _editorCategoryId = (SnippetCategoryCombo.SelectedItem as CategoryChoice)?.Id;
        }

        private void CategoryAdd_Click(object sender, RoutedEventArgs e)
        {
            string error;
            if (_module.AddCategory(CategoryInput.Text, out error) == null)
            {
                ShowCategoryStatus(error, true);
                return;
            }

            _categoryDeleteArmed = false;
            CategoryDeleteButton.Content = "Delete";
            CategoryInput.Text = string.Empty;
            ShowCategoryStatus("Category added.", false);
            BuildCategories();
        }

        private void CategoryRename_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedCategoryId == null)
            {
                ShowCategoryStatus("Select a category first, then edit its name and click Rename.", true);
                return;
            }

            string error;
            if (!_module.RenameCategory(_selectedCategoryId, CategoryInput.Text, out error))
            {
                ShowCategoryStatus(error, true);
                return;
            }

            ShowCategoryStatus("Category renamed.", false);
            BuildCategories();
            BuildCategoryCombo();
        }

        private void CategoryDelete_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedCategoryId == null)
            {
                ShowCategoryStatus("Select a category to delete.", true);
                return;
            }

            if (!_categoryDeleteArmed)
            {
                _categoryDeleteArmed = true;
                CategoryDeleteButton.Content = "Confirm delete";
                ShowCategoryStatus(
                    "Click again to delete this category. Its snippets become uncategorised.", false);
                return;
            }

            string error;
            if (!_module.DeleteCategory(_selectedCategoryId, out error))
            {
                ShowCategoryStatus(error, true);
                return;
            }

            _selectedCategoryId = null;
            _categoryDeleteArmed = false;
            CategoryDeleteButton.Content = "Delete";
            CategoryInput.Text = string.Empty;
            ShowCategoryStatus("Category deleted. Its snippets are now uncategorised.", false);
            BuildCategories();
            BuildCategoryCombo();
            RefreshSnippetList();
        }

        private void NewSnippet_Click(object sender, RoutedEventArgs e)
        {
            _editingSnippetId = null;
            _editorDeleteArmed = false;
            _editorCategoryId = _selectedCategoryId;

            EditorHeading.Text = "New snippet";
            SnippetTitleInput.Text = string.Empty;
            SnippetContentInput.Text = string.Empty;
            SnippetTagsInput.Text = string.Empty;
            SnippetPinToggle.IsChecked = false;
            SnippetDeleteButton.Content = "Delete";
            SnippetDeleteButton.Visibility = Visibility.Collapsed;
            EditorError.Visibility = Visibility.Collapsed;
            EditorStatus.Visibility = Visibility.Collapsed;

            BuildCategoryCombo();
            SnippetTitleInput.Focus();
        }

        private void EditSnippet(SnippetItem snippet)
        {
            if (snippet == null) return;

            _editingSnippetId = snippet.Id;
            _editorDeleteArmed = false;
            _editorCategoryId = snippet.CategoryId;

            EditorHeading.Text = "Edit snippet";
            SnippetTitleInput.Text = snippet.Title ?? string.Empty;
            SnippetContentInput.Text = snippet.Content ?? string.Empty;
            SnippetTagsInput.Text = string.Join(", ", snippet.Tags);
            SnippetPinToggle.IsChecked = snippet.IsPinned;
            SnippetDeleteButton.Content = "Delete";
            SnippetDeleteButton.Visibility = Visibility.Visible;
            EditorError.Visibility = Visibility.Collapsed;
            EditorStatus.Visibility = Visibility.Collapsed;

            BuildCategoryCombo();
            SnippetContentInput.Focus();
            SnippetContentInput.CaretIndex = SnippetContentInput.Text.Length;
        }

        private void SaveSnippet_Click(object sender, RoutedEventArgs e)
        {
            _editorDeleteArmed = false;
            SnippetDeleteButton.Content = "Delete";

            string error;
            string id = _module.SaveSnippet(_editingSnippetId, SnippetTitleInput.Text,
                SnippetContentInput.Text, _editorCategoryId,
                SnippetPinToggle.IsChecked == true, SnippetTagsInput.Text, out error);

            if (id == null)
            {
                EditorError.Text = error ?? "Could not save the snippet.";
                EditorError.Visibility = Visibility.Visible;
                return;
            }

            bool created = _editingSnippetId == null;
            _editingSnippetId = id;

            EditorHeading.Text = "Edit snippet";
            SnippetDeleteButton.Visibility = Visibility.Visible;
            EditorError.Visibility = Visibility.Collapsed;
            ShowEditorStatus(created ? "Snippet saved." : "Snippet updated.");

            RefreshSnippets();
        }

        private void DeleteSnippet_Click(object sender, RoutedEventArgs e)
        {
            if (_editingSnippetId == null) return;

            if (!_editorDeleteArmed)
            {
                _editorDeleteArmed = true;
                SnippetDeleteButton.Content = "Confirm delete";
                ShowEditorStatus("Click \"Confirm delete\" again to remove this snippet.");
                return;
            }

            string id = _editingSnippetId;
            _module.DeleteSnippet(id);
            NewSnippet_Click(sender, e);
            RefreshSnippets();
            ShowStatus("Snippet deleted.");
        }

        private void DeleteSnippet(SnippetItem snippet)
        {
            if (!string.Equals(_pendingSnippetDeleteId, snippet.Id, StringComparison.Ordinal))
            {
                _pendingSnippetDeleteId = snippet.Id;
                ShowStatus("Click \"Confirm delete\" to remove \"" + snippet.Title + "\".");
                RefreshSnippetList();
                return;
            }

            _pendingSnippetDeleteId = null;
            _module.DeleteSnippet(snippet.Id);
            if (string.Equals(_editingSnippetId, snippet.Id, StringComparison.Ordinal))
            {
                NewSnippet_Click(this, new RoutedEventArgs());
            }

            ShowStatus("Snippet deleted.");
            RefreshSnippetList();
        }

        private void DuplicateSnippet(SnippetItem snippet)
        {
            _pendingSnippetDeleteId = null;
            string id = _module.DuplicateSnippet(snippet.Id);
            ShowStatus(id == null
                ? "Could not duplicate the snippet."
                : "Duplicated \"" + snippet.Title + "\".", id == null);
            RefreshSnippetList();
        }

        private void CopyHistory(ClipboardEntry entry)
        {
            _pendingDeleteId = null;

            string error;
            bool copied = _module.CopyHistory(entry, out error);
            ShowStatus(copied ? "Copied to the clipboard." : error, !copied);
            RefreshHistory();
        }

        private void CopySnippet(SnippetItem snippet)
        {
            _pendingSnippetDeleteId = null;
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
                        RefreshSnippetList();
                    });
                RefreshSnippetList();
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
            RefreshSnippetList();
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

            RefreshHistory();
        }

        private void DeleteHistory(ClipboardEntry entry)
        {
            if (!string.Equals(_pendingDeleteId, entry.Id, StringComparison.Ordinal))
            {
                _pendingDeleteId = entry.Id;
                ShowStatus("Click \"Confirm delete\" to remove this clipboard item.");
                RefreshHistory();
                return;
            }

            _pendingDeleteId = null;
            _module.DeleteHistory(entry.Id);
            ShowStatus("Clipboard item deleted.");
            RefreshHistory();
        }

        private void ClearHistory_Click(object sender, RoutedEventArgs e)
        {
            if (!_clearArmed)
            {
                _clearArmed = true;
                ClearHistoryButton.Content = "Confirm clear";
                ShowStatus("Click again to remove all clipboard history, including pinned items.");
                return;
            }

            ResetClearButton();
            int removed = _module.ClearHistory();
            ShowStatus(removed + (removed == 1 ? " entry cleared." : " entries cleared."));
            RefreshHistory();
        }

        private void ResetClearButton()
        {
            _clearArmed = false;
            ClearHistoryButton.Content = "Clear history";
        }

        private static bool IsLongText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (text.Length > 260) return true;
            return text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0;
        }

        private void ShowStatus(string text, bool error = false)
        {
            PanelUi.SetStatus(StatusText, text, error);
            StatusText.Visibility = Visibility.Visible;

            _statusTimer.Stop();
            _statusTimer.Start();
        }

        private void ShowEditorStatus(string text)
        {
            EditorStatus.Text = text ?? string.Empty;
            EditorStatus.Visibility = Visibility.Visible;

            _statusTimer.Stop();
            _statusTimer.Start();
        }

        private void ShowCategoryStatus(string text, bool error)
        {
            PanelUi.SetStatus(CategoryStatus, text, error);
            CategoryStatus.Visibility = Visibility.Visible;

            _statusTimer.Stop();
            _statusTimer.Start();
        }
    }
}
