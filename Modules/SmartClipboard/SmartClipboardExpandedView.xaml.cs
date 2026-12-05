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
    public partial class SmartClipboardExpandedView : UserControl
    {
        private sealed class CategoryChoice
        {
            internal string Id { get; set; }

            internal string Name { get; set; }

            public override string ToString() => Name ?? string.Empty;
        }

        private static readonly Brush TitleBrush = ModuleUtil.Brush("#EDEDED");
        private static readonly Brush BodyBrush = ModuleUtil.Brush("#C8C8C8");
        private static readonly Brush MetaBrush = ModuleUtil.Brush("#8C8C8C");
        private static readonly Brush DividerBrush = ModuleUtil.Brush("#1AFFFFFF");
        private static readonly Brush AccentBrush = ModuleUtil.Brush("#9CC7E9");

        private readonly SmartClipboardModule _module;
        private readonly DispatcherTimer _statusTimer;
        private readonly HashSet<string> _expandedIds = new HashSet<string>(StringComparer.Ordinal);

        private string _activeTab = "history";
        private string _pendingDeleteId;
        private string _pendingSnippetDeleteId;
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

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!_subscribed)
            {
                _module.Changed += OnModuleChanged;
                _subscribed = true;
            }

            UpdateSearchHints();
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
            HeaderInfo.Text = _module.Config.Hotkey
                + " · monitoring " + (_module.Config.MonitoringEnabled ? "on" : "off")
                + " · " + entries + (entries == 1 ? " entry · " : " entries · ")
                + snippets + (snippets == 1 ? " snippet" : " snippets");
        }

        private void UpdateSearchHints()
        {
            HistorySearchHint.Visibility = string.IsNullOrEmpty(HistorySearch.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
            SnippetSearchHint.Visibility = string.IsNullOrEmpty(SnippetSearch.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void HistorySearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateSearchHints();
            _pendingDeleteId = null;
            RefreshHistory();
        }

        private void SnippetSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateSearchHints();
            _pendingSnippetDeleteId = null;
            RefreshSnippetList();
        }

        private void RefreshHistory()
        {
            string search = HistorySearch.Text?.Trim() ?? string.Empty;
            List<ClipboardEntry> items = _module.QueryHistory(search);

            HistoryPanel.Children.Clear();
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
                HistoryPanel.Children.Add(BuildHistoryRow(items[index], index + 1));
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

            head.Children.Add(new TextBlock
            {
                Text = SmartClipboardModule.Preview(entry.Content, expanded ? 100000 : 260),
                Foreground = BodyBrush,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = expanded ? double.PositiveInfinity : 36,
            });

            if (entry.IsPinned)
            {
                var pin = new TextBlock
                {
                    Text = "\uE718",
                    FontFamily = new FontFamily("Segoe Fluent Icons"),
                    FontSize = 10,
                    Foreground = AccentBrush,
                    Margin = new Thickness(8, 1, 0, 0),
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
                    MaxHeight = 200,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Margin = new Thickness(0, 6, 0, 0),
                    Padding = new Thickness(0),
                });
            }

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 5, 0, 0),
            };

            actions.Children.Add(MakeAction("Copy", "MdGhostButton",
                "Copy clipboard item " + position, (_, __) => CopyHistory(entry), bold: true));
            actions.Children.Add(MakeAction("Type", "MdGhostButton",
                "Type clipboard item " + position, (_, __) => TypeHistory(entry)));
            actions.Children.Add(MakeAction("Save as snippet", "MdGhostButton",
                "Save clipboard item " + position + " as a snippet", (_, __) => SaveAsSnippet(entry)));
            actions.Children.Add(MakeAction(entry.IsPinned ? "Unpin" : "Pin", "MdGhostButton",
                (entry.IsPinned ? "Unpin" : "Pin") + " clipboard item " + position,
                (_, __) => _module.SetHistoryPinned(entry.Id, !entry.IsPinned)));
            actions.Children.Add(MakeAction(armed ? "Confirm delete" : "Delete", "MdDangerButton",
                (armed ? "Confirm delete of" : "Delete") + " clipboard item " + position,
                (_, __) => DeleteHistory(entry)));

            if (longText)
            {
                actions.Children.Add(MakeAction(expanded ? "Show less" : "Show full text", "MdGhostButton",
                    (expanded ? "Collapse" : "Expand") + " clipboard item " + position,
                    (_, __) =>
                    {
                        if (expanded) _expandedIds.Remove(entry.Id);
                        else _expandedIds.Add(entry.Id);
                        RefreshHistory();
                    }));
            }

            stack.Children.Add(actions);

            if (_module.Config.ShowTimestamps)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = ModuleUtil.FormatHistoryTime(entry.CreatedUtc),
                    Foreground = MetaBrush,
                    FontSize = 10,
                    Margin = new Thickness(0, 4, 0, 0),
                });
            }

            var border = new Border
            {
                BorderBrush = DividerBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 8, 0, 9),
                Child = stack,
            };
            AutomationProperties.SetAutomationId(border, "ManagerHistoryRow");
            return border;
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
                    ? "No snippets yet. Use + New or save one from the history tab."
                    : "No snippets match the current search and filters.";
                SnippetEmpty.Visibility = Visibility.Visible;
                return;
            }

            SnippetEmpty.Visibility = Visibility.Collapsed;

            for (int index = 0; index < items.Count; index++)
            {
                SnippetPanel.Children.Add(BuildSnippetRow(items[index], index + 1));
            }
        }

        private FrameworkElement BuildSnippetRow(SnippetItem snippet, int position)
        {
            bool armed = string.Equals(_pendingSnippetDeleteId, snippet.Id, StringComparison.Ordinal);

            var root = new StackPanel();

            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = new StackPanel { Orientation = Orientation.Horizontal };
            if (snippet.IsPinned)
            {
                title.Children.Add(new TextBlock
                {
                    Text = "\uE718",
                    FontFamily = new FontFamily("Segoe Fluent Icons"),
                    FontSize = 10,
                    Foreground = AccentBrush,
                    Margin = new Thickness(0, 2, 6, 0),
                    VerticalAlignment = VerticalAlignment.Top,
                });
            }

            title.Children.Add(new TextBlock
            {
                Text = snippet.Title,
                Foreground = TitleBrush,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });

            head.Children.Add(title);

            if (_module.Config.ShowTimestamps)
            {
                var time = new TextBlock
                {
                    Text = ModuleUtil.FormatHistoryTime(snippet.UpdatedUtc),
                    Foreground = MetaBrush,
                    FontSize = 10,
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                Grid.SetColumn(time, 1);
                head.Children.Add(time);
            }

            root.Children.Add(head);

            string meta = SmartClipboardModule.CategoryAndTags(snippet);
            if (meta.Length > 0)
            {
                root.Children.Add(new TextBlock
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
                root.Children.Add(new TextBlock
                {
                    Text = SmartClipboardModule.Preview(snippet.Content, 260),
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
                "Edit snippet " + snippet.Title, (_, __) => EditSnippet(snippet)));
            actions.Children.Add(MakeAction("Duplicate", "MdGhostButton",
                "Duplicate snippet " + snippet.Title, (_, __) => DuplicateSnippet(snippet)));
            actions.Children.Add(MakeAction(snippet.IsPinned ? "Unpin" : "Pin", "MdGhostButton",
                (snippet.IsPinned ? "Unpin" : "Pin") + " snippet " + snippet.Title,
                (_, __) => _module.SetSnippetPinned(snippet.Id, !snippet.IsPinned)));
            actions.Children.Add(MakeAction(armed ? "Confirm delete" : "Delete", "MdDangerButton",
                (armed ? "Confirm delete of" : "Delete") + " snippet " + snippet.Title,
                (_, __) => DeleteSnippet(snippet)));

            root.Children.Add(actions);

            var border = new Border
            {
                BorderBrush = DividerBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 8, 0, 9),
                Child = root,
            };
            AutomationProperties.SetAutomationId(border, "ManagerSnippetRow");
            return border;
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
                Foreground = selected ? AccentBrush : TitleBrush,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                Margin = new Thickness(0, 0, 0, 2),
            };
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

            EditorHeading.Text = "NEW SNIPPET";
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

            EditorHeading.Text = "EDIT SNIPPET";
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

            EditorHeading.Text = "EDIT SNIPPET";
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

            string error;
            bool copied = _module.CopyText(snippet.Content, out error);
            ShowStatus(copied ? "Copied \"" + snippet.Title + "\"." : error, !copied);
            RefreshSnippetList();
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

        private Button MakeAction(string text, string styleKey, string automationName,
            RoutedEventHandler handler, bool bold = false)
        {
            var button = new Button
            {
                Style = (Style)FindResource(styleKey),
                Content = text,
                FontSize = 10.5,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Padding = new Thickness(2, 1, 2, 1),
                Margin = new Thickness(0, 0, 12, 0),
            };
            AutomationProperties.SetName(button, automationName);
            button.Click += handler;
            return button;
        }

        private static bool IsLongText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (text.Length > 260) return true;
            return text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0;
        }

        private void ShowStatus(string text, bool error = false)
        {
            StatusText.Text = text ?? string.Empty;
            StatusText.Foreground = error ? ModuleUtil.Brush("#FF9A9A") : AccentBrush;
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
            CategoryStatus.Text = text ?? string.Empty;
            CategoryStatus.Foreground = error ? ModuleUtil.Brush("#FF9A9A") : AccentBrush;
            CategoryStatus.Visibility = Visibility.Visible;

            _statusTimer.Stop();
            _statusTimer.Start();
        }
    }
}
