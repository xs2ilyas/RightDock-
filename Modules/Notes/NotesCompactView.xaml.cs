using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RightDock.Data;

namespace RightDock.Modules.Notes
{
    public partial class NotesCompactView : UserControl, IPanelHeadline
    {
        private readonly NotesModule _module;

        internal NotesCompactView(NotesModule module)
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
            Refresh();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _module.Changed -= Refresh;
        }

        private void Refresh()
        {
            List<NoteItem> notes = _module.QueryAll();
            SetHeadline(NoteUi.Count(notes.Count), NoteUi.CountDetail(notes));
            EmptyText.Visibility = notes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            NotePanel.Children.Clear();
            foreach (NoteItem note in notes.Take(6))
            {
                NotePanel.Children.Add(NoteUi.Tile(this, note, false,
                    () => _module.EditFromCompact(note.Id),
                    () => _module.SetPinned(note.Id, !note.IsPinned)));
            }
        }

        private void Capture_Click(object sender, RoutedEventArgs e)
        {
            SubmitCapture();
        }

        private void Capture_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                SubmitCapture();
            }
        }

        private void SubmitCapture()
        {
            string body = CaptureInput.Text;
            if (string.IsNullOrWhiteSpace(body)) return;

            _module.Capture(body);
            CaptureInput.Text = string.Empty;
            CaptureInput.Focus();
        }

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            _module.OpenDashboard();
        }
    }
}
