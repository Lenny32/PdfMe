using System.Text;

namespace PdfMe.Html;

/// <summary>
/// Forgiving HTML parser: tokenizes tags/text/comments and builds a tree with
/// a stack, applying void-element and implied-end-tag rules so common
/// hand-written (and slightly malformed) HTML parses sensibly. Entities are
/// decoded in text and attribute values. &lt;script&gt;/&lt;style&gt; content is consumed
/// as raw text and discarded.
/// </summary>
internal static class HtmlParser
{
    private static readonly HashSet<string> VoidElements = new(StringComparer.Ordinal)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta",
        "param", "source", "track", "wbr",
    };

    private static readonly HashSet<string> RawTextElements = new(StringComparer.Ordinal)
    {
        "script", "style",
    };

    private static readonly HashSet<string> BlockTags = new(StringComparer.Ordinal)
    {
        "p", "div", "section", "article", "main", "header", "footer", "nav", "aside",
        "figure", "figcaption", "center",
        "h1", "h2", "h3", "h4", "h5", "h6",
        "ul", "ol", "li", "blockquote", "pre", "hr",
        "table", "thead", "tbody", "tfoot", "tr", "td", "th", "caption",
    };

    public static bool IsBlockTag(string tag) => BlockTags.Contains(tag);

    public static HtmlElement Parse(string html)
    {
        var root = new HtmlElement { Tag = "#root" };
        var stack = new List<HtmlElement> { root };
        var text = new StringBuilder();
        int pos = 0;

        void FlushText()
        {
            if (text.Length == 0) return;
            stack[^1].Children.Add(new HtmlText { Text = text.ToString() });
            text.Clear();
        }

        while (pos < html.Length)
        {
            char c = html[pos];
            if (c == '&')
            {
                text.Append(DecodeEntityAt(html, ref pos));
                continue;
            }
            if (c != '<')
            {
                text.Append(c);
                pos++;
                continue;
            }

            // "<" — comment, declaration, close tag, open tag, or literal.
            if (html.AsSpan(pos).StartsWith("<!--"))
            {
                int end = html.IndexOf("-->", pos + 4, StringComparison.Ordinal);
                pos = end < 0 ? html.Length : end + 3;
                continue;
            }
            if (pos + 1 < html.Length && (html[pos + 1] == '!' || html[pos + 1] == '?'))
            {
                int end = html.IndexOf('>', pos);
                pos = end < 0 ? html.Length : end + 1;
                continue;
            }
            if (pos + 1 < html.Length && html[pos + 1] == '/')
            {
                int p = pos + 2;
                string name = ReadTagName(html, ref p);
                int end = html.IndexOf('>', p);
                pos = end < 0 ? html.Length : end + 1;
                if (name.Length == 0) continue;
                FlushText();
                CloseTag(stack, name);
                continue;
            }
            if (pos + 1 < html.Length && char.IsAsciiLetter(html[pos + 1]))
            {
                FlushText();
                pos = ParseOpenTag(html, pos, stack);
                continue;
            }
            text.Append('<');
            pos++;
        }
        FlushText();
        return root;
    }

    private static int ParseOpenTag(string html, int pos, List<HtmlElement> stack)
    {
        int p = pos + 1;
        string tag = ReadTagName(html, ref p);

        var element = new HtmlElement { Tag = tag };
        bool selfClosed = false;

        while (p < html.Length)
        {
            while (p < html.Length && char.IsWhiteSpace(html[p])) p++;
            if (p >= html.Length) break;
            if (html[p] == '>') { p++; break; }
            if (html[p] == '/')
            {
                selfClosed = true;
                p++;
                continue;
            }

            int nameStart = p;
            while (p < html.Length && html[p] is not ('=' or '/' or '>') && !char.IsWhiteSpace(html[p])) p++;
            string attrName = html[nameStart..p].ToLowerInvariant();
            string attrValue = "";

            while (p < html.Length && char.IsWhiteSpace(html[p])) p++;
            if (p < html.Length && html[p] == '=')
            {
                p++;
                while (p < html.Length && char.IsWhiteSpace(html[p])) p++;
                if (p < html.Length && (html[p] == '"' || html[p] == '\''))
                {
                    char quote = html[p++];
                    int valueStart = p;
                    while (p < html.Length && html[p] != quote) p++;
                    attrValue = DecodeEntities(html[valueStart..Math.Min(p, html.Length)]);
                    if (p < html.Length) p++;
                }
                else
                {
                    int valueStart = p;
                    while (p < html.Length && html[p] != '>' && html[p] != '/' && !char.IsWhiteSpace(html[p])) p++;
                    attrValue = DecodeEntities(html[valueStart..p]);
                }
            }
            if (attrName.Length > 0)
                element.Attributes.TryAdd(attrName, attrValue);
        }

        // Implied end tags: e.g. a new <li> closes the open <li>.
        while (stack.Count > 1 && ClosesImplied(stack[^1].Tag, tag))
            stack.RemoveAt(stack.Count - 1);

        stack[^1].Children.Add(element);

        if (RawTextElements.Contains(tag) && !selfClosed)
        {
            // Consume raw content up to the matching close tag; content is dropped.
            int close = html.IndexOf("</" + tag, p, StringComparison.OrdinalIgnoreCase);
            if (close < 0) return html.Length;
            int end = html.IndexOf('>', close);
            return end < 0 ? html.Length : end + 1;
        }

        if (!selfClosed && !VoidElements.Contains(tag))
            stack.Add(element);
        return p;
    }

    private static void CloseTag(List<HtmlElement> stack, string name)
    {
        for (int i = stack.Count - 1; i >= 1; i--)
        {
            if (stack[i].Tag == name)
            {
                stack.RemoveRange(i, stack.Count - i);
                return;
            }
        }
        // No matching open tag: ignore the stray close tag.
    }

    private static bool ClosesImplied(string open, string incoming) => open switch
    {
        "p" => BlockTags.Contains(incoming),
        "li" => incoming is "li",
        "td" or "th" => incoming is "td" or "th" or "tr" or "thead" or "tbody" or "tfoot",
        "tr" => incoming is "tr" or "thead" or "tbody" or "tfoot",
        "thead" or "tbody" or "tfoot" => incoming is "thead" or "tbody" or "tfoot",
        _ => false,
    };

    private static string ReadTagName(string html, ref int p)
    {
        int start = p;
        while (p < html.Length && (char.IsAsciiLetterOrDigit(html[p]) || html[p] == '-')) p++;
        return html[start..p].ToLowerInvariant();
    }

    /// <summary>Decodes the entity starting at <paramref name="pos"/> (which points at '&amp;'); advances pos.</summary>
    private static string DecodeEntityAt(string s, ref int pos)
    {
        int semi = s.IndexOf(';', pos + 1, Math.Min(32, s.Length - pos - 1));
        if (semi > pos + 1 && Entities.TryDecode(s[(pos + 1)..semi], out string decoded))
        {
            pos = semi + 1;
            return decoded;
        }
        pos++;
        return "&";
    }

    public static string DecodeEntities(string s)
    {
        if (!s.Contains('&')) return s;
        var sb = new StringBuilder(s.Length);
        int pos = 0;
        while (pos < s.Length)
        {
            if (s[pos] == '&')
            {
                sb.Append(DecodeEntityAt(s, ref pos));
            }
            else
            {
                sb.Append(s[pos]);
                pos++;
            }
        }
        return sb.ToString();
    }
}
