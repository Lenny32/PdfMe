using System.Text.RegularExpressions;

namespace PdfMe.Markdown;

/// <summary>
/// Line-based block-structure pass. Container blocks (quotes, list items)
/// strip their marker prefix and recurse. Known deviations from CommonMark,
/// by design: no setext headings, no lazy continuation lines, no
/// reference-style links.
/// </summary>
internal static partial class BlockParser
{
    [GeneratedRegex(@"^ {0,3}(#{1,6})(?:[ \t]+(.*?))?[ \t]*$")]
    private static partial Regex AtxHeadingRe();

    [GeneratedRegex(@"^ {0,3}([-_*])[ \t]*(\1[ \t]*){2,}$")]
    private static partial Regex ThematicBreakRe();

    [GeneratedRegex(@"^( {0,3})(`{3,}|~{3,})[ \t]*(.*)$")]
    private static partial Regex FenceOpenRe();

    [GeneratedRegex(@"^( {0,3})([*+-]|\d{1,9}[.)])(?:( +)(.*))?$")]
    private static partial Regex ListMarkerRe();

    public static List<Block> Parse(string markdown)
    {
        var normalized = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "    ");
        return ParseBlocks(normalized.Split('\n'));
    }

    private static List<Block> ParseBlocks(IReadOnlyList<string> lines)
    {
        var blocks = new List<Block>();
        int i = 0;
        while (i < lines.Count)
        {
            string line = lines[i];
            if (string.IsNullOrWhiteSpace(line)) { i++; continue; }

            if (Indent(line) >= 4)
            {
                blocks.Add(ParseIndentedCode(lines, ref i));
                continue;
            }
            if (FenceOpenRe().IsMatch(line))
            {
                blocks.Add(ParseFencedCode(lines, ref i));
                continue;
            }
            if (ThematicBreakRe().IsMatch(line))
            {
                blocks.Add(new ThematicBreakBlock());
                i++;
                continue;
            }
            if (AtxHeadingRe().Match(line) is { Success: true } h)
            {
                string content = h.Groups[2].Value;
                content = Regex.Replace(content, @"[ \t]+#+[ \t]*$", ""); // closing hashes
                blocks.Add(new HeadingBlock(h.Groups[1].Length, InlineParser.Parse(content)));
                i++;
                continue;
            }
            if (line.TrimStart().StartsWith('>'))
            {
                blocks.Add(ParseQuote(lines, ref i));
                continue;
            }
            if (MatchListMarker(line) is not null)
            {
                blocks.Add(ParseList(lines, ref i));
                continue;
            }
            if (IsTableStart(lines, i))
            {
                blocks.Add(ParseTable(lines, ref i));
                continue;
            }
            blocks.Add(ParseParagraph(lines, ref i));
        }
        return blocks;
    }

    private static int Indent(string line)
    {
        int n = 0;
        while (n < line.Length && line[n] == ' ') n++;
        return n;
    }

    private static CodeBlock ParseIndentedCode(IReadOnlyList<string> lines, ref int i)
    {
        var buf = new List<string>();
        while (i < lines.Count && (string.IsNullOrWhiteSpace(lines[i]) || Indent(lines[i]) >= 4))
        {
            buf.Add(string.IsNullOrWhiteSpace(lines[i]) ? "" : lines[i][4..]);
            i++;
        }
        while (buf.Count > 0 && buf[^1].Length == 0) buf.RemoveAt(buf.Count - 1);
        return new CodeBlock(string.Join("\n", buf), null);
    }

    private static CodeBlock ParseFencedCode(IReadOnlyList<string> lines, ref int i)
    {
        var open = FenceOpenRe().Match(lines[i]);
        int fenceIndent = open.Groups[1].Length;
        string fence = open.Groups[2].Value;
        string info = open.Groups[3].Value.Trim();
        string? language = info.Length > 0 ? info.Split(' ')[0] : null;
        if (fence[0] == '`' && info.Contains('`')) { /* not a valid backtick fence info; treat as plain fence anyway */ }
        i++;

        var buf = new List<string>();
        while (i < lines.Count)
        {
            string line = lines[i];
            var closeMatch = Regex.Match(line, @"^ {0,3}(`{3,}|~{3,})[ \t]*$");
            if (closeMatch.Success &&
                closeMatch.Groups[1].Value[0] == fence[0] &&
                closeMatch.Groups[1].Length >= fence.Length)
            {
                i++;
                break;
            }
            // Strip up to the opening fence's indentation.
            int strip = Math.Min(fenceIndent, Indent(line));
            buf.Add(line[strip..]);
            i++;
        }
        return new CodeBlock(string.Join("\n", buf), language);
    }

    private static QuoteBlock ParseQuote(IReadOnlyList<string> lines, ref int i)
    {
        var inner = new List<string>();
        while (i < lines.Count && !string.IsNullOrWhiteSpace(lines[i]) && lines[i].TrimStart().StartsWith('>'))
        {
            string line = lines[i].TrimStart();
            line = line[1..];
            if (line.StartsWith(' ')) line = line[1..];
            inner.Add(line);
            i++;
        }
        return new QuoteBlock(ParseBlocks(inner));
    }

    private sealed record ListMarker(int Indent, string Marker, int Pad, string Rest);

    private static ListMarker? MatchListMarker(string line)
    {
        if (ThematicBreakRe().IsMatch(line)) return null; // "- - -" is a rule, not a list
        var m = ListMarkerRe().Match(line);
        if (!m.Success) return null;
        int indent = m.Groups[1].Length;
        string marker = m.Groups[2].Value;
        int spaces = m.Groups[3].Success ? m.Groups[3].Length : 1;
        int pad = Math.Clamp(spaces, 1, 4);
        int contentStart = indent + marker.Length + pad;
        string rest = contentStart < line.Length ? line[contentStart..] : "";
        return new ListMarker(indent, marker, pad, rest);
    }

    private static ListBlock ParseList(IReadOnlyList<string> lines, ref int i)
    {
        var first = MatchListMarker(lines[i])!;
        bool ordered = char.IsDigit(first.Marker[0]);
        int start = ordered ? int.Parse(first.Marker[..^1]) : 1;
        var items = new List<ListItemBlock>();
        bool loose = false;

        while (i < lines.Count)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) break;
            var m = MatchListMarker(lines[i]);
            if (m is null || char.IsDigit(m.Marker[0]) != ordered) break;

            int contentIndent = m.Indent + m.Marker.Length + m.Pad;
            var itemLines = new List<string> { m.Rest };
            i++;
            bool blankPending = false;
            while (i < lines.Count)
            {
                string l = lines[i];
                if (string.IsNullOrWhiteSpace(l))
                {
                    blankPending = true;
                    itemLines.Add("");
                    i++;
                    continue;
                }
                if (Indent(l) >= contentIndent)
                {
                    if (blankPending) loose = true; // blank inside an item's content
                    blankPending = false;
                    itemLines.Add(l[contentIndent..]);
                    i++;
                    continue;
                }
                break;
            }
            while (itemLines.Count > 0 && itemLines[^1].Length == 0) itemLines.RemoveAt(itemLines.Count - 1);
            items.Add(new ListItemBlock(ParseBlocks(itemLines)));

            // A blank line between items makes the list loose.
            if (blankPending && i < lines.Count && MatchListMarker(lines[i]) is { } next &&
                char.IsDigit(next.Marker[0]) == ordered)
            {
                loose = true;
            }
        }
        return new ListBlock(ordered, start, !loose, items);
    }

    private static bool IsTableStart(IReadOnlyList<string> lines, int i)
    {
        if (i + 1 >= lines.Count) return false;
        if (!lines[i].Contains('|')) return false;
        if (!lines[i + 1].Contains('|') && !Regex.IsMatch(lines[i + 1], @"^ {0,3}:?-+:?\s*$")) return false;
        var headerCells = SplitRow(lines[i]);
        var delimCells = SplitRow(lines[i + 1]);
        if (delimCells.Count != headerCells.Count) return false;
        return delimCells.All(c => Regex.IsMatch(c.Trim(), @"^:?-+:?$"));
    }

    private static TableBlock ParseTable(IReadOnlyList<string> lines, ref int i)
    {
        var headerCells = SplitRow(lines[i]);
        var delimCells = SplitRow(lines[i + 1]);
        int cols = headerCells.Count;

        var alignments = delimCells.Select(c =>
        {
            string t = c.Trim();
            bool l = t.StartsWith(':');
            bool r = t.EndsWith(':');
            return (l, r) switch
            {
                (true, true) => TableAlignment.Center,
                (true, false) => TableAlignment.Left,
                (false, true) => TableAlignment.Right,
                _ => TableAlignment.Default,
            };
        }).ToList();

        var rows = new List<IReadOnlyList<IReadOnlyList<Inline>>> { ParseRow(headerCells, cols) };
        i += 2;
        while (i < lines.Count && !string.IsNullOrWhiteSpace(lines[i]) && lines[i].Contains('|'))
        {
            rows.Add(ParseRow(SplitRow(lines[i]), cols));
            i++;
        }
        return new TableBlock(alignments, rows);
    }

    private static IReadOnlyList<IReadOnlyList<Inline>> ParseRow(List<string> cells, int cols)
    {
        var result = new List<IReadOnlyList<Inline>>(cols);
        for (int c = 0; c < cols; c++)
            result.Add(c < cells.Count ? InlineParser.Parse(cells[c].Trim()) : Array.Empty<Inline>());
        return result;
    }

    /// <summary>Splits a table row on unescaped pipes; outer empty cells from leading/trailing pipes are dropped.</summary>
    private static List<string> SplitRow(string line)
    {
        var cells = new List<string>();
        var cur = new System.Text.StringBuilder();
        string t = line.Trim();
        for (int p = 0; p < t.Length; p++)
        {
            char c = t[p];
            if (c == '\\' && p + 1 < t.Length)
            {
                cur.Append(c).Append(t[p + 1]);
                p++;
            }
            else if (c == '|')
            {
                cells.Add(cur.ToString());
                cur.Clear();
            }
            else
            {
                cur.Append(c);
            }
        }
        cells.Add(cur.ToString());
        if (cells.Count > 1 && cells[0].Trim().Length == 0 && t.StartsWith('|')) cells.RemoveAt(0);
        if (cells.Count > 1 && cells[^1].Trim().Length == 0 && t.EndsWith('|')) cells.RemoveAt(cells.Count - 1);
        return cells;
    }

    private static ParagraphBlock ParseParagraph(IReadOnlyList<string> lines, ref int i)
    {
        var buf = new List<string>();
        while (i < lines.Count && !string.IsNullOrWhiteSpace(lines[i]) &&
               (buf.Count == 0 || !InterruptsParagraph(lines, i)))
        {
            buf.Add(lines[i]); // keep trailing spaces: they encode hard breaks
            i++;
        }
        return new ParagraphBlock(InlineParser.Parse(string.Join("\n", buf)));
    }

    private static bool InterruptsParagraph(IReadOnlyList<string> lines, int i)
    {
        string line = lines[i];
        if (Indent(line) >= 4) return false; // indented lines continue a paragraph
        if (FenceOpenRe().IsMatch(line)) return true;
        if (ThematicBreakRe().IsMatch(line)) return true;
        if (AtxHeadingRe().IsMatch(line)) return true;
        if (line.TrimStart().StartsWith('>')) return true;
        if (MatchListMarker(line) is { } m)
        {
            // An ordered list interrupts a paragraph only when numbered 1.
            if (!char.IsDigit(m.Marker[0]) || m.Marker[..^1] == "1")
                return m.Rest.Trim().Length > 0; // an empty item cannot interrupt
        }
        if (IsTableStart(lines, i)) return true;
        return false;
    }
}
