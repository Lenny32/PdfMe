using PdfMe.Pdf;

namespace PdfMe.Layout;

internal readonly record struct Rgb(double R, double G, double B)
{
    public static Rgb Black => new(0, 0, 0);
    public static Rgb Gray(double v) => new(v, v, v);
}

/// <summary>
/// Positioned page content. Y coordinates are top-based (0 at the top edge,
/// growing downward); the renderer flips them into PDF space.
/// </summary>
internal abstract record Fragment;

/// <summary>Text positioned by its baseline.</summary>
internal sealed record TextFragment(double X, double Baseline, string Text, PdfFont Font, double Size, Rgb Color) : Fragment;

internal sealed record RectFragment(double X, double YTop, double W, double H, Rgb Color) : Fragment;

internal sealed record LineFragment(double X1, double Y1, double X2, double Y2, double StrokeWidth, Rgb Color) : Fragment;

internal sealed record ImageFragment(double X, double YTop, double W, double H, string ResourceName) : Fragment;

/// <summary>Clickable area for a link annotation.</summary>
internal sealed record LinkFragment(double X, double YTop, double W, double H, string Url) : Fragment;

internal sealed class LayoutPage
{
    public List<Fragment> Fragments { get; } = new();

    /// <summary>Bottom-most y (top-based) reached by content on this page.</summary>
    public double MaxYUsed { get; set; }
}

/// <summary>A registered image the layout can reference by resource name.</summary>
internal sealed record ResolvedImage(string ResourceName, int WidthPx, int HeightPx);
