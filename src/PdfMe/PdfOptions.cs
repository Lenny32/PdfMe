namespace PdfMe;

/// <summary>Page dimensions in PDF points (1/72 inch).</summary>
public readonly record struct PageSize(double Width, double Height)
{
    public static PageSize A4 => new(595.28, 841.89);
    public static PageSize Letter => new(612, 792);
}

/// <summary>Options controlling page geometry, typography and metadata.</summary>
public sealed class PdfOptions
{
    public PageSize PageSize { get; init; } = PageSize.A4;

    /// <summary>Margins in points. Default ~2cm.</summary>
    public double MarginTop { get; init; } = 57;
    public double MarginRight { get; init; } = 57;
    public double MarginBottom { get; init; } = 57;
    public double MarginLeft { get; init; } = 57;

    /// <summary>Body text size in points.</summary>
    public double BaseFontSize { get; init; } = 11;

    /// <summary>Document title written to PDF metadata.</summary>
    public string Title { get; init; } = "";

    /// <summary>Directory used to resolve relative image paths. Defaults to the current directory.</summary>
    public string? BaseDirectory { get; init; }

    internal double ContentWidth => PageSize.Width - MarginLeft - MarginRight;
}
