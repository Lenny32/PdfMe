namespace PdfMe.Pdf;

internal enum PdfFont
{
    Helvetica = 0,
    HelveticaBold = 1,
    HelveticaOblique = 2,
    HelveticaBoldOblique = 3,
    Courier = 4,
    CourierBold = 5,
    CourierOblique = 6,
    CourierBoldOblique = 7,
}

/// <summary>
/// Metrics and encoding for the PDF standard-14 fonts used by this library.
/// Width tables are the Adobe AFM values (glyph-space units, 1000 per em),
/// indexed by WinAnsi code 32..255.
/// </summary>
internal static class StandardFonts
{
    public static readonly string[] BaseNames =
    {
        "Helvetica", "Helvetica-Bold", "Helvetica-Oblique", "Helvetica-BoldOblique",
        "Courier", "Courier-Bold", "Courier-Oblique", "Courier-BoldOblique",
    };

    public const int FontCount = 8;

    // Vertical metrics (per 1000 units). Helvetica: ascender 718, descender -207.
    public const double AscentUnits = 718;
    public const double DescentUnits = 207;

    public static string ResourceName(PdfFont f) => "F" + ((int)f + 1);

    public static PdfFont Select(bool mono, bool bold, bool italic) =>
        (PdfFont)((mono ? 4 : 0) + (bold ? 1 : 0) + (italic ? 2 : 0));

    /// <summary>Glyph width in 1000-per-em units for a WinAnsi byte code.</summary>
    public static int WidthUnits(PdfFont font, byte code)
    {
        if (code < 32) return 0;
        return font switch
        {
            PdfFont.Helvetica or PdfFont.HelveticaOblique => HelveticaWidths[code - 32],
            PdfFont.HelveticaBold or PdfFont.HelveticaBoldOblique => HelveticaBoldWidths[code - 32],
            _ => 600, // Courier family is fixed-pitch
        };
    }

    /// <summary>Maps a Unicode char to its WinAnsi byte; unmappable chars become '?'.</summary>
    public static byte EncodeWinAnsi(char c)
    {
        if (c >= 32 && c <= 126) return (byte)c;
        if (c >= 160 && c <= 255) return (byte)c;
        return c switch
        {
            '€' => 128, // €
            '‚' => 130, // ‚
            'ƒ' => 131, // ƒ
            '„' => 132, // „
            '…' => 133, // …
            '†' => 134, // †
            '‡' => 135, // ‡
            'ˆ' => 136, // ˆ
            '‰' => 137, // ‰
            'Š' => 138, // Š
            '‹' => 139, // ‹
            'Œ' => 140, // Œ
            'Ž' => 142, // Ž
            '‘' => 145, // '
            '’' => 146, // '
            '“' => 147, // "
            '”' => 148, // "
            '•' => 149, // •
            '–' => 150, // –
            '—' => 151, // —
            '˜' => 152, // ˜
            '™' => 153, // ™
            'š' => 154, // š
            '›' => 155, // ›
            'œ' => 156, // œ
            'ž' => 158, // ž
            'Ÿ' => 159, // Ÿ
            _ => (byte)'?',
        };
    }

    // Codes 32..255. Unassigned WinAnsi slots hold 556 (never emitted by EncodeWinAnsi).
    private static readonly short[] HelveticaWidths =
    {
        // 32..47:  space ! " # $ % & ' ( ) * + , - . /
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
        // 48..63:  0-9 : ; < = > ?
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
        // 64..79:  @ A-O
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
        // 80..95:  P-Z [ \ ] ^ _
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
        // 96..111: ` a-o
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
        // 112..127: p-z { | } ~ DEL
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584, 556,
        // 128..143: € _ ‚ ƒ „ … † ‡ ˆ ‰ Š ‹ Œ _ Ž _
        556, 556, 222, 556, 333, 1000, 556, 556, 333, 1000, 667, 333, 1000, 556, 611, 556,
        // 144..159: _ ' ' " " • – — ˜ ™ š › œ _ ž Ÿ
        556, 222, 222, 333, 333, 350, 556, 1000, 333, 1000, 500, 333, 944, 556, 500, 667,
        // 160..175: nbsp ¡ ¢ £ ¤ ¥ ¦ § ¨ © ª « ¬ shy ® ¯
        278, 333, 556, 556, 556, 556, 260, 556, 333, 737, 370, 556, 584, 333, 737, 333,
        // 176..191: ° ± ² ³ ´ µ ¶ · ¸ ¹ º » ¼ ½ ¾ ¿
        400, 584, 333, 333, 333, 556, 537, 278, 333, 333, 365, 556, 834, 834, 834, 611,
        // 192..207: À Á Â Ã Ä Å Æ Ç È É Ê Ë Ì Í Î Ï
        667, 667, 667, 667, 667, 667, 1000, 722, 667, 667, 667, 667, 278, 278, 278, 278,
        // 208..223: Ð Ñ Ò Ó Ô Õ Ö × Ø Ù Ú Û Ü Ý Þ ß
        722, 722, 778, 778, 778, 778, 778, 584, 778, 722, 722, 722, 722, 667, 667, 611,
        // 224..239: à á â ã ä å æ ç è é ê ë ì í î ï
        556, 556, 556, 556, 556, 556, 889, 500, 556, 556, 556, 556, 278, 278, 278, 278,
        // 240..255: ð ñ ò ó ô õ ö ÷ ø ù ú û ü ý þ ÿ
        556, 556, 556, 556, 556, 556, 556, 584, 611, 556, 556, 556, 556, 500, 556, 500,
    };

    private static readonly short[] HelveticaBoldWidths =
    {
        // 32..47
        278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278,
        // 48..63
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 333, 333, 584, 584, 584, 611,
        // 64..79
        975, 722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778,
        // 80..95
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 333, 278, 333, 584, 556,
        // 96..111
        333, 556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889, 611, 611,
        // 112..127
        611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500, 389, 280, 389, 584, 556,
        // 128..143
        556, 556, 278, 556, 500, 1000, 556, 556, 333, 1000, 667, 333, 1000, 556, 611, 556,
        // 144..159
        556, 278, 278, 500, 500, 350, 556, 1000, 333, 1000, 556, 333, 944, 556, 500, 667,
        // 160..175
        278, 333, 556, 556, 556, 556, 280, 556, 333, 737, 370, 556, 584, 333, 737, 333,
        // 176..191
        400, 584, 333, 333, 333, 611, 556, 278, 333, 333, 365, 556, 834, 834, 834, 611,
        // 192..207
        722, 722, 722, 722, 722, 722, 1000, 722, 667, 667, 667, 667, 278, 278, 278, 278,
        // 208..223
        722, 722, 778, 778, 778, 778, 778, 584, 778, 722, 722, 722, 722, 667, 667, 611,
        // 224..239
        556, 556, 556, 556, 556, 556, 889, 556, 556, 556, 556, 556, 278, 278, 278, 278,
        // 240..255
        611, 611, 611, 611, 611, 611, 611, 584, 611, 611, 611, 611, 611, 556, 611, 556,
    };
}
