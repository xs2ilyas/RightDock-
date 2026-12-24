using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using RightDock.Data;

namespace RightDock.Modules.Notes
{
    public partial class NotesExpandedView : UserControl, IPanelHeadline
    {
        private readonly NotesModule _module;
        private string _editingId;
        private bool _editingArchived;
        private bool _deleteArmed;
        private bool _syncing;

        internal NotesExpandedView(NotesModule module)
        {
            _module = module;
            InitializeComponent();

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
            _module.Changed += Refresh;

            SearchBox.Text = _module.SearchText;

            string pending = _module.TakePendingEdit();
            if (!string.IsNullOrWhiteSpace(pending))
            {
                LoadEditor(pending);
            }
            else
            {
                ClearEditor();
            }

            Refresh();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _module.Changed -= Refresh;
        }

        private void Refresh()
        {
            _syncing = true;
            try
            {
                BuildCategoryFilters();

                ArchivedChip.IsChecked = _module.ShowArchived;
                List<NoteItem> all = _module.QueryAll();
                int archivedCount = _module.ArchivedCount();
                ArchivedChip.Content = archivedCount == 0 ? "Archived" : "Archived (" + archivedCount + ")";
                SetHeadline(NoteUi.Count(all.Count), NoteUi.CountDetail(all));

                List<NoteItem> notes = _module.Query();
                EmptyText.Visibility = notes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                EmptyText.Text = _module.ShowArchived
                    ? "No archived notes."
                    : !string.IsNullOrWhiteSpace(_module.CategoryFilter)
                        ? "No notes in this category."
                        : "No notes yet.";

                NotePanel.Children.Clear();
                foreach (NoteItem note in notes)
                {
                    bool selected = string.Equals(note.Id, _editingId, StringComparison.Ordinal);
                    NotePanel.Children.Add(NoteUi.Tile(this, note, selected,
                        () =>
                        {
                            LoadEditor(note.Id);
                            Refresh();
                        },
                        () => _module.SetPinned(note.Id, !note.IsPinned)));
                }

                if (!string.IsNullOrEmpty(_editingId) && _module.Get(_editingId) == null)
                {
                    ClearEditor();
                }
                else if (!string.IsNullOrEmpty(_editingId))
                {
                    SyncArchiveState();
                }
                else
                {
                    ArchiveButton.IsEnabled = false;
                    ArchiveButton.Content = "Archive";
                }
            }
            finally
            {
                _syncing = false;
            }
        }

        private void BuildCategoryFilters()
        {
            CategoryPanel.Children.Clear();

            CategoryPanel.Children.Add(BuildCategoryChip(string.Empty, "All categories",
                string.IsNullOrWhiteSpace(_module.CategoryFilter)));

            foreach (string category in _module.Categories())
            {
                CategoryPanel.Children.Add(BuildCategoryChip(category, category,
                    string.Equals(category, _module.CategoryFilter, StringComparison.OrdinalIgnoreCase)));
            }
        }

        private FrameworkElement BuildCategoryChip(string value, string label, bool selected)
        {
            string display = label.Length <= 20 ? label : label.Substring(0, 19) + "…";

            var chip = new ToggleButton
            {
                Style = (Style)FindResource("MdChip"),
                Content = display,
                IsChecked = selected,
                Tag = value,
                ToolTip = label,
            };
            AutomationProperties.SetName(chip, value.Length == 0
                ? "All note categories"
                : "Note category " + value);

            chip.Click += (_, __) =>
            {
                if (!_syncing) _module.SetCategory(value);
            };

            return chip;
        }

        private void LoadEditor(string noteId)
        {
            NoteItem note = _module.Get(noteId);
            if (note == null)
            {
                ClearEditor();
                return;
            }

            _editingId = note.Id;
            _editingArchived = note.IsArchived;
            EditorTitle.Text = "Edit note";
            TitleInput.Text = note.Title ?? string.Empty;
            CategoryInput.Text = note.Category ?? string.Empty;
            BodyInput.Text = note.Body ?? string.Empty;
            PinChip.IsChecked = note.IsPinned;
            ArchiveButton.Content = note.IsArchived ? "Restore" : "Archive";

            SetExistingState(true);
            StatusText.Text = note.IsArchived ? "Archived note" : string.Empty;
            HideError();
        }

        private void ClearEditor()
        {
            _editingId = null;
            _editingArchived = false;
            EditorTitle.Text = "New note";
            TitleInput.Text = string.Empty;
            CategoryInput.Text = string.Empty;
            BodyInput.Text = string.Empty;
            PinChip.IsChecked = false;
            ArchiveButton.Content = "Archive";

            SetExistingState(false);
            StatusText.Text = string.Empty;
            HideError();
        }

        private void SetExistingState(bool existing)
        {
            DeleteButton.IsEnabled = existing;
            ArchiveButton.IsEnabled = existing;
            ToTaskButton.IsEnabled = existing;
            ToReminderButton.IsEnabled = existing;
            _deleteArmed = false;
            DeleteButton.Content = "Delete";
        }

        private void SyncArchiveState()
        {
            if (string.IsNullOrEmpty(_editingId))
            {
                ArchiveButton.IsEnabled = false;
                ArchiveButton.Content = "Archive";
                return;
            }

            NoteItem note = _module.Get(_editingId);
            if (note == null)
            {
                ArchiveButton.IsEnabled = false;
                return;
            }

            _editingArchived = note.IsArchived;
            ArchiveButton.IsEnabled = true;
            ArchiveButton.Content = note.IsArchived ? "Restore" : "Archive";
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            HideError();

            string title = TitleInput.Text.Trim();
            string body = BodyInput.Text.Trim();
            if (title.Length == 0 && body.Length == 0)
            {
                ShowError("Write a title or some text before saving.");
                return;
            }

            var note = new NoteItem
            {
                Id = _editingId,
                Title = title,
                Body = body,
                Category = CategoryInput.Text.Trim(),
                IsPinned = PinChip.IsChecked == true,
            };

            string id = _module.Save(note);
            if (id == null)
            {
                ShowError("Could not save the note.");
                return;
            }

            _editingId = id;
            EditorTitle.Text = "Edit note";
            SetExistingState(true);
            SyncArchiveState();
            StatusText.Text = "Saved";
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            ClearEditor();
            TitleInput.Focus();
        }

        private void New_Click(object sender, RoutedEventArgs e)
        {
            ClearEditor();
            if (!string.IsNullOrWhiteSpace(_module.CategoryFilter))
            {
                CategoryInput.Text = _module.CategoryFilter;
            }
            TitleInput.Focus();
        }

        private void Archive_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_editingId)) return;

            bool archive = !_editingArchived;
            _module.SetArchived(_editingId, archive);
            StatusText.Text = archive ? "Note archived" : "Note restored";
            HideError();
        }

        private void Archived_Click(object sender, RoutedEventArgs e)
        {
            if (_syncing) return;
            _module.SetShowArchived(ArchivedChip.IsChecked == true);
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_editingId)) return;

            if (!_deleteArmed)
            {
                _deleteArmed = true;
                DeleteButton.Content = "Confirm delete";
                StatusText.Text = "Click delete again to remove this note.";
                return;
            }

            _module.Delete(_editingId);
            ClearEditor();
            StatusText.Text = "Note deleted";
        }

        private void Pin_Click(object sender, RoutedEventArgs e)
        {
            StatusText.Text = string.Empty;
        }

        private void ToTask_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_editingId)) return;

            string message = _module.ConvertToTask(_editingId);
            if (message == null)
            {
                ShowError("Could not create a task from this note.");
                return;
            }

            StatusText.Text = message;
            HideError();
        }

        private void ToReminder_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_editingId)) return;

            string message = _module.ConvertToReminder(_editingId);
            if (message == null)
            {
                ShowError("Could not create a reminder from this note.");
                return;
            }

            StatusText.Text = message;
            HideError();
        }

        private void Search_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncing) return;
            _module.SetSearch(SearchBox.Text);
        }

        private void Editor_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncing) return;
            StatusText.Text = string.Empty;
            HideError();
        }

        private void ShowError(string message)
        {
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
        }

        private void HideError()
        {
            ErrorText.Visibility = Visibility.Collapsed;
        }
    }
}
