using PdfMe;

// With arguments: convert one file (extension picks the converter).
// Without: convert the bundled sample.md and sample.html.
if (args.Length > 0)
{
    ConvertFile(args[0], args.Length > 1 ? args[1] : Path.ChangeExtension(Path.GetFileName(args[0]), ".pdf"));
}
else
{
    ConvertFile(Path.Combine(AppContext.BaseDirectory, "sample.md"), "sample.pdf");
    ConvertFile(Path.Combine(AppContext.BaseDirectory, "sample.html"), "sample-html.pdf");
}

static void ConvertFile(string inputPath, string outputPath)
{
    string source = File.ReadAllText(inputPath);
    var options = new PdfOptions
    {
        Title = Path.GetFileNameWithoutExtension(inputPath),
        BaseDirectory = Path.GetDirectoryName(Path.GetFullPath(inputPath)),
    };
    byte[] pdf = Path.GetExtension(inputPath).ToLowerInvariant() is ".html" or ".htm"
        ? HtmlPdf.Convert(source, options)
        : MarkdownPdf.Convert(source, options);
    File.WriteAllBytes(outputPath, pdf);
    Console.WriteLine($"Wrote {Path.GetFullPath(outputPath)} ({pdf.Length:N0} bytes)");
}
