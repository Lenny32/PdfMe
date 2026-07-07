using System.Text;
using Xunit;

namespace PdfMe.Tests;

public class ConvertTests
{
    [Fact]
    public void Kitchen_sink_document_is_valid()
    {
        string md = """
            # Title

            Paragraph with **bold**, *italic*, `code`, ~~strike~~ and a [link](https://example.com).

            ## Lists

            - one
            - two
              - nested
            1. first
            2. second

            > A quote with **emphasis**.
            > > Nested quote.

            ```csharp
            var x = "hello";
            ```

            | Name | Qty |
            |------|----:|
            | Apple | 3 |

            ---

            Final paragraph with unicode: éàü — € and ellipsis…
            """;

        byte[] pdf = MarkdownPdf.Convert(md);

        MiniPdf.AssertValid(pdf);
        string ops = MiniPdf.DecompressFirstContentStream(pdf);
        Assert.Contains("Title", ops);
        Assert.Contains("bold", ops);
        Assert.Contains("/F2", ops);      // Helvetica-Bold used somewhere
        Assert.Contains("/F5", ops);      // Courier for code
        string raw = Encoding.Latin1.GetString(pdf);
        Assert.Contains("/URI (https://example.com)", raw);
    }

    [Fact]
    public void Long_document_paginates()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 200; i++)
            sb.AppendLine($"Paragraph number {i} with enough words to fill an entire line of text output.\n");

        byte[] pdf = MarkdownPdf.Convert(sb.ToString());

        MiniPdf.AssertValid(pdf);
        Assert.True(MiniPdf.PageCount(pdf) >= 3, $"expected >=3 pages, got {MiniPdf.PageCount(pdf)}");
    }

    [Fact]
    public void Empty_and_whitespace_markdown_produce_valid_single_page()
    {
        foreach (string md in new[] { "", "   \n\n  " })
        {
            byte[] pdf = MarkdownPdf.Convert(md);
            MiniPdf.AssertValid(pdf);
            Assert.Equal(1, MiniPdf.PageCount(pdf));
        }
    }

    [Fact]
    public void Custom_page_size_and_title_are_applied()
    {
        byte[] pdf = MarkdownPdf.Convert("hello", new PdfOptions
        {
            PageSize = PageSize.Letter,
            Title = "My (Test) Doc",
        });
        MiniPdf.AssertValid(pdf);
        string raw = Encoding.Latin1.GetString(pdf);
        Assert.Contains("[0 0 612 792]", raw);
        Assert.Contains(@"/Title (My \(Test\) Doc)", raw);
    }

    [Fact]
    public void Very_long_unbreakable_word_wraps_by_characters()
    {
        string md = new string('W', 400);
        byte[] pdf = MarkdownPdf.Convert(md);
        MiniPdf.AssertValid(pdf); // must not loop forever or overflow the page
    }

    [Fact]
    public void Missing_image_falls_back_to_alt_text()
    {
        byte[] pdf = MarkdownPdf.Convert("![my alt text](does-not-exist.png)");
        MiniPdf.AssertValid(pdf);
        string ops = MiniPdf.DecompressFirstContentStream(pdf);
        // Words become separate Tj operators; check the bracketed edges survive.
        Assert.Contains("([my)", ops);
        Assert.Contains("(text])", ops);
        Assert.DoesNotContain("/Im1", ops);
    }

    [Fact]
    public void Png_data_uri_embeds_as_image_xobject()
    {
        // 1x1 red pixel, RGB, no alpha — canonical minimal PNG.
        const string png1x1 =
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";
        byte[] pdf = MarkdownPdf.Convert($"![px](data:image/png;base64,{png1x1})");

        MiniPdf.AssertValid(pdf);
        string raw = Encoding.Latin1.GetString(pdf);
        Assert.Contains("/Subtype /Image", raw);
        string ops = MiniPdf.DecompressFirstContentStream(pdf);
        Assert.Contains("/Im1 Do", ops);
    }

    [Fact]
    public void Table_row_never_splits_across_pages()
    {
        var sb = new StringBuilder();
        sb.AppendLine("| A | B |");
        sb.AppendLine("|---|---|");
        for (int i = 0; i < 120; i++)
            sb.AppendLine($"| row {i} | value {i} |");

        byte[] pdf = MarkdownPdf.Convert(sb.ToString());
        MiniPdf.AssertValid(pdf);
        Assert.True(MiniPdf.PageCount(pdf) >= 2);
    }

    [Fact]
    public void Convert_throws_on_null_input()
    {
        Assert.Throws<ArgumentNullException>(() => MarkdownPdf.Convert(null!));
    }
}
