using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using RightDock.Data;

namespace RightDock.Modules.Prompts
{
    internal sealed class PromptsModule : ProductivityModule
    {
        private PromptStore _store;

        internal event Action Changed;

        public override string Id => "prompts";

        public override string Name => "Prompts";

        public override string Description => "Save reusable prompts and copy them to the clipboard in one click.";

        public override string IconKey => "lucide:sparkles";

        public override bool HasExpandedView => false;

        public override void Initialize(ModuleContext context)
        {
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