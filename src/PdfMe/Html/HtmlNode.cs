namespace PdfMe.Html;

internal abstract class HtmlNode;

internal sealed class HtmlText : HtmlNode
{
    public required string Text { get; init; }
}

internal sealed class HtmlElement : HtmlNode
{
    /// <summary>Lowercase tag name; the synthetic document root uses "#root".</summary>
    public required string Tag { get; init; }

    public Dictionary<string, string> Attributes { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<HtmlNode> Children { get; } = new();

    public string? Attr(string name) => Attributes.TryGetValue(name, out var v) ? v : null;
}
