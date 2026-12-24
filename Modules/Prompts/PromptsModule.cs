using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using RightDock.Data;
using RightDock.Modules.SmartClipboard;

namespace RightDock.Modules.Prompts
{
    internal sealed class PromptsModule : ProductivityModule
    {
        private ModuleContext _context;
        private PromptStore _store;

        internal event Action Changed;

        public override string Id => "prompts";

        public override string Name => "Prompts";

        public override string Description => "Keep prompts you reuse, with blanks to fill in, then copy or type them.";

        public override string IconKey => "lucide:sparkles";

        public override bool HasExpandedView => false;

        public override void Initialize(ModuleContext context)
        {
            _context = context;
            _store = new PromptStore(context.Database);
        }

        public override void Activate()
        {
            Changed?.Invoke();
        }

        public override FrameworkElement CreateCompactView()
        {
            return new PromptsCompactView(this);
        }

        internal List<PromptItem> Query()
        {
            return _store?.Query() ?? new List<PromptItem>();
        }

        /// <summary>Prompts that contain every word of the search; matches in the title come first.</summary>
        internal static List<PromptItem> Search(IEnumerable<PromptItem> prompts, string search)
        {
            string[] words = (search ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            return prompts
                .Where(prompt => words.All(word => Contains(prompt.Title, word) || Contains(prompt.Body, word)))
                .OrderBy(prompt => words.Length == 0 || words.All(word => Contains(prompt.Title, word)) ? 0 : 1)
                .ToList();
        }

        private static bool Contains(string text, string word)
        {
            return text != null && text.IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        /// <summary>Types the text into the last app used, with the typing settings of Smart Clipboard.</summary>
        internal bool TryStartTyping(string text, out string error)
        {
            if (!(_context?.FindModule?.Invoke("smart-clipboard") is SmartClipboardModule clipboard))
            {
                error = "Typing is part of Smart Clipboard. Turn that on under Settings, Modules.";
                return false;
            }

            if (!clipboard.TryStartTyping(text, out error)) return false;
            _context.ClosePopup?.Invoke(Id);
            return true;
        }

        internal PromptItem Get(string promptId)
        {
            return _store?.Get(promptId);
        }

        internal string Save(string promptId, string title, string body)
        {
            if (_store == null || string.IsNullOrWhiteSpace(body)) return null;

            var prompt = new PromptItem
            {
                Id = promptId,
                Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim(),
                Body = body.Trim(),
            };

            string id = string.IsNullOrWhiteSpace(promptId)
                ? _store.Add(prompt)
                : (_store.Update(prompt) ? promptId : null);

            if (id != null) Changed?.Invoke();
            return id;
        }

        internal void Delete(string promptId)
        {
            if (string.IsNullOrWhiteSpace(promptId)) return;

            if (_store != null && _store.Delete(promptId)) Changed?.Invoke();
        }

        internal static string Preview(string body, int max)
        {
            if (string.IsNullOrWhiteSpace(body)) return string.Empty;

            var builder = new StringBuilder();
            bool lastWasSpace = false;
            foreach (char c in body.Trim())
            {
                if (char.IsWhiteSpace(c))
                {
                    if (!lastWasSpace) builder.Append(' ');
                    lastWasSpace = true;
                }
                else
                {
                    builder.Append(c);
                    lastWasSpace = false;
                }
            }

            string text = builder.ToString().Trim();
            if (text.Length <= max) return text;
            return text.Substring(0, max - 1).TrimEnd() + "…";
        }
    }
}