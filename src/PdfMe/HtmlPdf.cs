using PdfMe.Html;

namespace PdfMe;

/// <summary>HTML → PDF converter. Pure C#, no dependencies.</summary>
public static class HtmlPdf
{
    /// <summary>Converts an HTML document (or fragment) to a complete PDF file.</summary>
    /// <param name="html">HTML source. Full documents and bare fragments are both accepted.</param>
    /// <param name="options">Page size, margins, font size, metadata. Defaults: A4, 2cm margins, 11pt.
    /// When <see cref="PdfOptions.Title"/> is empty, the document's &lt;title&gt; is used.</param>
    /// <returns>The bytes of a valid PDF document.</returns>
    public static byte[] Convert(string html, PdfOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(html);
        var opt = options ?? new PdfOptions();
        var (blocks, title) = HtmlConverter.Convert(html);
        string effectiveTitle = !string.IsNullOrEmpty(opt.Title) ? opt.Title
            : !string.IsNullOrWhiteSpace(title) ? title!.Trim()
            : "";
        return PdfPipeline.Render(blocks, opt, effectiveTitle);
    }
}
