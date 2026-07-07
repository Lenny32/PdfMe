using System.Text;
using System.Text.RegularExpressions;
using PdfMe.Markdown;

namespace PdfMe.Html;

/// <summary>
/// Maps the HTML tree onto the same Block/Inline AST the Markdown parser
/// produces, so layout and PDF emission are shared. Mixed content (text and
/// inline tags directly inside body/div/li) is flushed into implicit
/// paragraphs; whitespace is collapsed except inside &lt;pre&gt;.
/// </summary>
internal static partial class HtmlConverter
{
    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRunRe();

    [GeneratedRegex(@"text-align\s*:\s*(left|center|right)", RegexOptions.IgnoreCase)]
    private static partial Regex TextAlignRe();

    [GeneratedRegex(@"language-([\w#+.-]+)", RegexOptions.IgnoreCase)]
    private static partial Regex LanguageClassRe();

    private static readonly HashSet<string> SkippedTags = new(StringComparer.Ordinal)
    {
        "head", "title", "script", "style", "meta", "link", "base", "noscript", "template",
        "iframe", "svg", "canvas", "input", "button", "select", "textarea", "option",
    };

    private static readonly HashSet<string> GroupingTags = new(StringComparer.Ordinal)
    {
        "html", "body", "div", "section", "article", "main", "header", "footer",
        "nav", "aside", "figure", "center", "form", "details", "summary",
    };

    public static (List<Block> Blocks, string? Title) Convert(string html)
    {
        var root = HtmlParser.Parse(html);
        string? title = TextContent(FindElement(root, "title"));
        var body = FindElement(root, "body") ?? root;
        return (ConvertBlocks(body.Children), title);
    }

    // ---- block conversion --------------------------------------------------

    private static List<Block> ConvertBlocks(IReadOnlyList<HtmlNode> nodes)
    {
        var blocks = new List<Block>();
        var run = new List<Inline>();

        void Flush()
        {
            if (run.Count > 0 && run.Any(IsVisible))
                blocks.Add(new ParagraphBlock(run.ToList()));
            run.Clear();
        }

        foreach (var node in nodes)
        {
            switch (node)
            {
                case HtmlText t:
                    string collapsed = Collapse(t.Text);
                    if (collapsed.Length > 0) run.Add(new TextInline(collapsed));
                    break;

                case HtmlElement el when SkippedTags.Contains(el.Tag):
                    break;

                case HtmlElement el when GroupingTags.Contains(el.Tag):
                    Flush();
                    blocks.AddRange(ConvertBlocks(el.Children));
                    break;

                case HtmlElement el when HtmlParser.IsBlockTag(el.Tag):
                    Flush();
                    AppendBlock(blocks, el);
                    break;

                case HtmlElement el:
                    run.AddRange(ConvertInlineElement(el));
                    break;
            }
        }
        Flush();
        return blocks;
    }

    private static void AppendBlock(List<Block> blocks, HtmlElement el)
    {
        switch (el.Tag)
        {
            case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                blocks.Add(new HeadingBlock(el.Tag[1] - '0', ConvertInlines(el.Children)));
                break;
            case "p" or "caption" or "figcaption":
                var inlines = ConvertInlines(el.Children);
                if (inlines.Any(IsVisible))
                    blocks.Add(new ParagraphBlock(inlines));
                break;
            case "hr":
                blocks.Add(new ThematicBreakBlock());
                break;
            case "blockquote":
                blocks.Add(new QuoteBlock(ConvertBlocks(el.Children)));
                break;
            case "pre":
                blocks.Add(new CodeBlock(PreText(el), PreLanguage(el)));
                break;
            case "ul" or "ol":
                if (ConvertList(el) is { } list) blocks.Add(list);
                break;
            case "table":
                if (ConvertTable(el) is { } table) blocks.Add(table);
                break;
            default:
                // Stray li/td/tr etc. outside their containers: treat as grouping.
                blocks.AddRange(ConvertBlocks(el.Children));
                break;
        }
    }

    private static ListBlock? ConvertList(HtmlElement el)
    {
        bool ordered = el.Tag == "ol";
        int start = int.TryParse(el.Attr("start"), out int s) ? s : 1;
        var items = new List<ListItemBlock>();
        foreach (var child in el.Children.OfType<HtmlElement>())
        {
            if (child.Tag == "li")
                items.Add(new ListItemBlock(ConvertBlocks(child.Children)));
            else if (child.Tag is "ul" or "ol" && ConvertList(child) is { } nested)
                items.Add(new ListItemBlock(new Block[] { nested })); // sloppy but common nesting
        }
        if (items.Count == 0) return null;
        bool tight = items.All(i => i.Children.Count switch
        {
            0 => true,
            1 => i.Children[0] is ParagraphBlock or ListBlock,
            2 => i.Children[0] is ParagraphBlock && i.Children[1] is ListBlock,
            _ => false,
        });
        return new ListBlock(ordered, start, tight, items);
    }

    private static TableBlock? ConvertTable(HtmlElement el)
    {
        var trs = new List<(HtmlElement Tr, bool InHead)>();
        void CollectRows(HtmlElement parent, bool inHead)
        {
            foreach (var child in parent.Children.OfType<HtmlElement>())
            {
                if (child.Tag == "tr") trs.Add((child, inHead));
                else if (child.Tag == "thead") CollectRows(child, true);
                else if (child.Tag is "tbody" or "tfoot") CollectRows(child, false);
            }
        }
        CollectRows(el, false);
        if (trs.Count == 0) return null;

        var rawRows = new List<List<(IReadOnlyList<Inline> Inlines, TableAlignment Align, bool IsTh)>>();
        foreach (var (tr, _) in trs)
        {
            var cells = new List<(IReadOnlyList<Inline>, TableAlignment, bool)>();
            foreach (var cell in tr.Children.OfType<HtmlElement>())
            {
                if (cell.Tag is not ("td" or "th")) continue;
                cells.Add((CellInlines(cell), CellAlignment(cell), cell.Tag == "th"));
            }
            rawRows.Add(cells);
        }

        int cols = rawRows.Max(r => r.Count);
        if (cols == 0) return null;
        bool hasHeader = trs[0].InHead || rawRows[0].Any(c => c.IsTh);

        var alignments = new TableAlignment[cols];
        foreach (var row in rawRows)
            for (int c = 0; c < row.Count; c++)
                if (alignments[c] == TableAlignment.Default && row[c].Align != TableAlignment.Default)
                    alignments[c] = row[c].Align;

        var rows = new List<IReadOnlyList<IReadOnlyList<Inline>>>();
        foreach (var row in rawRows)
        {
            var padded = new List<IReadOnlyList<Inline>>(cols);
            for (int c = 0; c < cols; c++)
                padded.Add(c < row.Count ? row[c].Inlines : Array.Empty<Inline>());
            rows.Add(padded);
        }
        return new TableBlock(alignments, rows, hasHeader);
    }

    private static TableAlignment CellAlignment(HtmlElement cell)
    {
        string? align = cell.Attr("align");
        if (align is null && cell.Attr("style") is { } style)
            align = TextAlignRe().Match(style) is { Success: true } m ? m.Groups[1].Value : null;
        return align?.ToLowerInvariant() switch
        {
            "left" => TableAlignment.Left,
            "center" => TableAlignment.Center,
            "right" => TableAlignment.Right,
            _ => TableAlignment.Default,
        };
    }

    /// <summary>Cell content: single paragraph flattens directly; multiple blocks join with hard breaks.</summary>
    private static IReadOnlyList<Inline> CellInlines(HtmlElement cell)
    {
        var blocks = ConvertBlocks(cell.Children);
        if (blocks.Count == 0) return Array.Empty<Inline>();
        if (blocks.Count == 1 && blocks[0] is ParagraphBlock only) return only.Inlines;

        var result = new List<Inline>();
        foreach (var block in blocks)
        {
            if (result.Count > 0) result.Add(new LineBreakInline(true));
            result.AddRange(BlockToInlines(block));
        }
        return result;
    }

    private static IEnumerable<Inline> BlockToInlines(Block block) => block switch
    {
        ParagraphBlock p => p.Inlines,
        HeadingBlock h => new Inline[] { new EmphasisInline(true, h.Inlines) },
        CodeBlock c => new Inline[] { new CodeInline(c.Text.Replace('\n', ' ')) },
        QuoteBlock q => q.Children.SelectMany(BlockToInlines),
        ListBlock l => l.Items.SelectMany((item, i) =>
            new Inline[] { new TextInline(l.Ordered ? $"{l.Start + i}. " : "• ") }
                .Concat(item.Children.SelectMany(BlockToInlines))
                .Append(new LineBreakInline(true))),
        _ => Array.Empty<Inline>(),
    };

    // ---- inline conversion ---------------------------------------------------

    private static List<Inline> ConvertInlines(IReadOnlyList<HtmlNode> nodes)
    {
        var result = new List<Inline>();
        foreach (var node in nodes)
        {
            switch (node)
            {
                case HtmlText t:
                    string collapsed = Collapse(t.Text);
                    if (collapsed.Length > 0) result.Add(new TextInline(collapsed));
                    break;
                case HtmlElement el when SkippedTags.Contains(el.Tag):
                    break;
                case HtmlElement el:
                    result.AddRange(ConvertInlineElement(el));
                    break;
            }
        }
        return result;
    }

    private static IEnumerable<Inline> ConvertInlineElement(HtmlElement el)
    {
        switch (el.Tag)
        {
            case "b" or "strong":
                return new Inline[] { new EmphasisInline(true, ConvertInlines(el.Children)) };
            case "i" or "em" or "cite" or "var" or "dfn":
                return new Inline[] { new EmphasisInline(false, ConvertInlines(el.Children)) };
            case "u" or "ins":
                return new Inline[] { new UnderlineInline(ConvertInlines(el.Children)) };
            case "s" or "del" or "strike":
                return new Inline[] { new StrikeInline(ConvertInlines(el.Children)) };
            case "code" or "tt" or "kbd" or "samp":
                return new Inline[] { new CodeInline(Collapse(TextContent(el) ?? "")) };
            case "a":
                return el.Attr("href") is { Length: > 0 } href
                    ? new Inline[] { new LinkInline(href, ConvertInlines(el.Children)) }
                    : ConvertInlines(el.Children);
            case "br":
                return new Inline[] { new LineBreakInline(true) };
            case "img":
                return new Inline[] { new ImageInline(el.Attr("alt") ?? "", el.Attr("src") ?? "") };
            default:
                if (HtmlParser.IsBlockTag(el.Tag) || GroupingTags.Contains(el.Tag))
                {
                    // Block element in an inline context: separate it with hard breaks.
                    var inner = ConvertInlines(el.Children);
                    if (inner.Count == 0) return inner;
                    var list = new List<Inline> { new LineBreakInline(true) };
                    list.AddRange(inner);
                    list.Add(new LineBreakInline(true));
                    return list;
                }
                // span, font, small, big, sub, sup, abbr, mark, label, …: style passthrough.
                return ConvertInlines(el.Children);
        }
    }

    // ---- helpers -----------------------------------------------------------------

    private static string Collapse(string s) => WhitespaceRunRe().Replace(s, " ");

    private static bool IsVisible(Inline inline) => inline switch
    {
        TextInline t => !string.IsNullOrWhiteSpace(t.Text),
        LineBreakInline => false,
        EmphasisInline e => e.Children.Any(IsVisible),
        StrikeInline s => s.Children.Any(IsVisible),
        UnderlineInline u => u.Children.Any(IsVisible),
        LinkInline l => l.Children.Any(IsVisible) || l.Url.Length > 0,
        _ => true, // code, images
    };

    private static HtmlElement? FindElement(HtmlElement root, string tag)
    {
        foreach (var child in root.Children.OfType<HtmlElement>())
        {
            if (child.Tag == tag) return child;
            if (FindElement(child, tag) is { } found) return found;
        }
        return null;
    }

    private static string? TextContent(HtmlElement? el)
    {
        if (el is null) return null;
        var sb = new StringBuilder();
        void Walk(HtmlNode node)
        {
            if (node is HtmlText t) sb.Append(t.Text);
            else if (node is HtmlElement e)
                foreach (var child in e.Children) Walk(child);
        }
        foreach (var child in el.Children) Walk(child);
        return sb.ToString();
    }

    /// <summary>Verbatim text of a &lt;pre&gt; block; &lt;br&gt; becomes a newline.</summary>
    private static string PreText(HtmlElement pre)
    {
        var sb = new StringBuilder();
        void Walk(HtmlNode node)
        {
            if (node is HtmlText t) sb.Append(t.Text);
            else if (node is HtmlElement e)
            {
                if (e.Tag == "br") sb.Append('\n');
                else foreach (var child in e.Children) Walk(child);
            }
        }
        foreach (var child in pre.Children) Walk(child);
        string text = sb.ToString().Replace("\r\n", "\n").Replace('\r', '\n');
        if (text.StartsWith('\n')) text = text[1..];
        return text.TrimEnd('\n', ' ', '\t');
    }

    private static string? PreLanguage(HtmlElement pre)
    {
        foreach (var el in EnumerateElements(pre))
        {
            string? cls = el.Attr("class");
            if (cls is not null && LanguageClassRe().Match(cls) is { Success: true } m)
                return m.Groups[1].Value;
        }
        return null;
    }

    private static IEnumerable<HtmlElement> EnumerateElements(HtmlElement root)
    {
        foreach (var child in root.Children.OfType<HtmlElement>())
        {
            yield return child;
            foreach (var nested in EnumerateElements(child)) yield return nested;
        }
    }
}
