using System.Text;
using System.Text.RegularExpressions;

namespace PdfMe.Markdown;

/// <summary>
/// Inline pass: emphasis via the CommonMark delimiter-stack algorithm over a
/// doubly-linked node list, plus code spans, links, images, autolinks,
/// entities, escapes and breaks.
/// </summary>
internal static partial class InlineParser
{
    [GeneratedRegex(@"^<([a-zA-Z][a-zA-Z0-9+.\-]{1,31}:[^<>\x00-\x20]*)>")]
    private static partial Regex AutolinkRe();

    [GeneratedRegex(@"^&(#\d{1,7}|#[xX][0-9a-fA-F]{1,6}|[a-zA-Z][a-zA-Z0-9]{1,31});")]
    private static partial Regex EntityRe();

    public static List<Inline> Parse(string text) => new Parser(text).Run();

    private sealed class Node
    {
        public string? Txt;
        public Inline? Inl;
        public Node? Prev, Next;
    }

    private sealed class Delim
    {
        public required Node Node;
        public char C;
        public int Count;
        public int Orig;
        public bool CanOpen, CanClose;
    }

    private sealed class Bracket
    {
        public required Node Node;
        public bool Image;
        public bool Active = true;
        public int DelimBottom;
    }

    private sealed class Parser
    {
        private readonly string _text;
        private int _pos;
        private readonly Node _head = new();
        private Node _tail;
        private readonly List<Delim> _delims = new();
        private readonly List<Bracket> _brackets = new();
        private readonly StringBuilder _sb = new();

        public Parser(string text)
        {
            _text = text;
            _tail = _head;
        }

        public List<Inline> Run()
        {
            while (_pos < _text.Length)
            {
                char c = _text[_pos];
                switch (c)
                {
                    case '\\': HandleEscape(); break;
                    case '`': HandleCodeSpan(); break;
                    case '\n': HandleNewline(); break;
                    case '*' or '_' or '~': HandleDelimRun(c); break;
                    case '<': HandleAutolink(); break;
                    case '&': HandleEntity(); break;
                    case '[': HandleOpenBracket(image: false); break;
                    case '!':
                        if (_pos + 1 < _text.Length && _text[_pos + 1] == '[') HandleOpenBracket(image: true);
                        else { _sb.Append('!'); _pos++; }
                        break;
                    case ']': HandleCloseBracket(); break;
                    default: _sb.Append(c); _pos++; break;
                }
            }
            FlushText();
            ProcessEmphasis(0);
            return Finalize(_head.Next, null);
        }

        private void HandleEscape()
        {
            if (_pos + 1 < _text.Length && _text[_pos + 1] == '\n')
            {
                FlushText();
                Append(new Node { Inl = new LineBreakInline(true) });
                _pos += 2;
                SkipLineLeadingSpaces();
            }
            else if (_pos + 1 < _text.Length && IsAsciiPunct(_text[_pos + 1]))
            {
                _sb.Append(_text[_pos + 1]);
                _pos += 2;
            }
            else
            {
                _sb.Append('\\');
                _pos++;
            }
        }

        private void HandleCodeSpan()
        {
            int n = RunLength(_pos, '`');
            int scan = _pos + n;
            while (scan < _text.Length)
            {
                int tick = _text.IndexOf('`', scan);
                if (tick < 0) break;
                int m = RunLength(tick, '`');
                if (m == n)
                {
                    string content = _text[(_pos + n)..tick].Replace('\n', ' ');
                    if (content.Length >= 2 && content[0] == ' ' && content[^1] == ' ' && content.Trim().Length > 0)
                        content = content[1..^1];
                    FlushText();
                    Append(new Node { Inl = new CodeInline(content) });
                    _pos = tick + m;
                    return;
                }
                scan = tick + m;
            }
            _sb.Append('`', n);
            _pos += n;
        }

        private void HandleNewline()
        {
            int spaces = 0;
            while (spaces < _sb.Length && _sb[_sb.Length - 1 - spaces] == ' ') spaces++;
            bool hard = spaces >= 2;
            _sb.Length -= spaces;
            FlushText();
            Append(new Node { Inl = new LineBreakInline(hard) });
            _pos++;
            SkipLineLeadingSpaces();
        }

        private void SkipLineLeadingSpaces()
        {
            while (_pos < _text.Length && _text[_pos] == ' ') _pos++;
        }

        private void HandleDelimRun(char c)
        {
            int n = RunLength(_pos, c);
            char prev = _pos > 0 ? _text[_pos - 1] : '\n';
            char next = _pos + n < _text.Length ? _text[_pos + n] : '\n';

            bool leftFlank = !IsWs(next) && !(IsPunct(next) && !IsWs(prev) && !IsPunct(prev));
            bool rightFlank = !IsWs(prev) && !(IsPunct(prev) && !IsWs(next) && !IsPunct(next));
            bool canOpen, canClose;
            if (c == '_')
            {
                canOpen = leftFlank && (!rightFlank || IsPunct(prev));
                canClose = rightFlank && (!leftFlank || IsPunct(next));
            }
            else
            {
                canOpen = leftFlank;
                canClose = rightFlank;
            }

            FlushText();
            var node = new Node { Txt = new string(c, n) };
            Append(node);
            bool eligible = c != '~' || n == 2; // strikethrough requires exactly ~~
            if (eligible && (canOpen || canClose))
                _delims.Add(new Delim { Node = node, C = c, Count = n, Orig = n, CanOpen = canOpen, CanClose = canClose });
            _pos += n;
        }

        private void HandleAutolink()
        {
            var m = AutolinkRe().Match(_text[_pos..]);
            if (m.Success)
            {
                string url = m.Groups[1].Value;
                FlushText();
                Append(new Node { Inl = new LinkInline(url, new Inline[] { new TextInline(url) }) });
                _pos += m.Length;
            }
            else
            {
                _sb.Append('<');
                _pos++;
            }
        }

        private void HandleEntity()
        {
            var m = EntityRe().Match(_text[_pos..]);
            if (m.Success && TryDecodeEntity(m.Groups[1].Value, out string decoded))
            {
                _sb.Append(decoded);
                _pos += m.Length;
            }
            else
            {
                _sb.Append('&');
                _pos++;
            }
        }

        private void HandleOpenBracket(bool image)
        {
            FlushText();
            var node = new Node { Txt = image ? "![" : "[" };
            Append(node);
            _brackets.Add(new Bracket { Node = node, Image = image, DelimBottom = _delims.Count });
            _pos += image ? 2 : 1;
        }

        private void HandleCloseBracket()
        {
            FlushText();
            if (_brackets.Count == 0)
            {
                _sb.Append(']');
                _pos++;
                return;
            }
            var opener = _brackets[^1];
            if (!opener.Active)
            {
                _brackets.RemoveAt(_brackets.Count - 1);
                _sb.Append(']');
                _pos++;
                return;
            }

            int p = _pos + 1;
            if (!TryParseLinkSuffix(ref p, out string url))
            {
                _brackets.RemoveAt(_brackets.Count - 1);
                _sb.Append(']');
                _pos++;
                return;
            }

            ProcessEmphasis(opener.DelimBottom);
            var children = Finalize(opener.Node.Next, null);
            var replacement = new Node
            {
                Inl = opener.Image
                    ? new ImageInline(PlainText(children), url)
                    : new LinkInline(url, children),
            };
            var before = opener.Node.Prev!;
            before.Next = replacement;
            replacement.Prev = before;
            _tail = replacement;

            _brackets.RemoveAt(_brackets.Count - 1);
            if (!opener.Image)
                foreach (var b in _brackets)
                    if (!b.Image) b.Active = false; // no links inside links

            if (_delims.Count > opener.DelimBottom)
                _delims.RemoveRange(opener.DelimBottom, _delims.Count - opener.DelimBottom);
            _pos = p;
        }

        /// <summary>Parses "(dest optional-title)" immediately after the closing bracket.</summary>
        private bool TryParseLinkSuffix(ref int p, out string url)
        {
            url = "";
            if (p >= _text.Length || _text[p] != '(') return false;
            p++;
            SkipWs(ref p);

            var dest = new StringBuilder();
            if (p < _text.Length && _text[p] == '<')
            {
                p++;
                while (p < _text.Length && _text[p] != '>')
                {
                    if (_text[p] == '\n' || _text[p] == '<') return false;
                    if (_text[p] == '\\' && p + 1 < _text.Length) p++;
                    dest.Append(_text[p]);
                    p++;
                }
                if (p >= _text.Length) return false;
                p++;
            }
            else
            {
                int depth = 0;
                while (p < _text.Length)
                {
                    char c = _text[p];
                    if (char.IsWhiteSpace(c)) break;
                    if (c == '(') depth++;
                    if (c == ')')
                    {
                        if (depth == 0) break;
                        depth--;
                    }
                    if (c == '\\' && p + 1 < _text.Length)
                    {
                        p++;
                        dest.Append(_text[p]);
                    }
                    else
                    {
                        dest.Append(c);
                    }
                    p++;
                }
            }
            SkipWs(ref p);

            // Optional title in "…", '…' or (…) — parsed and discarded.
            if (p < _text.Length && (_text[p] == '"' || _text[p] == '\'' || _text[p] == '('))
            {
                char close = _text[p] == '(' ? ')' : _text[p];
                p++;
                while (p < _text.Length && _text[p] != close)
                {
                    if (_text[p] == '\\' && p + 1 < _text.Length) p++;
                    p++;
                }
                if (p >= _text.Length) return false;
                p++;
                SkipWs(ref p);
            }

            if (p >= _text.Length || _text[p] != ')') return false;
            p++;
            url = dest.ToString();
            return true;
        }

        private void SkipWs(ref int p)
        {
            while (p < _text.Length && char.IsWhiteSpace(_text[p])) p++;
        }

        private void ProcessEmphasis(int bottom)
        {
            int i = bottom;
            while (i < _delims.Count)
            {
                var closer = _delims[i];
                if (!closer.CanClose)
                {
                    i++;
                    continue;
                }
                Delim? opener = null;
                int j = i - 1;
                while (j >= bottom)
                {
                    var d = _delims[j];
                    if (d.C == closer.C && d.CanOpen && d.Count > 0)
                    {
                        // "Rule of three" guards cases like *foo**bar*.
                        bool oddMatch = (closer.CanOpen || d.CanClose) &&
                                        closer.C != '~' &&
                                        (d.Orig + closer.Orig) % 3 == 0 &&
                                        !(d.Orig % 3 == 0 && closer.Orig % 3 == 0);
                        if (!oddMatch) { opener = d; break; }
                    }
                    j--;
                }
                if (opener is null)
                {
                    if (!closer.CanOpen) _delims.RemoveAt(i); // dead delimiter, stays as text
                    else i++;
                    continue;
                }

                int use = closer.C == '~' ? 2 : (opener.Count >= 2 && closer.Count >= 2 ? 2 : 1);

                var children = Finalize(opener.Node.Next, closer.Node);
                var wrap = new Node
                {
                    Inl = closer.C == '~'
                        ? new StrikeInline(children)
                        : new EmphasisInline(use == 2, children),
                };
                opener.Node.Next = wrap;
                wrap.Prev = opener.Node;
                wrap.Next = closer.Node;
                closer.Node.Prev = wrap;

                opener.Count -= use;
                opener.Node.Txt = opener.Node.Txt![..opener.Count];
                closer.Count -= use;
                closer.Node.Txt = closer.Node.Txt![..closer.Count];

                _delims.RemoveRange(j + 1, i - j - 1);
                int ci = j + 1;
                if (opener.Count == 0)
                {
                    Unlink(opener.Node);
                    _delims.RemoveAt(j);
                    ci--;
                }
                if (closer.Count == 0)
                {
                    Unlink(closer.Node);
                    _delims.RemoveAt(ci);
                }
                i = ci;
            }
            // Unmatched delimiters above `bottom` remain as literal text nodes.
            if (_delims.Count > bottom)
                _delims.RemoveRange(bottom, _delims.Count - bottom);
        }

        private void Unlink(Node node)
        {
            node.Prev!.Next = node.Next;
            if (node.Next is not null) node.Next.Prev = node.Prev;
            else _tail = node.Prev;
        }

        private void Append(Node n)
        {
            n.Prev = _tail;
            _tail.Next = n;
            _tail = n;
        }

        private void FlushText()
        {
            if (_sb.Length == 0) return;
            Append(new Node { Txt = _sb.ToString() });
            _sb.Clear();
        }

        private int RunLength(int start, char c)
        {
            int n = 0;
            while (start + n < _text.Length && _text[start + n] == c) n++;
            return n;
        }

        /// <summary>Converts nodes in [from, to) to inlines, merging adjacent text.</summary>
        private static List<Inline> Finalize(Node? from, Node? to)
        {
            var result = new List<Inline>();
            var txt = new StringBuilder();
            for (var n = from; n is not null && n != to; n = n.Next)
            {
                if (n.Txt is { Length: > 0 })
                {
                    txt.Append(n.Txt);
                }
                else if (n.Inl is not null)
                {
                    if (txt.Length > 0)
                    {
                        result.Add(new TextInline(txt.ToString()));
                        txt.Clear();
                    }
                    result.Add(n.Inl);
                }
            }
            if (txt.Length > 0)
                result.Add(new TextInline(txt.ToString()));
            return result;
        }
    }

    internal static string PlainText(IReadOnlyList<Inline> inlines)
    {
        var sb = new StringBuilder();
        void Walk(IReadOnlyList<Inline> items)
        {
            foreach (var inline in items)
            {
                switch (inline)
                {
                    case TextInline t: sb.Append(t.Text); break;
                    case CodeInline c: sb.Append(c.Text); break;
                    case EmphasisInline e: Walk(e.Children); break;
                    case StrikeInline s: Walk(s.Children); break;
                    case UnderlineInline u: Walk(u.Children); break;
                    case LinkInline l: Walk(l.Children); break;
                    case ImageInline img: sb.Append(img.Alt); break;
                    case LineBreakInline: sb.Append(' '); break;
                }
            }
        }
        Walk(inlines);
        return sb.ToString();
    }

    private static bool IsAsciiPunct(char c) =>
        c is >= '!' and <= '/' or >= ':' and <= '@' or >= '[' and <= '`' or >= '{' and <= '~';

    private static bool IsWs(char c) => char.IsWhiteSpace(c);

    private static bool IsPunct(char c) => IsAsciiPunct(c) || char.IsPunctuation(c) || char.IsSymbol(c);

    private static bool TryDecodeEntity(string entity, out string decoded) =>
        Entities.TryDecode(entity, out decoded);

}
