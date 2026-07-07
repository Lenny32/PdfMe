namespace PdfMe.Pdf;

/// <summary>
/// Resolves an image source (local path or base64 data: URI) to an embeddable
/// image. Returns null for anything unsupported — the layout falls back to
/// rendering the alt text. Remote URLs are intentionally not fetched.
/// </summary>
internal static class ImageLoader
{
    public static PdfImage? Load(string src, string? baseDirectory)
    {
        try
        {
            byte[]? bytes = ReadSource(src, baseDirectory);
            if (bytes is null || bytes.Length < 8) return null;
            return JpegInfo.TryParse(bytes) ?? PngEmbedder.TryParse(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    private static byte[]? ReadSource(string src, string? baseDirectory)
    {
        if (src.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            int comma = src.IndexOf(',');
            if (comma < 0 || !src[..comma].Contains("base64", StringComparison.OrdinalIgnoreCase)) return null;
            return Convert.FromBase64String(src[(comma + 1)..].Trim());
        }
        if (src.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            src.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        string path = Uri.UnescapeDataString(src);
        if (!Path.IsPathRooted(path))
            path = Path.Combine(baseDirectory ?? Environment.CurrentDirectory, path);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }
}
