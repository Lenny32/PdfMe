using System.Text;
using PdfMe.Layout;
using PdfMe.Markdown;
using Xunit;

namespace PdfMe.Tests;

public class LayoutTests
{
    private static IReadOnlyList<LayoutPage> Lay(string md, PdfOptions? opt = null)
    {
        opt ??= new PdfOptions();
        return new LayoutEngine(opt, _ => null).Run(BlockParser.Parse(md));
    }

    [Fact]
    public void Fragments_stay_within_page_margins()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Big heading that wraps because it is long enough to need two lines of text");
        for (int i = 0; i < 40; i++)
        {
            sb.AppendLine($"Paragraph {i} with `code`, **bold** and [a link](https://x.example/{i}).\n");
            if (i % 7 == 0) sb.AppendLine("> a quote block\n> spanning lines\n");
            if (i % 11 == 0) sb.AppendLine("```\ncode block line\nanother\n```\n");
        }
        sb.AppendLine("| a | b |\n|---|---|");
        for (int i = 0; i < 60; i++) sb.AppendLine($"| left {i} | right {i} |");

        var opt = new PdfOptions();
        double left = opt.MarginLeft, right = opt.PageSize.Width - opt.MarginRight;
        double top = opt.MarginTop, bottom = opt.PageSize.Height - opt.MarginBottom;
        const double eps = 2.5; // inline-code bg bleeds 1pt; borders half a stroke

        var pages = Lay(sb.ToString(), opt);
        Assert.True(pages.Count >= 3);
        foreach (var page in pages)
        {
            foreach (var f in page.Fragments)
            {
                switch (f)
                {
                    case TextFragment t:
                        Assert.InRange(t.X, left - eps, right + eps);
                        Assert.InRange(t.Baseline, top - eps, bottom + eps);
                        break;
                    case RectFragment r:
                        Assert.InRange(r.X, left - eps, right + eps);
                        Assert.InRange(r.YTop, top - eps, bottom + eps);
                        Assert.InRange(r.YTop + r.H, top - eps, bottom + eps);
                        break;
                    case LineFragment l:
                        Assert.InRange(Math.Max(l.Y1, l.Y2), top - eps, bottom + eps);
                        break;
                }
            }
        }
    }

    [Fact]
    public void Heading_is_not_orphaned_at_page_bottom()
    {
        // Fill most of a page, then a heading + paragraph: the heading must not
        // be the last fragment on its page.
        var sb = new StringBuilder();
        for (int i = 0; i < 33; i++) sb.AppendLine($"Filler paragraph {i}.\n");
        sb.AppendLine("## Section heading");
        sb.AppendLine("Body line following the heading.");

        var pages = Lay(sb.ToString());
        foreach (var page in pages)
        {
            var texts = page.Fragments.OfType<TextFragment>().ToList();
            if (texts.Count == 0) continue;
            // If a heading-sized text is on this page, some fragment must follow below it.
            var headings = texts.Where(t => t.Size > new PdfOptions().BaseFontSize * 1.4).ToList();
            foreach (var h in headings)
            {
                bool hasContentBelow = texts.Any(t => t.Baseline > h.Baseline + 1);
                Assert.True(hasContentBelow, "heading stranded at page bottom");
            }
        }
    }

    [Fact]
    public void Tight_and_loose_lists_space_differently()
    {
        var tight = Lay("- a\n- b\n- c");
        var loose = Lay("- a\n\n- b\n\n- c");
        double TightSpan(IReadOnlyList<LayoutPage> p)
        {
            var ys = p[0].Fragments.OfType<TextFragment>().Select(t => t.Baseline).ToList();
            return ys.Max() - ys.Min();
        }
        Assert.True(TightSpan(loose) > TightSpan(tight), "loose list should occupy more vertical space");
    }

    [Fact]
    public void Quote_bar_present_on_every_page_a_long_quote_spans()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 120; i++) sb.AppendLine($"> quoted line {i} with plenty of words to make it wrap sometimes");
        var pages = Lay(sb.ToString());
        Assert.True(pages.Count >= 2);
        foreach (var page in pages)
        {
            bool hasBar = page.Fragments.OfType<RectFragment>().Any(r => r.W < 5 && r.H > 20);
            Assert.True(hasBar, "missing quote bar on a spanned page");
        }
    }
}
