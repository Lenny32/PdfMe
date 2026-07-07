using PdfMe.Pdf;
using Xunit;

namespace PdfMe.Tests;

public class PdfWriterTests
{
    [Fact]
    public void HelloWorld_document_is_structurally_valid()
    {
        var doc = new DocumentBuilder(595.28, 841.89, "Hello");
        var cs = new ContentStreamBuilder();
        cs.SetFillRgb(0, 0, 0);
        cs.DrawText("F1", 24, 72, 770, "Hello, PDF! (parentheses) and \\backslash\\ and éàü€");
        doc.AddPage(new DocumentBuilder.PageData { Content = cs.ToBytes() });

        byte[] pdf = doc.Build();

        MiniPdf.AssertValid(pdf);
        Assert.Equal(1, MiniPdf.PageCount(pdf));
        string ops = MiniPdf.DecompressFirstContentStream(pdf);
        Assert.Contains("Hello, PDF! \\(parentheses\\)", ops);
        Assert.Contains("/F1 24 Tf", ops);
    }

    [Fact]
    public void Empty_document_still_produces_one_valid_page()
    {
        var doc = new DocumentBuilder(612, 792, "");
        byte[] pdf = doc.Build();
        MiniPdf.AssertValid(pdf);
        Assert.Equal(1, MiniPdf.PageCount(pdf));
    }

    [Fact]
    public void Link_annotations_are_written()
    {
        var doc = new DocumentBuilder(595.28, 841.89, "");
        var page = new DocumentBuilder.PageData { Content = new ContentStreamBuilder().ToBytes() };
        page.Links.Add(new DocumentBuilder.LinkArea(10, 20, 110, 35, "https://example.com/a(b)"));
        doc.AddPage(page);

        byte[] pdf = doc.Build();

        MiniPdf.AssertValid(pdf);
        string s = System.Text.Encoding.Latin1.GetString(pdf);
        Assert.Contains("/Subtype /Link", s);
        Assert.Contains(@"/URI (https://example.com/a\(b\))", s);
    }
}
