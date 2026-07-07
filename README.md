# PdfMe

Markdown → PDF and HTML → PDF in pure C#. **Zero dependencies** — no NuGet
packages, no native libraries, no external tools. Targets .NET 10 (LTS).

```csharp
using PdfMe;

byte[] pdf = MarkdownPdf.Convert("# Hello\nSome **bold** text.");
File.WriteAllBytes("hello.pdf", pdf);

byte[] pdf2 = HtmlPdf.Convert("<h1>Hello</h1><p>Some <b>bold</b> text.</p>");
File.WriteAllBytes("hello2.pdf", pdf2);
```

With options:

```csharp
byte[] pdf = MarkdownPdf.Convert(markdown, new PdfOptions
{
    PageSize = PageSize.Letter,   // default A4; custom sizes via new PageSize(w, h) in points
    BaseFontSize = 11,
    MarginTop = 57, MarginRight = 57, MarginBottom = 57, MarginLeft = 57,
    Title = "My Document",        // PDF metadata
    BaseDirectory = "docs/",      // resolves relative image paths
});
```

## Supported Markdown

CommonMark-style subset plus GFM extensions:

- **Blocks**: ATX headings (`#`–`######`), paragraphs, fenced (```` ``` ````) and
  indented code blocks, nested blockquotes, nested ordered/unordered lists
  (tight and loose), thematic breaks, GFM pipe tables with column alignment.
- **Inlines**: `**bold**`, `*italic*`, `` `code` ``, `~~strikethrough~~`,
  `[links](url)` (rendered blue/underlined and clickable via link annotations),
  autolinks `<https://…>`, images `![alt](src)`, hard breaks, backslash
  escapes, HTML entities (common named + numeric).
- **Images**: JPEG (gray/RGB) and PNG (gray, RGB, palette, and 8-bit
  alpha via SMask; interlaced PNG unsupported). Sources: local file paths and
  `base64` data URIs. Remote URLs are not fetched. Unresolvable images fall
  back to their alt text.

Layout: automatic pagination, headings kept with the following line, table
rows never split across pages (the header row repeats after a break), long
words split by characters, quote bars redrawn on every page a quote spans.

## Supported HTML

`HtmlPdf.Convert` maps an HTML tag subset onto the same layout engine:

- **Blocks**: `h1`–`h6`, `p`, `br`, `hr`, `ul`/`ol` (`start`)/`li`,
  `blockquote`, `pre` (+`code class="language-…"`),
  `table`/`thead`/`tbody`/`tfoot`/`tr`/`th`/`td` (header styling + repeat only
  when a `th` row or `thead` exists; `align` attr and `style="text-align:…"`
  set column alignment), grouping tags (`div`, `section`, `article`, …).
- **Inlines**: `b`/`strong`, `i`/`em`, `u`/`ins` (underline), `s`/`del`/`strike`,
  `code`/`tt`/`kbd`/`samp`, `a href` (clickable), `img`, `span`-style passthroughs.
- `<!DOCTYPE>`, comments, `<head>`, `<script>`, `<style>` are skipped;
  `<title>` becomes the PDF title when `PdfOptions.Title` is empty. Entities
  decode in text and attributes. Whitespace collapses except inside `<pre>`.
- Malformed HTML is tolerated: void elements, implied end tags
  (`<li>`, `<p>`, table cells), unclosed tags, and stray close tags all parse.
- **No CSS engine**: `style` attributes and `<style>` blocks are ignored
  (except table `text-align`). No floats, no absolute positioning, no forms.

## Known limitations

- Text uses the PDF standard-14 fonts (Helvetica + Courier) with WinAnsi
  encoding — **Latin-1 text only**; CJK and emoji render as `?`. Full Unicode
  would require TTF embedding.
- No setext headings, reference-style links, footnotes, task lists, raw HTML,
  or lazy continuation lines.

## Project layout

- `src/PdfMe` — the library (`MarkdownPdf.Convert` and `HtmlPdf.Convert` are the public entry points).
  - `Markdown/` — block + inline (delimiter-stack) parsers producing the shared AST.
  - `Html/` — forgiving HTML parser + converter onto the same AST.
  - `Layout/` — text measurement (AFM widths), word wrap, pagination.
  - `Pdf/` — object/xref writer, content streams, fonts, JPEG/PNG embedding.
- `tests/PdfMe.Tests` — xUnit suite incl. a minimal structural PDF validator.
- `samples/PdfMe.Demo` — `dotnet run --project samples/PdfMe.Demo` writes
  `sample.pdf` (Markdown) and `sample-html.pdf` (HTML); pass a `.md`/`.html`
  file path to convert your own.
