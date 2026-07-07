namespace PdfMe.Markdown;

internal abstract record Block;

internal sealed record HeadingBlock(int Level, IReadOnlyList<Inline> Inlines) : Block;

internal sealed record ParagraphBlock(IReadOnlyList<Inline> Inlines) : Block;

internal sealed record CodeBlock(string Text, string? Language) : Block;

internal sealed record QuoteBlock(IReadOnlyList<Block> Children) : Block;

internal sealed record ListBlock(bool Ordered, int Start, bool Tight, IReadOnlyList<ListItemBlock> Items) : Block;

internal sealed record ListItemBlock(IReadOnlyList<Block> Children) : Block;

internal sealed record ThematicBreakBlock : Block;

internal enum TableAlignment { Default, Left, Center, Right }

/// <summary>When <paramref name="HasHeader"/> is true, the first row is the header row.</summary>
internal sealed record TableBlock(
    IReadOnlyList<TableAlignment> Alignments,
    IReadOnlyList<IReadOnlyList<IReadOnlyList<Inline>>> Rows,
    bool HasHeader = true) : Block;

internal abstract record Inline;

internal sealed record TextInline(string Text) : Inline;

internal sealed record EmphasisInline(bool Strong, IReadOnlyList<Inline> Children) : Inline;

internal sealed record StrikeInline(IReadOnlyList<Inline> Children) : Inline;

/// <summary>Underlined text; produced only by the HTML front-end.</summary>
internal sealed record UnderlineInline(IReadOnlyList<Inline> Children) : Inline;

internal sealed record CodeInline(string Text) : Inline;

internal sealed record LinkInline(string Url, IReadOnlyList<Inline> Children) : Inline;

internal sealed record ImageInline(string Alt, string Src) : Inline;

internal sealed record LineBreakInline(bool Hard) : Inline;
