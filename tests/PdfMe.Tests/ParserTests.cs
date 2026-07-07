using PdfMe.Markdown;
using Xunit;

namespace PdfMe.Tests;

public class BlockParserTests
{
    [Fact]
    public void Atx_headings_parse_levels_and_strip_closing_hashes()
    {
        var blocks = BlockParser.Parse("# One\n### Three ##\n####### seven hashes is a paragraph");
        var h1 = Assert.IsType<HeadingBlock>(blocks[0]);
        Assert.Equal(1, h1.Level);
        Assert.Equal("One", InlineParser.PlainText(h1.Inlines));
        var h3 = Assert.IsType<HeadingBlock>(blocks[1]);
        Assert.Equal(3, h3.Level);
        Assert.Equal("Three", InlineParser.PlainText(h3.Inlines));
        Assert.IsType<ParagraphBlock>(blocks[2]);
    }

    [Fact]
    public void Fenced_code_keeps_content_verbatim_including_hashes()
    {
        var blocks = BlockParser.Parse("```csharp\n# not a heading\nvar x = 1;\n```\nafter");
        var code = Assert.IsType<CodeBlock>(blocks[0]);
        Assert.Equal("csharp", code.Language);
        Assert.Equal("# not a heading\nvar x = 1;", code.Text);
        Assert.IsType<ParagraphBlock>(blocks[1]);
    }

    [Fact]
    public void Indented_code_is_detected()
    {
        var blocks = BlockParser.Parse("para\n\n    indented code\n    line two");
        Assert.IsType<ParagraphBlock>(blocks[0]);
        var code = Assert.IsType<CodeBlock>(blocks[1]);
        Assert.Equal("indented code\nline two", code.Text);
    }

    [Fact]
    public void Thematic_break_beats_list_interpretation()
    {
        var blocks = BlockParser.Parse("- - -");
        Assert.IsType<ThematicBreakBlock>(Assert.Single(blocks));
    }

    [Fact]
    public void Blockquote_nests()
    {
        var blocks = BlockParser.Parse("> outer\n> > inner");
        var quote = Assert.IsType<QuoteBlock>(Assert.Single(blocks));
        Assert.IsType<ParagraphBlock>(quote.Children[0]);
        Assert.IsType<QuoteBlock>(quote.Children[1]);
    }

    [Fact]
    public void Nested_list_parses_with_levels()
    {
        var blocks = BlockParser.Parse("- a\n  - a1\n  - a2\n- b");
        var list = Assert.IsType<ListBlock>(Assert.Single(blocks));
        Assert.False(list.Ordered);
        Assert.Equal(2, list.Items.Count);
        var firstItem = list.Items[0];
        Assert.IsType<ParagraphBlock>(firstItem.Children[0]);
        var nested = Assert.IsType<ListBlock>(firstItem.Children[1]);
        Assert.Equal(2, nested.Items.Count);
    }

    [Fact]
    public void Ordered_list_respects_start_number()
    {
        var blocks = BlockParser.Parse("3. three\n4. four");
        var list = Assert.IsType<ListBlock>(Assert.Single(blocks));
        Assert.True(list.Ordered);
        Assert.Equal(3, list.Start);
        Assert.True(list.Tight);
    }

    [Fact]
    public void Blank_line_between_items_makes_list_loose()
    {
        var blocks = BlockParser.Parse("- a\n\n- b");
        var list = Assert.IsType<ListBlock>(Assert.Single(blocks));
        Assert.False(list.Tight);
    }

    [Fact]
    public void Table_parses_header_alignment_and_rows()
    {
        var blocks = BlockParser.Parse("| Name | Qty | Price |\n|:-----|:---:|------:|\n| Apple | 3 | 1.50 |\n| Pear | 12 | 0.80 |");
        var table = Assert.IsType<TableBlock>(Assert.Single(blocks));
        Assert.Equal(new[] { TableAlignment.Left, TableAlignment.Center, TableAlignment.Right }, table.Alignments);
        Assert.Equal(3, table.Rows.Count); // header + 2 body rows
        Assert.Equal("Name", InlineParser.PlainText(table.Rows[0][0]));
        Assert.Equal("0.80", InlineParser.PlainText(table.Rows[2][2]));
    }

    [Fact]
    public void Escaped_pipe_stays_inside_table_cell()
    {
        var blocks = BlockParser.Parse("| a | b |\n|---|---|\n| x \\| y | z |");
        var table = Assert.IsType<TableBlock>(Assert.Single(blocks));
        Assert.Equal("x | y", InlineParser.PlainText(table.Rows[1][0]));
    }

    [Fact]
    public void Paragraph_interrupted_by_heading_and_list()
    {
        var blocks = BlockParser.Parse("text\n# H\nmore\n- item");
        Assert.Equal(4, blocks.Count);
        Assert.IsType<ParagraphBlock>(blocks[0]);
        Assert.IsType<HeadingBlock>(blocks[1]);
        Assert.IsType<ParagraphBlock>(blocks[2]);
        Assert.IsType<ListBlock>(blocks[3]);
    }
}

public class InlineParserTests
{
    private static List<Inline> P(string s) => InlineParser.Parse(s);

    [Fact]
    public void Bold_and_italic_nest()
    {
        var inlines = P("**a *b* c**");
        var strong = Assert.IsType<EmphasisInline>(Assert.Single(inlines));
        Assert.True(strong.Strong);
        Assert.Equal("a ", Assert.IsType<TextInline>(strong.Children[0]).Text);
        var em = Assert.IsType<EmphasisInline>(strong.Children[1]);
        Assert.False(em.Strong);
        Assert.Equal("b", InlineParser.PlainText(em.Children));
        Assert.Equal(" c", Assert.IsType<TextInline>(strong.Children[2]).Text);
    }

    [Fact]
    public void Triple_delimiters_produce_strong_plus_em()
    {
        var inlines = P("***both***");
        // Either order (em>strong or strong>em) is spec-valid; content must survive.
        Assert.Equal("both", InlineParser.PlainText(inlines));
        var outer = Assert.IsType<EmphasisInline>(Assert.Single(inlines));
        Assert.IsType<EmphasisInline>(Assert.Single(outer.Children));
    }

    [Fact]
    public void Underscore_inside_word_is_not_emphasis()
    {
        var inlines = P("snake_case_name");
        Assert.Equal("snake_case_name", InlineParser.PlainText(inlines));
        Assert.All(inlines, i => Assert.IsType<TextInline>(i));
    }

    [Fact]
    public void Unmatched_delimiters_stay_literal()
    {
        Assert.Equal("a * b ** c", InlineParser.PlainText(P("a * b ** c")));
    }

    [Fact]
    public void Code_span_protects_delimiters()
    {
        var inlines = P("use `*args` here");
        Assert.Equal(3, inlines.Count);
        var code = Assert.IsType<CodeInline>(inlines[1]);
        Assert.Equal("*args", code.Text);
    }

    [Fact]
    public void Double_backtick_code_span_contains_single_backtick()
    {
        var inlines = P("`` a`b ``");
        var code = Assert.IsType<CodeInline>(Assert.Single(inlines));
        Assert.Equal("a`b", code.Text);
    }

    [Fact]
    public void Link_with_emphasis_inside()
    {
        var inlines = P("[click *here*](https://example.com \"title\")");
        var link = Assert.IsType<LinkInline>(Assert.Single(inlines));
        Assert.Equal("https://example.com", link.Url);
        Assert.Equal("click here", InlineParser.PlainText(link.Children));
        Assert.IsType<EmphasisInline>(link.Children[1]);
    }

    [Fact]
    public void Bracket_without_destination_is_literal()
    {
        Assert.Equal("[not a link]", InlineParser.PlainText(P("[not a link]")));
    }

    [Fact]
    public void Image_parses_alt_and_src()
    {
        var inlines = P("![alt text](img.png)");
        var img = Assert.IsType<ImageInline>(Assert.Single(inlines));
        Assert.Equal("alt text", img.Alt);
        Assert.Equal("img.png", img.Src);
    }

    [Fact]
    public void Autolink_parses()
    {
        var inlines = P("see <https://example.com/x> now");
        var link = Assert.IsType<LinkInline>(inlines[1]);
        Assert.Equal("https://example.com/x", link.Url);
    }

    [Fact]
    public void Strikethrough_requires_double_tilde()
    {
        var strike = Assert.IsType<StrikeInline>(Assert.Single(P("~~gone~~")));
        Assert.Equal("gone", InlineParser.PlainText(strike.Children));
        Assert.Equal("~single~ stays", InlineParser.PlainText(P("~single~ stays")));
    }

    [Fact]
    public void Hard_breaks_from_spaces_and_backslash()
    {
        var a = P("line one  \nline two");
        Assert.Contains(a, i => i is LineBreakInline { Hard: true });
        Assert.Equal("line one", Assert.IsType<TextInline>(a[0]).Text); // trailing spaces trimmed

        var b = P("line one\\\nline two");
        Assert.Contains(b, i => i is LineBreakInline { Hard: true });
    }

    [Fact]
    public void Soft_break_is_preserved_as_node()
    {
        var inlines = P("one\ntwo");
        Assert.Contains(inlines, i => i is LineBreakInline { Hard: false });
    }

    [Fact]
    public void Escapes_and_entities_decode()
    {
        Assert.Equal("*literal* stars", InlineParser.PlainText(P(@"\*literal\* stars")));
        Assert.Equal("a & b — ©", InlineParser.PlainText(P("a &amp; b &mdash; &copy;")));
        Assert.Equal("A", InlineParser.PlainText(P("&#65;")));
        Assert.Equal("&notarealentity;", InlineParser.PlainText(P("&notarealentity;")));
    }

    [Fact]
    public void No_links_inside_links()
    {
        var inlines = P("[a [b](inner) c](outer)");
        // Inner resolves; the outer bracket must not produce a nested link around it.
        var links = inlines.OfType<LinkInline>().ToList();
        Assert.Single(links);
        Assert.Equal("inner", links[0].Url);
    }
}
