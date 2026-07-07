using PdfMe.Layout;
using PdfMe.Pdf;

namespace PdfMe;

/// <summary>
/// Converts layout fragments (top-based y) into page content streams and
/// link annotations (PDF-space, bottom-based y).
/// </summary>
internal static class Renderer
{
    public static void Render(DocumentBuilder doc, IReadOnlyList<LayoutPage> pages, double pageHeight)
    {
        foreach (var page in pages)
        {
            var cs = new ContentStreamBuilder();
            var pageData = new DocumentBuilder.PageData { Content = RenderPage(cs, page, pageHeight, out var links) };
            pageData.Links.AddRange(links);
            doc.AddPage(pageData);
        }
    }

    private static byte[] RenderPage(ContentStreamBuilder cs, LayoutPage page, double pageHeight,
        out List<DocumentBuilder.LinkArea> links)
    {
        links = new List<DocumentBuilder.LinkArea>();
        foreach (var fragment in page.Fragments)
        {
            switch (fragment)
            {
                case RectFragment r:
                    cs.SetFillRgb(r.Color.R, r.Color.G, r.Color.B);
                    cs.FillRect(r.X, pageHeight - r.YTop - r.H, r.W, r.H);
                    break;
                case TextFragment t:
                    cs.SetFillRgb(t.Color.R, t.Color.G, t.Color.B);
                    cs.DrawText(StandardFonts.ResourceName(t.Font), t.Size, t.X, pageHeight - t.Baseline, t.Text);
                    break;
                case LineFragment l:
                    cs.SetStrokeRgb(l.Color.R, l.Color.G, l.Color.B);
                    cs.SetLineWidth(l.StrokeWidth);
                    cs.StrokeLine(l.X1, pageHeight - l.Y1, l.X2, pageHeight - l.Y2);
                    break;
                case ImageFragment i:
                    cs.DrawImage(i.ResourceName, i.X, pageHeight - i.YTop - i.H, i.W, i.H);
                    break;
                case LinkFragment k:
                    links.Add(new DocumentBuilder.LinkArea(
                        k.X, pageHeight - k.YTop - k.H, k.X + k.W, pageHeight - k.YTop, k.Url));
                    break;
            }
        }
        return cs.ToBytes();
    }
}
