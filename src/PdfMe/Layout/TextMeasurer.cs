using PdfMe.Pdf;

namespace PdfMe.Layout;

internal static class TextMeasurer
{
    public static double Width(string text, PdfFont font, double size)
    {
        long units = 0;
        foreach (char c in text)
            units += StandardFonts.WidthUnits(font, StandardFonts.EncodeWinAnsi(c));
        return units * size / 1000.0;
    }

    public static double SpaceWidth(PdfFont font, double size) =>
        StandardFonts.WidthUnits(font, (byte)' ') * size / 1000.0;

    public static double Ascent(double size) => StandardFonts.AscentUnits * size / 1000.0;

    public static double Descent(double size) => StandardFonts.DescentUnits * size / 1000.0;
}
