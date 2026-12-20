using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Zaffre.UI
{
    /// <summary>
    /// Named sets of tags for <see cref="MsdfText"/>: &lt;style=Title&gt;Text&lt;/style&gt; reads as the opening tags of Title, Text, and its closing tags.
    /// Change a style here and every text that uses it changes. Give it to a text, or set <see cref="Default"/> for all texts that have none.
    /// Styles can use other styles. An unknown name is plain text, like any other tag that is not known.
    /// </summary>
    [CreateAssetMenu(menuName = "MSDF Style Sheet", fileName = "Style Sheet", order = 1001)]
    public sealed class MsdfStyleSheet : ScriptableObject
    {
        [Serializable]
        public sealed class Style
        {
            public string name = "";
            [Tooltip("Tags that open the style, such as <b><color=#ffcc00><size=120%>.")]
            [TextArea(1, 4)] public string opening = "";
            [Tooltip("Tags that close it. Left empty, they are the closing tags of the opening ones, in reverse order.")]
            [TextArea(1, 4)] public string closing = "";
        }

        const int Deepest = 4;

        [SerializeField] List<Style> styles = new();

        static readonly StringBuilder Text = new();
        static readonly Stack<Style> Open = new();

        /// <summary>The style sheet of texts that have none of their own.</summary>
        public static MsdfStyleSheet Default { get; set; }

        public IReadOnlyList<Style> Styles => styles;

        /// <summary>Adds a style, or changes the one with this name. closing may be null.</summary>
        public void Set(string name, string opening, string closing = null)
        {
            var style = Find(name.AsSpan());
            if (style == null)
                styles.Add(style = new Style { name = name });
            style.opening = opening ?? "";
            style.closing = closing ?? "";
        }

        Style Find(ReadOnlySpan<char> name)
        {
            foreach (var style in styles)
                if (style != null && name.Equals(style.name.AsSpan(), StringComparison.OrdinalIgnoreCase))
                    return style;
            return null;
        }

        static string ClosingOf(Style style)
        {
            if (!string.IsNullOrEmpty(style.closing))
                return style.closing;
            // </b></color> ... for <color=..><b>: the names of the opening tags, last first
            var names = new List<string>();
            for (var at = style.opening.IndexOf('<'); at >= 0; at = style.opening.IndexOf('<', at + 1))
            {
                var end = style.opening.IndexOf('>', at);
                if (end < 0)
                    break;
                var tag = style.opening.Substring(at + 1, end - at - 1);
                if (tag.StartsWith("/") || tag.StartsWith("br", StringComparison.OrdinalIgnoreCase) || tag.StartsWith("sprite", StringComparison.OrdinalIgnoreCase))
                    continue;
                var stop = tag.IndexOfAny(new[] { '=', ' ' });
                names.Add(stop < 0 ? tag : tag[..stop]);
            }
            var closing = new StringBuilder();
            for (var i = names.Count - 1; i >= 0; i--)
                closing.Append("</").Append(names[i][0] == '#' ? "color" : names[i]).Append('>');
            return closing.ToString();
        }

        /// <summary>The text with its style tags replaced by the tags they stand for. The text itself if it has none.</summary>
        internal static string Expand(string text, MsdfStyleSheet sheet)
        {
            if (sheet == null || text.IndexOf("<style", StringComparison.OrdinalIgnoreCase) < 0)
                return text;
            Text.Clear();
            Open.Clear();
            sheet.Expand(text, 0);
            return Text.ToString();
        }

        void Expand(string text, int depth)
        {
            var plain = false;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                var end = c == '<' ? text.IndexOf('>', i) : -1;
                if (end < 0)
                {
                    Text.Append(c);
                    continue;
                }
                var tag = text.AsSpan(i + 1, end - i - 1);
                if (tag.Equals("noparse".AsSpan(), StringComparison.OrdinalIgnoreCase) || tag.Equals("/noparse".AsSpan(), StringComparison.OrdinalIgnoreCase))
                    plain = tag[0] != '/';
                Style style = null;
                if (!plain && depth < Deepest)
                {
                    if (tag.Equals("/style".AsSpan(), StringComparison.OrdinalIgnoreCase) && Open.Count > 0)
                    {
                        Expand(ClosingOf(Open.Pop()), depth + 1);
                        i = end;
                        continue;
                    }
                    if (tag.StartsWith("style=".AsSpan(), StringComparison.OrdinalIgnoreCase))
                        style = Find(tag[6..].Trim().Trim('"'));
                }
                if (style == null)
                {
                    Text.Append(text, i, end - i + 1);
                    i = end;
                    continue;
                }
                // Pushed after its opening, so that the next </style> closes this one: styles opened by its opening are closed by its closing
                Expand(style.opening ?? "", depth + 1);
                Open.Push(style);
                i = end;
            }
        }
    }
}
