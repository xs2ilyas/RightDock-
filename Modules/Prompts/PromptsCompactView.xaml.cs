using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using RightDock.Data;
using RightDock.Services;

namespace RightDock.Modules.Prompts
{
    public partial class PromptsCompactView : UserControl, IPanelHeadline
    {
        private readonly PromptsModule _module;
        private readonly DispatcherTimer _statusTimer;

        private string _editingId;
        private string _pendingDeleteId;
        private bool _editorDeleteArmed;
        private bool _subscribed;

        internal PromptsCompactView(PromptsModule module)
        {
            _module = module;
            InitializeComponent();

            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
            _statusTimer.Tick += (_, __) =>
            {
                _statusTimer.Stop();
                StatusText.Visibility = Visibility.Collapsed;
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

            RefreshList();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (_subscribed)
            {
                _module.Changed -= OnModuleChanged;
                _subscribed = false;
            }
        }

        private void OnModuleChanged()
        {
            if (ListPanel.Visibility == Visibility.Visible) RefreshList();
        }

        private void RefreshList()
        {
            List<PromptItem> prompts = _module.Query();

            SetHeadline(prompts.Count == 0
                    ? "No prompts yet"
                    : prompts.Count + (prompts.Count == 1 ? " prompt" : " prompts"),
                prompts.Count == 0 ? "Keep the text you reuse in one place" : "Copy one, then paste it anywhere");
            EmptyText.Visibility = prompts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            PromptPanel.Children.Clear();
            foreach (PromptItem prompt in prompts)
            {
                PromptPanel.Children.Add(BuildRow(prompt));
            }
        }

        private FrameworkElement BuildRow(PromptItem prompt)
        {
            var stack = new StackPanel();

            TextBlock title = PanelUi.Title(prompt.DisplayTitle);
            title.FontWeight = FontWeights.SemiBold;
            stack.Children.Add(title);
            stack.Children.Add(new TextBlock
            {
                Text = PromptsModule.Preview(prompt.Body, 160),
                Foreground = Palette.TextSecondary,
                FontSize = 11.5,
                Margin = new Thickness(0, 3, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 32,
            });

            bool armed = string.Equals(_pendingDeleteId, prompt.Id, StringComparison.Ordinal);
            var actions = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            Button copy = PanelUi.SoftButton(this, "Copy", "Copy the prompt text", "Copy prompt " + prompt.DisplayTitle,
                () => CopyPrompt(prompt));
            copy.HorizontalAlignment = HorizontalAlignment.Left;
            actions.Children.Add(copy);

            var icons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            icons.Children.Add(PanelUi.IconButton(this, PanelUi.GlyphEdit, "Edit", "Edit prompt " + prompt.DisplayTitle,
                () => OpenEditor(prompt)));
            icons.Children.Add(PanelUi.DeleteButton(this, armed, "prompt " + prompt.DisplayTitle,
                () => DeleteFromList(prompt)));
            actions.Children.Add(icons);
            stack.Children.Add(actions);

            return PanelUi.Card(stack);
        }

        private void CopyPrompt(PromptItem prompt)
        {
            _pendingDeleteId = null;

            if (TryCopy(prompt.Body))
            {
                ShowStatus("Copied \"" + prompt.DisplayTitle + "\" to the clipboard.");
            }
            else
            {
                ShowStatus("The clipboard is busy. Try again.", error: true);
            }

            RefreshList();
        }

        private void DeleteFromList(PromptItem prompt)
        {
            if (!string.Equals(_pendingDeleteId, prompt.Id, StringComparison.Ordinal))
            {
                _pendingDeleteId = prompt.Id;
                ShowStatus("Click \"Confirm delete\" to remove \"" + prompt.DisplayTitle + "\".");
                RefreshList();
                return;
            }

            _pendingDeleteId = null;
            _module.Delete(prompt.Id);
            ShowStatus("Prompt deleted.");
            RefreshList();
        }

        private void OpenEditor(PromptItem prompt)
        {
            _pendingDeleteId = null;
            _editingId = prompt.Id;
            _editorDeleteArmed = false;

            EditorTitle.Text = "Edit prompt";
            TitleInput.Text = prompt.Title ?? string.Empty;
            BodyInput.Text = prompt.Body ?? string.Empty;
            DeleteButton.Content = "Delete";
            DeleteButton.Visibility = Visibility.Visible;
            ErrorText.Visibility = Visibility.Collapsed;
            EditorStatus.Visibility = Visibility.Collapsed;

            ListPanel.Visibility = Visibility.Collapsed;
            EditorPanel.Visibility = Visibility.Visible;
            TitleInput.Focus();
            TitleInput.CaretIndex = TitleInput.Text.Length;
        }

        private void New_Click(object sender, RoutedEventArgs e)
        {
            _pendingDeleteId = null;
            _editingId = null;
            _editorDeleteArmed = false;

            EditorTitle.Text = "New prompt";
            TitleInput.Text = string.Empty;
            BodyInput.Text = string.Empty;
            DeleteButton.Content = "Delete";
            DeleteButton.Visibility = Visibility.Collapsed;
            ErrorText.Visibility = Visibility.Collapsed;
            EditorStatus.Visibility = Visibility.Collapsed;

            ListPanel.Visibility = Visibility.Collapsed;
            EditorPanel.Visibility = Visibility.Visible;
            TitleInput.Focus();
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            ShowList();
        }

        private void ShowList()
        {
            _editingId = null;
            _editorDeleteArmed = false;
            EditorPanel.Visibility = Visibility.Collapsed;
            ListPanel.Visibility = Visibility.Visible;
            RefreshList();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(BodyInput.Text))
            {
                ErrorText.Text = "Write the prompt text first.";
                ErrorText.Visibility = Visibility.Visible;
                BodyInput.Focus();
                return;
            }

            bool editing = _editingId != null;
            string id = _module.Save(_editingId, TitleInput.Text, BodyInput.Text);
            if (id == null)
            {
                ErrorText.Text = "Could not save the prompt.";
                ErrorText.Visibility = Visibility.Visible;
                return;
            }

            ShowList();
            ShowStatus(editing ? "Prompt updated." : "Prompt saved.");
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (_editingId == null) return;

            if (!_editorDeleteArmed)
            {
                _editorDeleteArmed = true;
                DeleteButton.Content = "Confirm delete";
                EditorStatus.Text = "Click \"Confirm delete\" again to remove this prompt.";
                EditorStatus.Visibility = Visibility.Visible;
                return;
            }

            string id = _editingId;
            ShowList();
            _module.Delete(id);
            ShowStatus("Prompt deleted.");
            RefreshList();
        }

        private void ShowStatus(string text, bool error = false)
        {
            PanelUi.SetStatus(StatusText, text, error);
            StatusText.Visibility = Visibility.Visible;

            _statusTimer.Stop();
            _statusTimer.Start();
        }

        private static bool TryCopy(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;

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
                    Log.Error("Could not copy a prompt to the clipboard.", ex);
                    return false;
                }
            }

            return false;
        }
    }
}