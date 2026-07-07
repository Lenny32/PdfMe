namespace PdfMe.Pdf;

/// <summary>
/// A decoded/embeddable image: pre-encoded stream data plus the dictionary
/// entries that describe it. <see cref="SMask"/> optionally carries an 8-bit
/// gray alpha channel.
/// </summary>
internal sealed class PdfImage
{
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required string ColorSpace { get; init; } // e.g. "/DeviceRGB" or "[/Indexed /DeviceRGB 255 <...>]"
    public required int BitsPerComponent { get; init; }
    public required string Filter { get; init; } // "/DCTDecode" or "/FlateDecode"
    public string? DecodeParms { get; init; }
    public required byte[] Data { get; init; }
    public PdfImage? SMask { get; init; }
}
