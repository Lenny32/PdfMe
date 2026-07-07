# PdfMe Sample Document

This document exercises every construct the **PdfMe** library supports. It was
converted straight from Markdown to PDF with *zero dependencies* — pure C#.

## Inline styles

Text can be **bold**, *italic*, ***both***, ~~struck through~~, or `inline code`.
Links work too: visit [the CommonMark spec](https://spec.commonmark.org) or an
autolink like <https://example.com>. Entities: &copy; 2026 &mdash; caf&eacute;? No:
café, naïve, €42, ½ price…

Hard breaks are supported —
this line follows a backslash break.

## Lists

Unordered, with nesting:

- Alpha
- Beta
  - Beta one
  - Beta two
- Gamma

Ordered, starting at 10:

10. ten
11. eleven
12. twelve

## Quotes

> The quick brown fox jumps over the lazy dog.
> > Nested quotes work as well, with their own bar.
>
> Back to the outer level, with **bold** inside.

## Code

```csharp
// Fenced code block, monospaced, gray background
public static byte[] Convert(string markdown, PdfOptions? options = null)
{
    var blocks = BlockParser.Parse(markdown);
    return doc.Build();
}
```

## Table

| Feature | Status | Notes |
|:--------|:------:|------:|
| Headings | done | h1–h6 |
| Tables | done | alignment: left, center, right |
| Images | done | JPEG + PNG, data URIs |
| Very long cell content that needs to wrap onto multiple lines inside its column | done | wraps |

## Image

A 10×10 red pixel scaled by the 96-dpi rule (tiny, but embedded as a real XObject):

![red pixel](data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAoAAAAKCAYAAACNMs+9AAAAFUlEQVR42mP8z8AARIQB46hC+ioEAGX8E/cKr6qsAAAAAElFTkSuQmCC)

A missing image falls back to its alt text: ![this image does not exist](nope.png)

And a real image  ![this image does not exist](DuckUnicorn.jpg)

---

That horizontal rule above ends the tour. The paragraph you are reading now
exists mostly to show page flow: word wrapping is greedy, lines break at
spaces, and unbreakably-long-words-like-this-one-are-split-by-characters-when-they-exceed-the-available-line-width-entirely.
