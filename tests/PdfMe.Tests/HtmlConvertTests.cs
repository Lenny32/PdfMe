using System.Text;
using PdfMe.Html;
using PdfMe.Markdown;
using Xunit;

namespace PdfMe.Tests;

public class HtmlConvertTests
{
    private static List<Block> Blocks(string html) => HtmlConverter.Convert(html).Blocks;

    [Fact]
    public void Headings_paragraphs_and_inline_styles_map()
    {
        var blocks = Blocks("<h2>Head</h2><p>a <b>bold <i>bi</i></b> <u>under</u> <s>gone</s> <code>c()</code></p>");
        var h = Assert.IsType<HeadingBlock>(blocks[0]);
        Assert.Equal(2, h.Level);
        var p = Assert.IsType<ParagraphBlock>(blocks[1]);
        Assert.Contains(p.Inlines, i => i is EmphasisInline { Strong: true });
        Assert.Contains(p.Inlines, i => i is UnderlineInline);
        Assert.Contains(p.Inlines, i => i is StrikeInline);
        Assert.Contains(p.Inlines, i => i is CodeInline { Text: "c()" });
        var bold = (EmphasisInline)p.Inlines.First(i => i is EmphasisInline);
        Assert.Contains(bold.Children, i => i is EmphasisInline { Strong: false });
    }

    [Fact]
    public void Bare_text_and_inline_tags_become_an_implicit_paragraph()
    {
        var blocks = Blocks("just <em>some</em> text");
        var p = Assert.IsType<ParagraphBlock>(Assert.Single(blocks));
        Assert.Equal("just some text", InlineParser.PlainText(p.Inlines));
    }

    [Fact]
    public void Whitespace_collapses_but_pre_is_verbatim()
    {
        var blocks = Blocks("<p>a\n   b\t c</p><pre>  keep\n    indent</pre>");
        Assert.Equal("a b c", InlineParser.PlainText(Assert.IsType<ParagraphBlock>(blocks[0]).Inlines));
        var code = Assert.IsType<CodeBlock>(blocks[1]);
        Assert.Equal("  keep\n    indent", code.Text);
    }

    [Fact]
    public void Pre_code_language_class_is_detected()
    {
        var code = Assert.IsType<CodeBlock>(Assert.Single(
            Blocks("<pre><code class=\"language-csharp\">var x;</code></pre>")));
        Assert.Equal("csharp", code.Language);
        Assert.Equal("var x;", code.Text);
    }

    [Fact]
    public void Lists_map_with_start_and_nesting()
    {
        var blocks = Blocks("<ol start='5'><li>five</li><li>six<ul><li>deep</li></ul></li></ol>");
        var ol = Assert.IsType<ListBlock>(Assert.Single(blocks));
        Assert.True(ol.Ordered);
        Assert.Equal(5, ol.Start);
        Assert.Equal(2, ol.Items.Count);
        Assert.Contains(ol.Items[1].Children, b => b is ListBlock { Ordered: false });
    }

    [Fact]
    public void Table_with_thead_maps_header_and_alignment()
    {
        var blocks = Blocks("""
            <table>
              <thead><tr><th>L</th><th align="right">R</th></tr></thead>
              <tbody>
                <tr><td>a</td><td style="text-align: right">1</td></tr>
              </tbody>
            </table>
            """);
        var table = Assert.IsType<TableBlock>(Assert.Single(blocks));
        Assert.True(table.HasHeader);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(TableAlignment.Right, table.Alignments[1]);
    }

    [Fact]
    public void Table_without_th_has_no_header()
    {
        var blocks = Blocks("<table><tr><td>a</td><td>b</td></tr><tr><td>c</td><td>d</td></tr></table>");
        var table = Assert.IsType<TableBlock>(Assert.Single(blocks));
        Assert.False(table.HasHeader);
        Assert.Equal(2, table.Rows.Count);
    }

    [Fact]
    public void Ragged_table_rows_are_padded()
    {
        var blocks = Blocks("<table><tr><th>a</th><th>b</th><th>c</th></tr><tr><td>only</td></tr></table>");
        var table = Assert.IsType<TableBlock>(Assert.Single(blocks));
        Assert.All(table.Rows, r => Assert.Equal(3, r.Count));
    }

    [Fact]
    public void Blockquote_div_nesting_and_hr_map()
    {
        var blocks = Blocks("<blockquote><p>quoted</p></blockquote><div><p>grouped</p></div><hr>");
        Assert.IsType<QuoteBlock>(blocks[0]);
        Assert.IsType<ParagraphBlock>(blocks[1]);
        Assert.IsType<ThematicBreakBlock>(blocks[2]);
    }

    [Fact]
    public void Head_content_is_not_rendered_and_title_is_extracted()
    {
        var (blocks, title) = HtmlConverter.Convert(
            "<html><head><title>Doc Title</title><style>p{}</style></head><body><p>body text</p></body></html>");
        Assert.Equal("Doc Title", title);
        var p = Assert.IsType<ParagraphBlock>(Assert.Single(blocks));
        Assert.Equal("body text", InlineParser.PlainText(p.Inlines));
    }
}

public class HtmlPdfTests
{
    [Fact]
    public void Kitchen_sink_html_produces_valid_pdf()
    {
        string html = """
            <!DOCTYPE html>
            <html><head><title>HTML Sample</title></head>
            <body>
              <h1>Title</h1>
              <p>Some <b>bold</b>, <u>underlined</u> and <a href="https://example.com">linked</a> text.</p>
              <ul><li>one</li><li>two</li></ul>
              <table><tr><th>H</th></tr><tr><td>v</td></tr></table>
              <pre>code here</pre>
            </body></html>
            """;
        byte[] pdf = HtmlPdf.Convert(html);
        MiniPdf.AssertValid(pdf);
        string raw = Encoding.Latin1.GetString(pdf);
        Assert.Contains("/Title (HTML Sample)", raw);
        Assert.Contains("/URI (https://example.com)", raw);
        string ops = MiniPdf.DecompressFirstContentStream(pdf);
        Assert.Contains("(Title)", ops);
        Assert.Contains("(code here)", ops);
    }

    [Fact]
    public void Options_title_wins_over_document_title()
    {
        byte[] pdf = HtmlPdf.Convert("<title>Doc</title><p>x</p>", new PdfOptions { Title = "Override" });
        string raw = Encoding.Latin1.GetString(pdf);
        Assert.Contains("/Title (Override)", raw);
        Assert.DoesNotContain("/Title (Doc)", raw);
    }

    [Fact]
    public void Underline_produces_stroke_operators()
    {
        byte[] pdf = HtmlPdf.Convert("<p><u>underlined words here</u></p>");
        MiniPdf.AssertValid(pdf);
        string ops = MiniPdf.DecompressFirstContentStream(pdf);
        Assert.Contains(" l S", ops); // stroked underline path
    }

    [Fact]
    public void Malformed_html_does_not_throw()
    {
        string[] uglies =
        {
            "<p>unclosed <b>bold",
            "</div></p>text",
            "<table><td>floating cell",
            "<a href=>empty</a>",
            "<<<>>>",
            "",
        };
        foreach (string ugly in uglies)
            MiniPdf.AssertValid(HtmlPdf.Convert(ugly));
    }

    [Fact]
    public void Image_data_uri_embeds()
    {
        const string png1x1 =
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";
        byte[] pdf = HtmlPdf.Convert($"<p><img src=\"data:image/png;base64,{png1x1}\" alt=\"px\"></p>");
        MiniPdf.AssertValid(pdf);
        Assert.Contains("/Im1 Do", MiniPdf.DecompressFirstContentStream(pdf));
    }

    [Fact]
    public void Long_html_document_paginates()
    {
        var sb = new StringBuilder("<h1>Long</h1>");
        for (int i = 0; i < 150; i++)
            sb.Append($"<p>Paragraph {i} with plenty of words to take up an entire line and more.</p>");
        byte[] pdf = HtmlPdf.Convert(sb.ToString());
        MiniPdf.AssertValid(pdf);
        Assert.True(MiniPdf.PageCount(pdf) >= 3);
    }

    [Fact]
    public void Convert_throws_on_null()
    {
        Assert.Throws<ArgumentNullException>(() => HtmlPdf.Convert(null!));
    }
}
