using PdfMe.Layout;
using PdfMe.Markdown;
using PdfMe.Pdf;

namespace PdfMe;

/// <summary>Shared back half of both converters: Block AST → layout → PDF bytes.</summary>
internal static class PdfPipeline
{
    public static byte[] Render(IReadOnlyList<Block> blocks, PdfOptions opt, string title)
    {
        var doc = new DocumentBuilder(opt.PageSize.Width, opt.PageSize.Height, title);
        var imageCache = new Dictionary<string, ResolvedImage?>(StringComparer.Ordinal);
        ResolvedImage? ResolveImage(string src)
        {
            if (imageCache.TryGetValue(src, out var cached)) return cached;
            var image = ImageLoader.Load(src, opt.BaseDirectory);
            var resolved = image is null ? null : new ResolvedImage(doc.AddImage(image), image.Width, image.Height);
            imageCache[src] = resolved;
            return resolved;
        }

        var pages = new LayoutEngine(opt, ResolveImage).Run(blocks);
        Renderer.Render(doc, pages, opt.PageSize.Height);
        return doc.Build();
    }
}
