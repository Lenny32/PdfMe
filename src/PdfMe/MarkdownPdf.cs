using PdfMe.Markdown;

namespace PdfMe;

/// <summary>Markdown → PDF converter. Pure C#, no dependencies.</summary>
public static class MarkdownPdf
{
    /// <summary>Converts a Markdown document to a complete PDF file.</summary>
    /// <param name="markdown">Markdown source (CommonMark-style subset plus GFM tables and strikethrough).</param>
    /// <param name="options">Page size, margins, font size, metadata. Defaults: A4, 2cm margins, 11pt.</param>
    /// <returns>The bytes of a valid PDF document.</returns>
    public static byte[] Convert(string markdown, PdfOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var opt = options ?? new PdfOptions();
        var blocks = BlockParser.Parse(markdown);
        return PdfPipeline.Render(blocks, opt, opt.Title);
    }
}
