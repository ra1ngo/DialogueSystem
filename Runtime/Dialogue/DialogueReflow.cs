using System;
using System.Collections.Generic;
using System.Text;
using DialogueSystem.Text;

namespace DialogueSystem
{
    internal static class DialogueReflow
    {
        // Soft wraps can consume a separator. Keep it when pages are joined
        // again, and preserve explicit page breaks even on a wider viewport.
        internal static bool CanMerge(Dictionary<int, string> boundaries, int index) =>
            !boundaries.TryGetValue(index, out string separator) || separator != "[page]";

        internal static string[] Revealed(string[] pages, int start, int end,
            Dictionary<int, string> boundaries, Func<string, bool> fits, out int revealedPages)
        {
            var read = Join(pages, start, end, boundaries, 0);
            var next = Join(pages, end, pages.Length, boundaries, 0);
            var fragments = DialoguePaginator.Paginate(read, fits, boundaries);
            revealedPages = fragments.Length;
            if (end == pages.Length) return fragments;

            var nextBreaks = new Dictionary<int, string>();
            var unread = DialoguePaginator.Paginate(next, fits, nextBreaks);
            foreach (var pair in nextBreaks) boundaries.Add(pair.Key + revealedPages, pair.Value);
            var result = new string[revealedPages + unread.Length];
            fragments.CopyTo(result, 0);
            unread.CopyTo(result, revealedPages);
            return result;
        }

        internal static string[] Remaining(string[] pages, int start, Dictionary<int, string> boundaries,
            Func<string, bool> fits, int consumed)
        {
            var source = Join(pages, start, pages.Length, boundaries, consumed);
            return DialoguePaginator.Paginate(source, fits, boundaries);
        }

        private static string Join(string[] pages, int start, int end,
            Dictionary<int, string> boundaries, int consumed)
        {
            var source = new StringBuilder();
            for (int i = start; i < end; i++)
            {
                if (i > start && boundaries.TryGetValue(i - 1, out string separator))
                    source.Append(separator);
                if (i != start || consumed == 0)
                {
                    source.Append(pages[i]);
                    continue;
                }
                foreach (var token in TextTokenParser.Parse(pages[i]))
                {
                    if (consumed > 0 && !token.IsClosing && token.Name is "event" or "pause" or "wait")
                    {
                        consumed--;
                        continue;
                    }
                    DialoguePaginator.AppendToken(source, token);
                }
            }
            return source.ToString();
        }

        // Wrapping can drop a space or newline at a page boundary. Map the cursor by
        // non-whitespace characters, then recover the renderer's UTF-16 offset.
        internal static int CountRevealed(string page, int visible)
        {
            int count = 0;
            foreach (var token in TextTokenParser.Parse(page))
            {
                if (token.Type != TextTokenType.Text) continue;
                foreach (char c in token.Text)
                {
                    if (visible-- <= 0) return count;
                    if (!char.IsWhiteSpace(c)) count++;
                }
            }
            return count;
        }

        internal static int CharacterOffset(string page, int count)
        {
            if (count == 0) return 0;
            int offset = 0;
            foreach (var token in TextTokenParser.Parse(page))
            {
                if (token.Type != TextTokenType.Text) continue;
                foreach (char c in token.Text)
                {
                    offset++;
                    if (!char.IsWhiteSpace(c) && --count == 0) return offset;
                }
            }
            return offset;
        }
    }
}
