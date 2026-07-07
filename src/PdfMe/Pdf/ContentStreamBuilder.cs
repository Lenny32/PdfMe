using System.Globalization;
using System.Text;

namespace PdfMe.Pdf;

/// <summary>
/// Builds a page content stream. All coordinates are in PDF space
/// (origin bottom-left, y grows upward).
/// </summary>
internal sealed class ContentStreamBuilder
{
    private readonly StringBuilder _sb = new();

    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    public void SetFillRgb(double r, double g, double b) => Op($"{N(r)} {N(g)} {N(b)} rg");

    public void SetStrokeRgb(double r, double g, double b) => Op($"{N(r)} {N(g)} {N(b)} RG");

    public void SetLineWidth(double w) => Op($"{N(w)} w");

    public void FillRect(double x, double y, double w, double h) => Op($"{N(x)} {N(y)} {N(w)} {N(h)} re f");

    public void StrokeLine(double x1, double y1, double x2, double y2) =>
        Op($"{N(x1)} {N(y1)} m {N(x2)} {N(y2)} l S");

    /// <summary>Draws text with its baseline at (x, y). Text is encoded to WinAnsi.</summary>
    public void DrawText(string fontResource, double size, double x, double y, string text) =>
        Op($"BT /{fontResource} {N(size)} Tf {N(x)} {N(y)} Td ({EncodeAndEscape(text)}) Tj ET");

    /// <summary>Draws an image XObject scaled to w×h with bottom-left corner at (x, y).</summary>
    public void DrawImage(string imageResource, double x, double y, double w, double h) =>
        Op($"q {N(w)} 0 0 {N(h)} {N(x)} {N(y)} cm /{imageResource} Do Q");

    public byte[] ToBytes() => Encoding.Latin1.GetBytes(_sb.ToString());

    private void Op(string op) => _sb.Append(op).Append('\n');

    /// <summary>WinAnsi-encodes text and escapes it for a PDF literal string; bytes outside 32..126 use octal escapes.</summary>
    private static string EncodeAndEscape(string text)
    {
        var sb = new StringBuilder(text.Length + 8);
        foreach (char c in text)
        {
            byte b = StandardFonts.EncodeWinAnsi(c);
            if (b == '(' || b == ')' || b == '\\')
            {
                sb.Append('\\').Append((char)b);
            }
            else if (b < 32 || b > 126)
            {
                sb.Append('\\').Append(Convert.ToString(b, 8).PadLeft(3, '0'));
            }
            else
            {
                sb.Append((char)b);
            }
        }
        return sb.ToString();
    }
}
