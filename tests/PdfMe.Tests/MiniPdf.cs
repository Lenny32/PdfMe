using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace PdfMe.Tests;

/// <summary>
/// Minimal structural PDF validator: header, xref offsets, trailer root,
/// and Flate stream integrity. Latin1 gives a 1:1 byte↔char mapping, so
/// string indices below are also byte offsets.
/// </summary>
internal static class MiniPdf
{
    public static void AssertValid(byte[] pdf)
    {
        string s = Encoding.Latin1.GetString(pdf);

        Assert.StartsWith("%PDF-1.", s);
        Assert.EndsWith("%%EOF", s.TrimEnd('\n', '\r', ' '));

        int sx = s.LastIndexOf("startxref", StringComparison.Ordinal);
        Assert.True(sx > 0, "startxref keyword missing");
        long xrefPos = long.Parse(s[(sx + 9)..].TrimStart().Split('\n')[0].Trim());
        Assert.Equal("xref", s.Substring((int)xrefPos, 4));

        int p = (int)xrefPos + 5; // past "xref\n"
        int eol = s.IndexOf('\n', p);
        var header = s[p..eol].Split(' ');
        Assert.Equal(0, int.Parse(header[0]));
        int count = int.Parse(header[1]);
        p = eol + 1;

        var objects = new List<(int Num, long Offset)>();
        for (int i = 0; i < count; i++)
        {
            string entry = s.Substring(p, 20);
            long off = long.Parse(entry[..10]);
            char type = entry[17];
            if (i == 0)
            {
                Assert.Equal('f', type);
            }
            else
            {
                Assert.Equal('n', type);
                Assert.True(off > 0 && off < pdf.Length, $"object {i} offset out of range");
                objects.Add((i, off));
            }
            p += 20;
        }

        foreach (var (num, off) in objects)
            Assert.StartsWith($"{num} 0 obj", s[(int)off..]);

        int tr = s.IndexOf("trailer", (int)xrefPos, StringComparison.Ordinal);
        Assert.True(tr > 0, "trailer keyword missing");
        var rootMatch = Regex.Match(s[tr..], @"/Root (\d+) 0 R");
        Assert.True(rootMatch.Success, "/Root missing from trailer");
        int rootNum = int.Parse(rootMatch.Groups[1].Value);
        Assert.Contains("/Catalog", ObjectSlice(s, objects, rootNum));

        foreach (var (num, off) in objects)
        {
            string obj = ObjectSlice(s, objects, num);
            if (!obj.Contains("/FlateDecode") || !obj.Contains("stream"))
                continue;
            var lenMatch = Regex.Match(obj, @"/Length (\d+)");
            Assert.True(lenMatch.Success, $"object {num}: stream without /Length");
            int len = int.Parse(lenMatch.Groups[1].Value);
            int dataStart = (int)off + obj.IndexOf("stream\n", StringComparison.Ordinal) + 7;
            using var input = new MemoryStream(pdf, dataStart, len);
            using var z = new ZLibStream(input, CompressionMode.Decompress);
            using var sink = new MemoryStream();
            z.CopyTo(sink); // throws on corrupt zlib data
        }
    }

    /// <summary>Extracts text of one page's decompressed content stream operators (for assertions).</summary>
    public static string DecompressFirstContentStream(byte[] pdf)
    {
        string s = Encoding.Latin1.GetString(pdf);
        var m = Regex.Match(s, @"/Contents (\d+) 0 R");
        Assert.True(m.Success, "no /Contents reference found");
        int num = int.Parse(m.Groups[1].Value);
        var objStart = Regex.Match(s, $@"(?m)^{num} 0 obj");
        Assert.True(objStart.Success);
        string obj = s[objStart.Index..s.IndexOf("endobj", objStart.Index, StringComparison.Ordinal)];
        int len = int.Parse(Regex.Match(obj, @"/Length (\d+)").Groups[1].Value);
        int dataStart = objStart.Index + obj.IndexOf("stream\n", StringComparison.Ordinal) + 7;
        using var input = new MemoryStream(pdf, dataStart, len);
        using var z = new ZLibStream(input, CompressionMode.Decompress);
        using var sink = new MemoryStream();
        z.CopyTo(sink);
        return Encoding.Latin1.GetString(sink.ToArray());
    }

    public static int PageCount(byte[] pdf)
    {
        string s = Encoding.Latin1.GetString(pdf);
        var m = Regex.Match(s, @"/Type /Pages /Kids \[[^\]]*\] /Count (\d+)");
        Assert.True(m.Success, "Pages node not found");
        return int.Parse(m.Groups[1].Value);
    }

    private static string ObjectSlice(string s, List<(int Num, long Offset)> objects, int num)
    {
        long off = objects.First(o => o.Num == num).Offset;
        int end = s.IndexOf("endobj", (int)off, StringComparison.Ordinal);
        return s[(int)off..end];
    }
}
