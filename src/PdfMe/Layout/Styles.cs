namespace PdfMe.Layout;

/// <summary>Visual constants. Sizes are factors of the base font size unless noted (points).</summary>
internal static class Styles
{
    public static readonly double[] HeadingScale = { 2.0, 1.5, 1.25, 1.1, 1.0, 0.9 };

    public const double LineHeightFactor = 1.45;
    public const double HeadingLineHeightFactor = 1.25;
    public const double CodeLineHeightFactor = 1.3;
    public const double CodeFontScale = 0.875;

    public static readonly Rgb LinkColor = new(0.05, 0.35, 0.75);
    public static readonly Rgb CodeBg = Rgb.Gray(0.94);
    public static readonly Rgb QuoteBar = Rgb.Gray(0.78);
    public static readonly Rgb QuoteText = Rgb.Gray(0.30);
    public static readonly Rgb RuleColor = Rgb.Gray(0.75);
    public static readonly Rgb TableBorder = Rgb.Gray(0.65);
    public static readonly Rgb TableHeaderBg = Rgb.Gray(0.92);
    public static readonly Rgb ImageAltColor = Rgb.Gray(0.45);

    // Points.
    public const double CodeBlockPad = 6;
    public const double QuoteIndent = 14;
    public const double QuoteBarWidth = 3;
    public const double TableCellPadX = 5;
    public const double TableCellPadY = 3.5;
    public const double TableBorderWidth = 0.7;
    public const double RuleWidth = 1;

    // Spacing in em of the base font size.
    public const double ParagraphSpacing = 0.7;
    public const double TightItemSpacing = 0.2;
    public const double LooseItemSpacing = 0.6;
    public const double BlockSpacing = 0.8;
    public const double TableSpacing = 0.9;
    public const double RuleSpacing = 0.9;
}
