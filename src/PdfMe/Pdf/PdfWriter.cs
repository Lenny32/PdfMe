using System.IO.Compression;
using System.Text;

namespace PdfMe.Pdf;

/// <summary>
/// Low-level PDF byte assembler: object numbering, byte offsets, xref table, trailer.
/// Bodies are written in PDF syntax by the caller; this class only guarantees a
/// structurally valid file (offsets, lengths, xref) around them.
/// </summary>
internal sealed class PdfWriter
{
    private readonly MemoryStream _ms = new();
    private readonly List<long> _offsets = new();

    public PdfWriter()
    {
        WriteRaw("%PDF-1.7\n");
        // Binary marker comment so transfer tools treat the file as binary.
        _ms.Write(new byte[] { (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n' });
    }

    /// <summary>Allocates the next object number without writing it yet.</summary>
    public int Reserve()
    {
        _offsets.Add(-1);
        return _offsets.Count;
    }

    public void WriteObject(int num, string body)
    {
        _offsets[num - 1] = _ms.Length;
        WriteRaw($"{num} 0 obj\n{body}\nendobj\n");
    }

    /// <summary>Writes a stream object; <paramref name="extraDictEntries"/> are appended after /Length (and /Filter when compressed).</summary>
    public void WriteStreamObject(int num, string extraDictEntries, byte[] data, bool compress = true)
    {
        byte[] payload = data;
        string filter = "";
        if (compress)
        {
            payload = FlateEncode(data);
            filter = " /Filter /FlateDecode";
        }
        _offsets[num - 1] = _ms.Length;
        WriteRaw($"{num} 0 obj\n<< /Length {payload.Length}{filter}{extraDictEntries} >>\nstream\n");
        _ms.Write(payload);
        WriteRaw("\nendstream\nendobj\n");
    }

    public byte[] Finish(int rootNum, int? infoNum)
    {
        for (int i = 0; i < _offsets.Count; i++)
            if (_offsets[i] < 0)
                throw new InvalidOperationException($"PDF object {i + 1} was reserved but never written.");

        long xrefPos = _ms.Length;
        var sb = new StringBuilder();
        sb.Append("xref\n0 ").Append(_offsets.Count + 1).Append('\n');
        sb.Append("0000000000 65535 f \n"); // exactly 20 bytes per xref entry
        foreach (long off in _offsets)
            sb.Append(off.ToString("D10")).Append(" 00000 n \n");
        sb.Append("trailer\n<< /Size ").Append(_offsets.Count + 1)
          .Append(" /Root ").Append(rootNum).Append(" 0 R");
        if (infoNum is int info)
            sb.Append(" /Info ").Append(info).Append(" 0 R");
        sb.Append(" >>\nstartxref\n").Append(xrefPos).Append("\n%%EOF");
        WriteRaw(sb.ToString());
        return _ms.ToArray();
    }

    /// <summary>zlib-wrapped deflate, as required by /FlateDecode.</summary>
    public static byte[] FlateEncode(byte[] data)
    {
        var outMs = new MemoryStream();
        using (var z = new ZLibStream(outMs, CompressionLevel.Optimal, leaveOpen: true))
            z.Write(data);
        return outMs.ToArray();
    }

    /// <summary>Escapes a string for a PDF literal string; non-Latin1 chars become '?'.</summary>
    public static string EscapeString(string s)
    {
        var sb = new StringBuilder(s.Length + 8);
        foreach (char c in s)
        {
            char ch = c > 255 ? '?' : c;
            switch (ch)
            {
                case '(': sb.Append("\\("); break;
                case ')': sb.Append("\\)"); break;
                case '\\': sb.Append("\\\\"); break;
                case '\r': sb.Append("\\r"); break;
                case '\n': sb.Append("\\n"); break;
                default: sb.Append(ch); break;
            }
        }
        return sb.ToString();
    }

    private void WriteRaw(string s) => _ms.Write(Encoding.Latin1.GetBytes(s));
}
