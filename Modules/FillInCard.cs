using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace RightDock.Modules
{
    /// <summary>
    /// Takes the place of a prompt or snippet card while its blanks are filled in. The text at
    /// the top shows the answers as they are typed.
    /// </summary>
    internal sealed class FillInCard : Border
    {
        private readonly string _text;
        private readonly Action<string, bool> _use;
        private readonly Action _cancel;
        private readonly bool _type;
        private readonly TextBlock _preview;
        private readonly List<TextBox> _boxes = new List<TextBox>();
        private readonly Dictionary<string, string> _answers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private TextBox _last;

        /// <param name="type">True when the person clicked Type, which Enter then does.</param>
        /// <param name="use">Gets the finished text, and whether to type it or copy it.</param>
        internal FillInCard(FrameworkElement host, string itemId, string title, string text, bool type,
            Action<string, bool> use, Action cancel)
        {
            ItemId = itemId;
            _text = text;
            _type = type;
            _use = use;
            _cancel = cancel;

            Background = Palette.Card;
            BorderThickness = new Thickness(1);
            SetResourceReference(BorderBrushProperty, PanelUi.AccentKey);
            CornerRadius = new CornerRadius(12);
            Padding = new Thickness(12, 10, 12, 12);
            Margin = new Thickness(0, 0, 0, 6);
            AutomationProperties.SetAutomationId(this, "FillInCard");

            var stack = new StackPanel();
            TextBlock heading = PanelUi.Title(title);
            heading.FontWeight = FontWeights.SemiBold;
            stack.Children.Add(heading);

            _preview = new TextBlock
            {
                FontSize = 12,
                LineHeight = 18,
                Foreground = Palette.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
            };
            stack.Children.Add(new ScrollViewer
            {
                Content = _preview,
                MaxHeight = 130,
                Margin = new Thickness(0, 4, 0, 2),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            });

            foreach (string name in TextBlanks.ToAsk(text)) AddBox(host, stack, name);

            stack.Children.Add(new TextBlock
            {
                Text = "Enter goes on, Shift+Enter starts a new line. A box left empty keeps its {blank}.",
                Style = (Style)host.FindResource("MdCaption"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(1, 7, 0, 0),
            });

            var buttons = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
            buttons.Children.Add(MakeButton(host, "MdPrimaryButton", type ? "Type" : "Copy", () => Finish(type)));
            buttons.Children.Add(MakeButton(host, "MdSecondaryButton", type ? "Copy" : "Type", () => Finish(!type)));
            buttons.Children.Add(MakeButton(host, "MdGhostButton", "Cancel", Cancel));
            stack.Children.Add(buttons);
            Child = stack;

            ShowPreview();
            Loaded += (_, __) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!IsLoaded) return;

                // The whole card first; the box asks for no more than itself when it gets the keyboard.
                BringIntoView();
                UpdateLayout();

                // The list around it is rebuilt now and then, which takes the keyboard away.
                if (!(Keyboard.FocusedElement is TextBox)) _last?.Focus();
            }));
        }

        /// <summary>The prompt or snippet being filled in.</summary>
        internal string ItemId { get; }

        internal IReadOnlyList<TextBox> Boxes => _boxes;

        internal void Cancel()
        {
            _cancel?.Invoke();
        }

        internal void Finish(bool type)
        {
            _use?.Invoke(TextBlanks.Fill(_text, _answers, DateTime.Now), type);
        }

        /// <summary>The card the keyboard is in, if any, so Esc can close it before the panel.</summary>
        internal static FillInCard WithKeyboard()
        {
            DependencyObject element = Keyboard.FocusedElement as DependencyObject;
            while (element != null && !(element is FillInCard)) element = LogicalTreeHelper.GetParent(element);
            return element as FillInCard;
        }

        private void AddBox(FrameworkElement host, Panel panel, string name)
        {
            string label = char.ToUpper(name[0]) + name.Substring(1);
            panel.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11.5,
                Foreground = Palette.Text,
                Margin = new Thickness(1, 7, 0, 3),
            });

            var box = new TextBox
            {
                Style = (Style)host.FindResource("MdInput"),
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 92,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            };
            AutomationProperties.SetName(box, label);
            AutomationProperties.SetAutomationId(box, "FillInBox");
            box.TextChanged += (_, __) =>
            {
                _answers[name] = box.Text;
                ShowPreview();
            };
            box.GotKeyboardFocus += (_, __) => _last = box;
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || Keyboard.Modifiers == ModifierKeys.Shift) return;
                e.Handled = true;
                int next = _boxes.IndexOf(box) + 1;
                if (next < _boxes.Count) _boxes[next].Focus();
                else Finish(_type);
            };

            _boxes.Add(box);
            _last ??= box;
            panel.Children.Add(box);
        }

        private static Button MakeButton(FrameworkElement host, string style, string text, Action onClick)
        {
            var button = new Button
            {
                Style = (Style)host.FindResource(style),
                Content = text,
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(15, 6, 15, 6),
                VerticalAlignment = VerticalAlignment.Center,
            };
            button.Click += (_, __) => onClick();
            return button;
        }

        private void ShowPreview()
        {
            _preview.Inlines.Clear();
            foreach (TextBlanks.Part part in TextBlanks.Split(_text))
            {
                if (part.Name == null)
                {
                    _preview.Inlines.Add(new Run(part.Text));
                    continue;
                }

                string answer = TextBlanks.Answer(part.Name, _answers, DateTime.Now);
                var run = new Run(answer ?? part.Text) { FontWeight = answer == null ? FontWeights.Normal : FontWeights.SemiBold };
                run.SetResourceReference(TextElement.ForegroundProperty, PanelUi.AccentKey);
                _preview.Inlines.Add(run);
            }
        }
    }
}
