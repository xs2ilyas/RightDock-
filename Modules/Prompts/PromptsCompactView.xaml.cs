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
    public partial class PromptsCompactView : UserControl
    {
        private static readonly Brush RowTitleBrush = ModuleUtil.Brush("#EDEDED");
        private static readonly Brush RowBodyBrush = ModuleUtil.Brush("#C4C4C4");
        private static readonly Brush RowMetaBrush = ModuleUtil.Brush("#8C8C8C");
        private static readonly Brush DividerBrush = ModuleUtil.Brush("#1AFFFFFF");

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

            CountText.Text = prompts.Count + (prompts.Count == 1 ? " prompt" : " prompts");
            CountText.Visibility = prompts.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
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

            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            head.Children.Add(new TextBlock
            {
                Text = prompt.DisplayTitle,
                Foreground = RowTitleBrush,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            });

            var meta = new TextBlock
            {
                Text = ModuleUtil.FormatHistoryTime(prompt.UpdatedUtc),
                Foreground = RowMetaBrush,
                FontSize = 10,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(meta, 1);
            head.Children.Add(meta);

            stack.Children.Add(head);
            stack.Children.Add(new TextBlock
            {
                Text = PromptsModule.Preview(prompt.Body, 140),
                Foreground = RowBodyBrush,
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 7, 0, 0),
            };

            var copy = BuildActionButton("Copy", prompt.DisplayTitle,
                (Style)FindResource("MdGhostButton"), (_, __) => CopyPrompt(prompt));
            copy.FontWeight = FontWeights.SemiBold;
            actions.Children.Add(copy);

            actions.Children.Add(BuildActionButton("Edit", prompt.DisplayTitle,
                (Style)FindResource("MdGhostButton"), (_, __) => OpenEditor(prompt), isEdit: true));

            bool armed = string.Equals(_pendingDeleteId, prompt.Id, StringComparison.Ordinal);
            actions.Children.Add(BuildActionButton(armed ? "Confirm delete" : "Delete", prompt.DisplayTitle,
                (Style)FindResource("MdDangerButton"), (_, __) => DeleteFromList(prompt), isDelete: true));

            stack.Children.Add(actions);

            return new Border
            {
                BorderBrush = DividerBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 7, 0, 8),
                Child = stack,
            };
        }

        private Button BuildActionButton(string text, string promptTitle, Style style,
            RoutedEventHandler handler, bool isEdit = false, bool isDelete = false)
        {
            var button = new Button
            {
                Style = style,
                Content = text,
                FontSize = 10.5,
                Margin = new Thickness(0, 0, 10, 0),
                Padding = new Thickness(2, 1, 2, 1),
            };
            if (isDelete) button.Margin = new Thickness(0);

            string verb = isDelete ? "Delete prompt " : (isEdit ? "Edit prompt " : "Copy prompt ");
            AutomationProperties.SetName(button, verb + promptTitle);

            button.Click += handler;
            return button;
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

            EditorTitle.Text = "EDIT PROMPT";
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

            EditorTitle.Text = "NEW PROMPT";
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
            StatusText.Text = text;
            StatusText.Foreground = error
                ? ModuleUtil.Brush("#FF9A9A")
                : ModuleUtil.Brush("#9CC7E9");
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