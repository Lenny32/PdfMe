namespace PdfMe;

/// <summary>Named + numeric character reference decoding, shared by the Markdown and HTML parsers.</summary>
internal static class Entities
{
    /// <summary>Decodes an entity body (without &amp; and ;), e.g. "amp", "#65", "#x1F".</summary>
    public static bool TryDecode(string entity, out string decoded)
    {
        decoded = "";
        if (entity.StartsWith('#'))
        {
            bool hex = entity.Length > 1 && (entity[1] == 'x' || entity[1] == 'X');
            string digits = hex ? entity[2..] : entity[1..];
            if (!int.TryParse(digits, hex ? System.Globalization.NumberStyles.HexNumber : System.Globalization.NumberStyles.Integer, null, out int cp))
                return false;
            if (cp <= 0 || cp > 0x10FFFF || (cp >= 0xD800 && cp <= 0xDFFF)) cp = 0xFFFD;
            decoded = char.ConvertFromUtf32(cp);
            return true;
        }
        if (Named.TryGetValue(entity, out string? value))
        {
            decoded = value;
            return true;
        }
        return false;
    }

    private static readonly Dictionary<string, string> Named = new(StringComparer.Ordinal)
    {
        ["amp"] = "&", ["lt"] = "<", ["gt"] = ">", ["quot"] = "\"", ["apos"] = "'",
        ["nbsp"] = " ", ["copy"] = "©", ["reg"] = "®", ["trade"] = "™",
        ["hellip"] = "…", ["mdash"] = "—", ["ndash"] = "–", ["bull"] = "•",
        ["middot"] = "·", ["laquo"] = "«", ["raquo"] = "»",
        ["ldquo"] = "“", ["rdquo"] = "”", ["lsquo"] = "‘", ["rsquo"] = "’",
        ["times"] = "×", ["divide"] = "÷", ["deg"] = "°", ["plusmn"] = "±",
        ["frac12"] = "½", ["frac14"] = "¼", ["frac34"] = "¾",
        ["euro"] = "€", ["pound"] = "£", ["yen"] = "¥", ["cent"] = "¢",
        ["sect"] = "§", ["para"] = "¶", ["micro"] = "µ", ["szlig"] = "ß",
        ["dagger"] = "†", ["Dagger"] = "‡", ["permil"] = "‰",
        // Latin-1 accented letters, common in HTML sources.
        ["agrave"] = "à", ["aacute"] = "á", ["acirc"] = "â", ["atilde"] = "ã", ["auml"] = "ä", ["aring"] = "å",
        ["egrave"] = "è", ["eacute"] = "é", ["ecirc"] = "ê", ["euml"] = "ë",
        ["igrave"] = "ì", ["iacute"] = "í", ["icirc"] = "î", ["iuml"] = "ï",
        ["ograve"] = "ò", ["oacute"] = "ó", ["ocirc"] = "ô", ["otilde"] = "õ", ["ouml"] = "ö",
        ["ugrave"] = "ù", ["uacute"] = "ú", ["ucirc"] = "û", ["uuml"] = "ü",
        ["ntilde"] = "ñ", ["ccedil"] = "ç", ["yacute"] = "ý", ["yuml"] = "ÿ",
        ["Agrave"] = "À", ["Aacute"] = "Á", ["Acirc"] = "Â", ["Atilde"] = "Ã", ["Auml"] = "Ä", ["Aring"] = "Å",
        ["Egrave"] = "È", ["Eacute"] = "É", ["Ecirc"] = "Ê", ["Euml"] = "Ë",
        ["Igrave"] = "Ì", ["Iacute"] = "Í", ["Icirc"] = "Î", ["Iuml"] = "Ï",
        ["Ograve"] = "Ò", ["Oacute"] = "Ó", ["Ocirc"] = "Ô", ["Otilde"] = "Õ", ["Ouml"] = "Ö",
        ["Ugrave"] = "Ù", ["Uacute"] = "Ú", ["Ucirc"] = "Û", ["Uuml"] = "Ü",
        ["Ntilde"] = "Ñ", ["Ccedil"] = "Ç",
        ["aelig"] = "æ", ["AElig"] = "Æ", ["oslash"] = "ø", ["Oslash"] = "Ø",
        ["iexcl"] = "¡", ["iquest"] = "¿", ["ordf"] = "ª", ["ordm"] = "º", ["shy"] = "­",
    };
}
