using System.Globalization;
using System.Text;

namespace PdfMe.Pdf;

/// <summary>
/// Assembles pages, shared resources (fonts, images), link annotations and
/// metadata into the final PDF byte array.
/// </summary>
internal sealed class DocumentBuilder
{
    internal sealed class PageData
    {
        public required byte[] Content { get; init; }
        public List<LinkArea> Links { get; } = new();
    }

    /// <summary>Link rectangle in PDF coordinates (LLx, LLy, URx, URy).</summary>
    internal readonly record struct LinkArea(double X1, double Y1, double X2, double Y2, string Url);

    private readonly List<PageData> _pages = new();
    private readonly List<PdfImage> _images = new();
    private readonly double _pageWidth;
    private readonly double _pageHeight;
    private readonly string _title;

    public DocumentBuilder(double pageWidth, double pageHeight, string title)
    {
        _pageWidth = pageWidth;
        _pageHeight = pageHeight;
        _title = title;
    }

    public void AddPage(PageData page) => _pages.Add(page);

    /// <summary>Registers an image and returns its resource name (/Im1, /Im2, ...).</summary>
    public string AddImage(PdfImage image)
    {
        _images.Add(image);
        return "Im" + _images.Count;
    }

    public byte[] Build()
    {
        if (_pages.Count == 0)
            AddPage(new PageData { Content = Array.Empty<byte>() });

        var w = new PdfWriter();

        int catalogNum = w.Reserve();
        int pagesNum = w.Reserve();
        int resourcesNum = w.Reserve();

        var fontNums = new int[StandardFonts.FontCount];
        for (int i = 0; i < fontNums.Length; i++)
            fontNums[i] = w.Reserve();

        var imageNums = new int[_images.Count];
        var smaskNums = new int?[_images.Count];
        for (int i = 0; i < _images.Count; i++)
        {
            imageNums[i] = w.Reserve();
            if (_images[i].SMask is not null)
                smaskNums[i] = w.Reserve();
        }

        var pageNums = new int[_pages.Count];
        var contentNums = new int[_pages.Count];
        var annotNums = new int[_pages.Count][];
        for (int i = 0; i < _pages.Count; i++)
        {
            pageNums[i] = w.Reserve();
            contentNums[i] = w.Reserve();
            annotNums[i] = new int[_pages[i].Links.Count];
            for (int j = 0; j < annotNums[i].Length; j++)
                annotNums[i][j] = w.Reserve();
        }

        int infoNum = w.Reserve();

        w.WriteObject(catalogNum, $"<< /Type /Catalog /Pages {pagesNum} 0 R >>");

        var kids = string.Join(" ", pageNums.Select(n => $"{n} 0 R"));
        w.WriteObject(pagesNum, $"<< /Type /Pages /Kids [{kids}] /Count {_pages.Count} >>");

        var res = new StringBuilder("<< /Font <<");
        for (int i = 0; i < fontNums.Length; i++)
            res.Append($" /{StandardFonts.ResourceName((PdfFont)i)} {fontNums[i]} 0 R");
        res.Append(" >>");
        if (_images.Count > 0)
        {
            res.Append(" /XObject <<");
            for (int i = 0; i < _images.Count; i++)
                res.Append($" /Im{i + 1} {imageNums[i]} 0 R");
            res.Append(" >>");
        }
        res.Append(" >>");
        w.WriteObject(resourcesNum, res.ToString());

        for (int i = 0; i < fontNums.Length; i++)
            w.WriteObject(fontNums[i],
                $"<< /Type /Font /Subtype /Type1 /BaseFont /{StandardFonts.BaseNames[i]} /Encoding /WinAnsiEncoding >>");

        for (int i = 0; i < _images.Count; i++)
        {
            var img = _images[i];
            if (img.SMask is { } smask)
                WriteImageObject(w, smaskNums[i]!.Value, smask, smaskOf: null);
            WriteImageObject(w, imageNums[i], img, smaskOf: smaskNums[i]);
        }

        string mediaBox = FormattableString.Invariant($"[0 0 {_pageWidth:0.###} {_pageHeight:0.###}]");
        for (int i = 0; i < _pages.Count; i++)
        {
            var page = _pages[i];
            var sb = new StringBuilder();
            sb.Append($"<< /Type /Page /Parent {pagesNum} 0 R /MediaBox {mediaBox} ");
            sb.Append($"/Resources {resourcesNum} 0 R /Contents {contentNums[i]} 0 R");
            if (annotNums[i].Length > 0)
                sb.Append($" /Annots [{string.Join(" ", annotNums[i].Select(n => $"{n} 0 R"))}]");
            sb.Append(" >>");
            w.WriteObject(pageNums[i], sb.ToString());

            w.WriteStreamObject(contentNums[i], "", page.Content);

            for (int j = 0; j < page.Links.Count; j++)
            {
                var link = page.Links[j];
                string rect = FormattableString.Invariant(
                    $"[{link.X1:0.###} {link.Y1:0.###} {link.X2:0.###} {link.Y2:0.###}]");
                w.WriteObject(annotNums[i][j],
                    $"<< /Type /Annot /Subtype /Link /Rect {rect} /Border [0 0 0] " +
                    $"/A << /Type /Action /S /URI /URI ({PdfWriter.EscapeString(link.Url)}) >> >>");
            }
        }

        string creationDate = DateTime.Now.ToString("'D:'yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var info = new StringBuilder("<< /Producer (PdfMe)");
        if (!string.IsNullOrEmpty(_title))
            info.Append($" /Title ({PdfWriter.EscapeString(_title)})");
        info.Append($" /CreationDate ({creationDate}) >>");
        w.WriteObject(infoNum, info.ToString());

        return w.Finish(catalogNum, infoNum);
    }

    private static void WriteImageObject(PdfWriter w, int num, PdfImage img, int? smaskOf)
    {
        var dict = new StringBuilder();
        dict.Append($" /Type /XObject /Subtype /Image /Width {img.Width} /Height {img.Height}");
        dict.Append($" /ColorSpace {img.ColorSpace} /BitsPerComponent {img.BitsPerComponent}");
        if (img.DecodeParms is not null)
            dict.Append($" /DecodeParms {img.DecodeParms}");
        if (smaskOf is int sm)
            dict.Append($" /SMask {sm} 0 R");
        // Data is already encoded (DCT or Flate); declare the filter directly.
        dict.Append($" /Filter {img.Filter}");
        w.WriteStreamObject(num, dict.ToString(), img.Data, compress: false);
    }
}
