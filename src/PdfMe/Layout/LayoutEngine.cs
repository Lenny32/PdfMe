using System.Text;
using PdfMe.Markdown;
using PdfMe.Pdf;

namespace PdfMe.Layout;

/// <summary>
/// Turns the block AST into pages of positioned fragments. Maintains a
/// top-based vertical cursor; page breaks happen line-by-line (row-by-row for
/// tables, never inside a row).
/// </summary>
internal sealed class LayoutEngine
{
    private readonly PdfOptions _opt;
    private readonly Func<string, ResolvedImage?> _resolveImage;
    private readonly List<LayoutPage> _pages = new();
    private LayoutPage _page = null!;
    private int _pageIndex = -1;
    private double _y;
    private double _pending;

    public LayoutEngine(PdfOptions opt, Func<string, ResolvedImage?> resolveImage)
    {
        _opt = opt;
        _resolveImage = resolveImage;
    }

    private double Base => _opt.BaseFontSize;
    private double Bottom => _opt.PageSize.Height - _opt.MarginBottom;

    public IReadOnlyList<LayoutPage> Run(IReadOnlyList<Block> blocks)
    {
        NewPage();
        LayoutBlocks(blocks, new Ctx(_opt.MarginLeft, _opt.PageSize.Width - _opt.MarginRight, Rgb.Black), tight: false);
        return _pages;
    }

    private readonly record struct Ctx(double Left, double Right, Rgb Color)
    {
        public double Width => Right - Left;
    }

    // ---- styled runs and word tokens -------------------------------------

    internal readonly record struct RunStyle(bool Bold, bool Italic, bool Code, bool Strike, string? LinkUrl, bool Underline = false)
    {
        public PdfFont Font => StandardFonts.Select(Code, Bold, Italic);
    }

    private sealed record Piece(string Text, RunStyle Style)
    {
        public double SizeFor(double baseSize) => Style.Code ? baseSize * Styles.CodeFontScale : baseSize;
    }

    private abstract record Tok;
    private sealed record WordTok(IReadOnlyList<Piece> Pieces) : Tok;
    private sealed record HardBreakTok : Tok;
    private sealed record ImageTok(string Alt, string Src) : Tok;

    /// <summary>Flattens an inline tree into word tokens; adjacent inlines without whitespace stay one word.</summary>
    private static List<Tok> FlattenTokens(IReadOnlyList<Inline> inlines, RunStyle rootStyle)
    {
        var tokens = new List<Tok>();
        var pieces = new List<Piece>();
        var buf = new StringBuilder();
        RunStyle bufStyle = rootStyle;

        void FlushPiece()
        {
            if (buf.Length == 0) return;
            pieces.Add(new Piece(buf.ToString(), bufStyle));
            buf.Clear();
        }

        void CloseWord()
        {
            FlushPiece();
            if (pieces.Count == 0) return;
            tokens.Add(new WordTok(pieces.ToList()));
            pieces.Clear();
        }

        void Text(string s, RunStyle st)
        {
            foreach (char c in s)
            {
                if (c is ' ' or '\t')
                {
                    CloseWord();
                }
                else
                {
                    if (buf.Length > 0 && !bufStyle.Equals(st)) FlushPiece();
                    bufStyle = st;
                    buf.Append(c);
                }
            }
        }

        void Walk(IReadOnlyList<Inline> items, RunStyle st)
        {
            foreach (var inline in items)
            {
                switch (inline)
                {
                    case TextInline t: Text(t.Text, st); break;
                    case CodeInline c: Text(c.Text, st with { Code = true }); break;
                    case EmphasisInline e: Walk(e.Children, e.Strong ? st with { Bold = true } : st with { Italic = true }); break;
                    case StrikeInline s: Walk(s.Children, st with { Strike = true }); break;
                    case UnderlineInline u: Walk(u.Children, st with { Underline = true }); break;
                    case LinkInline l: Walk(l.Children, st with { LinkUrl = l.Url }); break;
                    case ImageInline img: CloseWord(); tokens.Add(new ImageTok(img.Alt, img.Src)); break;
                    case LineBreakInline b: CloseWord(); if (b.Hard) tokens.Add(new HardBreakTok()); break;
                }
            }
        }

        Walk(inlines, rootStyle);
        CloseWord();
        return tokens;
    }

    // ---- word wrap --------------------------------------------------------

    private sealed class Line
    {
        public List<(double X, Piece Piece)> Pieces { get; } = new();
        public double Width { get; set; }
        public ImageTok? Image { get; init; }
    }

    private static List<Line> Wrap(List<Tok> tokens, double avail, double size)
    {
        var lines = new List<Line>();
        var cur = new Line();

        void Flush()
        {
            lines.Add(cur);
            cur = new Line();
        }

        double PieceWidth(Piece p) => TextMeasurer.Width(p.Text, p.Style.Font, p.SizeFor(size));
        double WordWidth(IReadOnlyList<Piece> ps) => ps.Sum(PieceWidth);

        void AppendPieces(IReadOnlyList<Piece> ps)
        {
            double x = cur.Pieces.Count > 0
                ? cur.Width + TextMeasurer.SpaceWidth(cur.Pieces[^1].Piece.Style.Font, cur.Pieces[^1].Piece.SizeFor(size))
                : cur.Width;
            foreach (var p in ps)
            {
                cur.Pieces.Add((x, p));
                x += PieceWidth(p);
            }
            cur.Width = x;
        }

        void PlaceWord(IReadOnlyList<Piece> ps)
        {
            double w = WordWidth(ps);
            double sep = cur.Pieces.Count > 0
                ? TextMeasurer.SpaceWidth(cur.Pieces[^1].Piece.Style.Font, cur.Pieces[^1].Piece.SizeFor(size))
                : 0;
            if (cur.Pieces.Count > 0 && cur.Width + sep + w > avail)
                Flush();
            if (w <= avail)
            {
                AppendPieces(ps);
                return;
            }
            // Word wider than the line: hard character split.
            foreach (var p in ps)
            {
                double s = p.SizeFor(size);
                var chunk = new StringBuilder();
                double chunkX = cur.Width;
                double chunkW = 0;
                foreach (char c in p.Text)
                {
                    double cw = TextMeasurer.Width(c.ToString(), p.Style.Font, s);
                    if (chunkX + chunkW + cw > avail && (chunk.Length > 0 || cur.Pieces.Count > 0))
                    {
                        if (chunk.Length > 0)
                        {
                            cur.Pieces.Add((chunkX, new Piece(chunk.ToString(), p.Style)));
                            cur.Width = chunkX + chunkW;
                            chunk.Clear();
                        }
                        Flush();
                        chunkX = 0;
                        chunkW = 0;
                    }
                    chunk.Append(c);
                    chunkW += cw;
                }
                if (chunk.Length > 0)
                {
                    cur.Pieces.Add((chunkX, new Piece(chunk.ToString(), p.Style)));
                    cur.Width = chunkX + chunkW;
                }
            }
        }

        foreach (var tok in tokens)
        {
            switch (tok)
            {
                case ImageTok img:
                    if (cur.Pieces.Count > 0) Flush();
                    lines.Add(new Line { Image = img });
                    break;
                case HardBreakTok:
                    Flush();
                    break;
                case WordTok word:
                    PlaceWord(word.Pieces);
                    break;
            }
        }
        if (cur.Pieces.Count > 0) Flush();
        return lines;
    }

    // ---- cursor / page helpers ---------------------------------------------

    private void NewPage()
    {
        _page = new LayoutPage();
        _pages.Add(_page);
        _pageIndex = _pages.Count - 1;
        _y = _opt.MarginTop;
        _pending = 0;
    }

    private void SetPending(double pts) => _pending = Math.Max(_pending, pts);

    private void FlushPending()
    {
        if (_pending > 0)
        {
            _y += _pending;
            _pending = 0;
        }
        if (_y >= Bottom) NewPage();
    }

    private void EnsureRoom(double h)
    {
        FlushPending();
        if (_y + h > Bottom && _y > _opt.MarginTop + 0.5) NewPage();
    }

    private void Add(Fragment f, double bottom)
    {
        _page.Fragments.Add(f);
        _page.MaxYUsed = Math.Max(_page.MaxYUsed, bottom);
    }

    private static double BaselineIn(double top, double lineHeight, double size)
    {
        double ascent = TextMeasurer.Ascent(size);
        double descent = TextMeasurer.Descent(size);
        return top + (lineHeight - ascent - descent) / 2 + ascent;
    }

    // ---- line emission ------------------------------------------------------

    /// <summary>Draws one wrapped line at a fixed position (no cursor movement).</summary>
    private void EmitLineAt(Line line, double xLeft, double lineTop, double lineHeight, double size, Rgb color)
    {
        double baseline = BaselineIn(lineTop, lineHeight, size);
        foreach (var (x, piece) in line.Pieces)
        {
            double px = xLeft + x;
            double psize = piece.SizeFor(size);
            double pw = TextMeasurer.Width(piece.Text, piece.Style.Font, psize);
            if (piece.Style.Code)
                Add(new RectFragment(px - 1, lineTop + 0.5, pw + 2, lineHeight - 1, Styles.CodeBg), lineTop + lineHeight);
            var c = piece.Style.LinkUrl is not null ? Styles.LinkColor : color;
            Add(new TextFragment(px, baseline, piece.Text, piece.Style.Font, psize, c), lineTop + lineHeight);
            if (piece.Style.LinkUrl is { } url)
            {
                Add(new LineFragment(px, baseline + 1.6, px + pw, baseline + 1.6, 0.6, Styles.LinkColor), baseline + 2);
                Add(new LinkFragment(px, lineTop, pw, lineHeight, url), lineTop + lineHeight);
            }
            else if (piece.Style.Underline)
            {
                Add(new LineFragment(px, baseline + 1.6, px + pw, baseline + 1.6, 0.6, c), baseline + 2);
            }
            if (piece.Style.Strike)
            {
                double sy = baseline - psize * 0.3;
                Add(new LineFragment(px, sy, px + pw, sy, Math.Max(0.6, psize * 0.06), c), baseline);
            }
        }
    }

    /// <summary>Draws wrapped lines at the cursor, breaking pages between lines.</summary>
    private void EmitTextLines(List<Line> lines, Ctx ctx, double size, double lineHeight)
    {
        foreach (var line in lines)
        {
            if (line.Image is { } img)
            {
                EmitImage(img, ctx, size);
                continue;
            }
            EnsureRoom(lineHeight);
            EmitLineAt(line, ctx.Left, _y, lineHeight, size, ctx.Color);
            _y += lineHeight;
        }
    }

    private void EmitImage(ImageTok img, Ctx ctx, double size)
    {
        var resolved = _resolveImage(img.Src);
        if (resolved is null)
        {
            string alt = "[" + (img.Alt.Length > 0 ? img.Alt : img.Src) + "]";
            var tokens = FlattenTokens(new Inline[] { new TextInline(alt) },
                new RunStyle(Bold: false, Italic: true, Code: false, Strike: false, LinkUrl: null));
            EmitTextLines(Wrap(tokens, ctx.Width, size), ctx with { Color = Styles.ImageAltColor }, size, size * Styles.LineHeightFactor);
            return;
        }

        // 96 dpi pixels → points.
        double natW = resolved.WidthPx * 0.75;
        double natH = resolved.HeightPx * 0.75;
        double w = Math.Min(natW, ctx.Width);
        double h = natH * (w / natW);
        double maxH = Bottom - _opt.MarginTop;
        if (h > maxH)
        {
            w *= maxH / h;
            h = maxH;
        }
        EnsureRoom(h + 4);
        Add(new ImageFragment(ctx.Left, _y + 2, w, h, resolved.ResourceName), _y + h + 4);
        _y += h + 4;
    }

    // ---- blocks ---------------------------------------------------------------

    private void LayoutBlocks(IReadOnlyList<Block> blocks, Ctx ctx, bool tight)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case HeadingBlock h: LayoutHeading(h, ctx); break;
                case ParagraphBlock p: LayoutParagraph(p, ctx, tight); break;
                case CodeBlock c: LayoutCode(c, ctx); break;
                case QuoteBlock q: LayoutQuote(q, ctx); break;
                case ListBlock l: LayoutList(l, ctx); break;
                case ThematicBreakBlock: LayoutRule(ctx); break;
                case TableBlock t: LayoutTable(t, ctx); break;
            }
        }
    }

    private void LayoutHeading(HeadingBlock h, Ctx ctx)
    {
        double size = Base * Styles.HeadingScale[h.Level - 1];
        double lineH = size * Styles.HeadingLineHeightFactor;
        SetPending(size * 0.7);
        var lines = Wrap(FlattenTokens(h.Inlines, new RunStyle(Bold: true, false, false, false, null)), ctx.Width, size);
        // Keep the heading attached to at least one following body line.
        EnsureRoom(lineH + Base * Styles.LineHeightFactor);
        EmitTextLines(lines, ctx, size, lineH);
        SetPending(size * 0.4);
    }

    private void LayoutParagraph(ParagraphBlock p, Ctx ctx, bool tight)
    {
        var lines = Wrap(FlattenTokens(p.Inlines, default), ctx.Width, Base);
        EmitTextLines(lines, ctx, Base, Base * Styles.LineHeightFactor);
        SetPending(Base * (tight ? Styles.TightItemSpacing : Styles.ParagraphSpacing));
    }

    private void LayoutCode(CodeBlock code, Ctx ctx)
    {
        SetPending(Base * Styles.BlockSpacing);
        double size = Base * Styles.CodeFontScale;
        double lineH = size * Styles.CodeLineHeightFactor;
        double pad = Styles.CodeBlockPad;

        double charW = 600 * size / 1000.0;
        int maxChars = Math.Max(1, (int)((ctx.Width - 2 * pad) / charW));
        var visual = new List<string>();
        foreach (string raw in code.Text.Split('\n'))
        {
            if (raw.Length <= maxChars)
            {
                visual.Add(raw);
            }
            else
            {
                for (int i = 0; i < raw.Length; i += maxChars)
                    visual.Add(raw.Substring(i, Math.Min(maxChars, raw.Length - i)));
            }
        }
        if (visual.Count == 0) visual.Add("");

        for (int i = 0; i < visual.Count; i++)
        {
            double padTop = i == 0 ? pad : 0;
            double padBottom = i == visual.Count - 1 ? pad : 0;
            double rowH = lineH + padTop + padBottom;
            EnsureRoom(rowH);
            Add(new RectFragment(ctx.Left, _y, ctx.Width, rowH, Styles.CodeBg), _y + rowH);
            if (visual[i].Length > 0)
            {
                double baseline = BaselineIn(_y + padTop, lineH, size);
                Add(new TextFragment(ctx.Left + pad, baseline, visual[i], PdfFont.Courier, size, Rgb.Black), _y + rowH);
            }
            _y += rowH;
        }
        SetPending(Base * Styles.BlockSpacing);
    }

    private void LayoutQuote(QuoteBlock q, Ctx ctx)
    {
        SetPending(Base * Styles.BlockSpacing);
        FlushPending();
        int startPage = _pageIndex;
        double startY = _y;
        var inner = ctx with { Left = ctx.Left + Styles.QuoteBarWidth + Styles.QuoteIndent, Color = Styles.QuoteText };
        LayoutBlocks(q.Children, inner, tight: false);

        for (int p = startPage; p <= _pageIndex; p++)
        {
            double y0 = p == startPage ? startY : _opt.MarginTop;
            double y1 = p == _pageIndex ? _y : _pages[p].MaxYUsed;
            if (y1 > y0 + 0.5)
                _pages[p].Fragments.Insert(0, new RectFragment(ctx.Left, y0, Styles.QuoteBarWidth, y1 - y0, Styles.QuoteBar));
        }
        SetPending(Base * Styles.BlockSpacing);
    }

    private void LayoutList(ListBlock list, Ctx ctx)
    {
        double gutter = 18;
        if (list.Ordered)
        {
            int maxNum = list.Start + list.Items.Count - 1;
            gutter = Math.Max(gutter, TextMeasurer.Width(maxNum + ".", PdfFont.Helvetica, Base) + 8);
        }
        var inner = ctx with { Left = ctx.Left + gutter };
        double lineH = Base * Styles.LineHeightFactor;

        int number = list.Start;
        foreach (var item in list.Items)
        {
            EnsureRoom(lineH);
            string marker = list.Ordered ? number + "." : "•";
            double mw = TextMeasurer.Width(marker, PdfFont.Helvetica, Base);
            Add(new TextFragment(ctx.Left + gutter - 6 - mw, BaselineIn(_y, lineH, Base), marker, PdfFont.Helvetica, Base, ctx.Color), _y + lineH);
            if (item.Children.Count == 0)
                _y += lineH;
            else
                LayoutBlocks(item.Children, inner, tight: list.Tight);
            SetPending(Base * (list.Tight ? Styles.TightItemSpacing : Styles.LooseItemSpacing));
            number++;
        }
        SetPending(Base * Styles.ParagraphSpacing);
    }

    private void LayoutRule(Ctx ctx)
    {
        SetPending(Base * Styles.RuleSpacing);
        EnsureRoom(4);
        double y = _y + 2;
        Add(new LineFragment(ctx.Left, y, ctx.Right, y, Styles.RuleWidth, Styles.RuleColor), y + 2);
        _y += 4;
        SetPending(Base * Styles.RuleSpacing);
    }

    // ---- tables ---------------------------------------------------------------

    private void LayoutTable(TableBlock table, Ctx ctx)
    {
        SetPending(Base * Styles.TableSpacing);
        int cols = table.Alignments.Count;
        int rowCount = table.Rows.Count;
        double size = Base;
        double lineH = size * 1.35;
        double padX = Styles.TableCellPadX;
        double padY = Styles.TableCellPadY;

        var cellTokens = new List<Tok>[rowCount, cols];
        var natural = new double[cols];
        var minimal = new double[cols];
        for (int r = 0; r < rowCount; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                var style = new RunStyle(Bold: r == 0 && table.HasHeader, false, false, false, null);
                var toks = FlattenTokens(table.Rows[r][c], style);
                cellTokens[r, c] = toks;

                double lineNat = 0, natMax = 0, minW = 0;
                bool first = true;
                foreach (var tok in toks)
                {
                    if (tok is WordTok word)
                    {
                        double ww = word.Pieces.Sum(p => TextMeasurer.Width(p.Text, p.Style.Font, p.SizeFor(size)));
                        lineNat += (first ? 0 : TextMeasurer.SpaceWidth(PdfFont.Helvetica, size)) + ww;
                        minW = Math.Max(minW, ww);
                        first = false;
                    }
                    else if (tok is HardBreakTok)
                    {
                        natMax = Math.Max(natMax, lineNat);
                        lineNat = 0;
                        first = true;
                    }
                }
                natMax = Math.Max(natMax, lineNat);
                natural[c] = Math.Max(natural[c], natMax + 2 * padX);
                minimal[c] = Math.Max(minimal[c], Math.Min(minW, ctx.Width) + 2 * padX);
            }
        }

        double avail = ctx.Width;
        double natSum = natural.Sum();
        double[] widths;
        if (natSum <= avail)
        {
            widths = natural;
        }
        else
        {
            double minSum = minimal.Sum();
            if (minSum >= avail)
            {
                widths = minimal.Select(m => m * avail / minSum).ToArray();
            }
            else
            {
                double extra = avail - minSum;
                double flexSum = natSum - minSum;
                widths = new double[cols];
                for (int c = 0; c < cols; c++)
                    widths[c] = minimal[c] + (flexSum > 0 ? (natural[c] - minimal[c]) / flexSum * extra : extra / cols);
            }
        }
        double tableWidth = widths.Sum();

        List<Line>[] WrapRow(int r)
        {
            var result = new List<Line>[cols];
            for (int c = 0; c < cols; c++)
                result[c] = Wrap(cellTokens[r, c], Math.Max(4, widths[c] - 2 * padX), size);
            return result;
        }

        double RowHeight(List<Line>[] cells) =>
            Math.Max(1, cells.Max(l => l.Count)) * lineH + 2 * padY;

        void DrawRow(List<Line>[] cells, bool isHeader, bool topBorder)
        {
            double rowH = RowHeight(cells);
            double y0 = _y;
            if (isHeader)
                Add(new RectFragment(ctx.Left, y0, tableWidth, rowH, Styles.TableHeaderBg), y0 + rowH);

            double colX = ctx.Left;
            for (int c = 0; c < cols; c++)
            {
                double innerW = widths[c] - 2 * padX;
                for (int li = 0; li < cells[c].Count; li++)
                {
                    var line = cells[c][li];
                    if (line.Image is not null) continue; // images not rendered inside table cells
                    double extraX = table.Alignments[c] switch
                    {
                        TableAlignment.Right => Math.Max(0, innerW - line.Width),
                        TableAlignment.Center => Math.Max(0, (innerW - line.Width) / 2),
                        _ => 0,
                    };
                    EmitLineAt(line, colX + padX + extraX, y0 + padY + li * lineH, lineH, size, ctx.Color);
                }
                colX += widths[c];
            }

            // Borders: verticals for every column edge, horizontal below (and above the first row).
            if (topBorder)
                Add(new LineFragment(ctx.Left, y0, ctx.Left + tableWidth, y0, Styles.TableBorderWidth, Styles.TableBorder), y0);
            Add(new LineFragment(ctx.Left, y0 + rowH, ctx.Left + tableWidth, y0 + rowH, Styles.TableBorderWidth, Styles.TableBorder), y0 + rowH);
            double vx = ctx.Left;
            for (int c = 0; c <= cols; c++)
            {
                Add(new LineFragment(vx, y0, vx, y0 + rowH, Styles.TableBorderWidth, Styles.TableBorder), y0 + rowH);
                if (c < cols) vx += widths[c];
            }
            _y += rowH;
        }

        var firstCells = WrapRow(0);
        EnsureRoom(RowHeight(firstCells) + lineH); // first row plus at least one more row
        DrawRow(firstCells, isHeader: table.HasHeader, topBorder: true);

        for (int r = 1; r < rowCount; r++)
        {
            var cells = WrapRow(r);
            double rowH = RowHeight(cells);
            bool afterBreak = false;
            if (_y + rowH > Bottom && _y > _opt.MarginTop + 0.5)
            {
                NewPage();
                afterBreak = true;
                if (table.HasHeader)
                    DrawRow(firstCells, isHeader: true, topBorder: true); // repeat header after break
            }
            DrawRow(cells, isHeader: false, topBorder: afterBreak && !table.HasHeader);
        }
        SetPending(Base * Styles.TableSpacing);
    }
}
