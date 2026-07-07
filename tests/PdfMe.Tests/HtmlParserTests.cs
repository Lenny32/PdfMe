using PdfMe.Html;
using Xunit;

namespace PdfMe.Tests;

public class HtmlParserTests
{
    private static HtmlElement Parse(string html) => HtmlParser.Parse(html);

    private static HtmlElement El(HtmlNode n) => Assert.IsType<HtmlElement>(n);

    [Fact]
    public void Nested_elements_and_attributes_parse()
    {
        var root = Parse("<div class=\"box\" data-x='1' hidden><p>hi</p></div>");
        var div = El(Assert.Single(root.Children));
        Assert.Equal("div", div.Tag);
        Assert.Equal("box", div.Attr("class"));
        Assert.Equal("1", div.Attr("data-x"));
        Assert.Equal("", div.Attr("hidden"));
        var p = El(Assert.Single(div.Children));
        Assert.Equal("p", p.Tag);
        Assert.Equal("hi", Assert.IsType<HtmlText>(Assert.Single(p.Children)).Text);
    }

    [Fact]
    public void Unquoted_attribute_values_parse()
    {
        var root = Parse("<img src=pic.png alt=hello>");
        var img = El(Assert.Single(root.Children));
        Assert.Equal("pic.png", img.Attr("src"));
        Assert.Equal("hello", img.Attr("alt"));
    }

    [Fact]
    public void Void_and_self_closing_elements_do_not_swallow_siblings()
    {
        var root = Parse("<br><hr/><img src='x'>after");
        Assert.Equal(4, root.Children.Count);
        Assert.Equal("br", El(root.Children[0]).Tag);
        Assert.Equal("hr", El(root.Children[1]).Tag);
        Assert.Equal("img", El(root.Children[2]).Tag);
        Assert.Equal("after", Assert.IsType<HtmlText>(root.Children[3]).Text);
    }

    [Fact]
    public void Implied_end_tags_close_li_and_p()
    {
        var root = Parse("<ul><li>one<li>two</ul><p>a<p>b");
        var ul = El(root.Children[0]);
        Assert.Equal(2, ul.Children.OfType<HtmlElement>().Count(e => e.Tag == "li"));
        var ps = root.Children.OfType<HtmlElement>().Where(e => e.Tag == "p").ToList();
        Assert.Equal(2, ps.Count);
        Assert.Equal("a", Assert.IsType<HtmlText>(Assert.Single(ps[0].Children)).Text);
    }

    [Fact]
    public void Table_cells_close_each_other()
    {
        var root = Parse("<table><tr><td>a<td>b<tr><th>c</table>");
        var table = El(root.Children[0]);
        var trs = table.Children.OfType<HtmlElement>().Where(e => e.Tag == "tr").ToList();
        Assert.Equal(2, trs.Count);
        Assert.Equal(2, trs[0].Children.OfType<HtmlElement>().Count());
    }

    [Fact]
    public void Script_and_style_content_is_dropped()
    {
        var root = Parse("<script>if (a < b) { alert('<p>'); }</script><style>p { color: red }</style>after");
        var text = root.Children.OfType<HtmlText>().Single();
        Assert.Equal("after", text.Text);
        Assert.All(root.Children.OfType<HtmlElement>(), e => Assert.Empty(e.Children));
    }

    [Fact]
    public void Comments_and_doctype_are_skipped()
    {
        var root = Parse("<!DOCTYPE html><!-- a comment with <tags> -->text");
        Assert.Equal("text", Assert.IsType<HtmlText>(Assert.Single(root.Children)).Text);
    }

    [Fact]
    public void Entities_decode_in_text_and_attributes()
    {
        var root = Parse("<a href=\"?a=1&amp;b=2\">caf&eacute; &#65;&lt;</a>");
        var a = El(Assert.Single(root.Children));
        Assert.Equal("?a=1&b=2", a.Attr("href"));
        Assert.Equal("café A<", Assert.IsType<HtmlText>(Assert.Single(a.Children)).Text);
    }

    [Fact]
    public void Stray_close_tags_and_bare_angle_brackets_are_tolerated()
    {
        var root = Parse("a </b> < 5 <p>ok</p>");
        Assert.Contains(root.Children.OfType<HtmlElement>(), e => e.Tag == "p");
        string allText = string.Concat(root.Children.OfType<HtmlText>().Select(t => t.Text));
        Assert.Contains("< 5", allText);
    }

    [Fact]
    public void Uppercase_tags_are_normalized()
    {
        var root = Parse("<DIV><P>x</P></DIV>");
        var div = El(Assert.Single(root.Children));
        Assert.Equal("div", div.Tag);
        Assert.Equal("p", El(Assert.Single(div.Children)).Tag);
    }
}
