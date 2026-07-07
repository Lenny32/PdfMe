using System.IO.Compression;

namespace PdfMe.Pdf;

/// <summary>
/// PNG embedding. Non-interlaced gray/RGB/palette images pass their IDAT
/// zlib stream straight through as /FlateDecode with a PNG predictor.
/// Images with an alpha channel (color types 4 and 6, 8-bit) are decoded,
/// split into color + /SMask planes and re-compressed.
/// </summary>
internal static class PngEmbedder
{
    private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

    public static PdfImage? TryParse(byte[] data)
    {
        if (data.Length < 33 || !data.AsSpan(0, 8).SequenceEqual(Signature)) return null;

        int width = 0, height = 0, bitDepth = 0, colorType = 0, interlace = 0;
        byte[]? palette = null;
        using var idat = new MemoryStream();

        int p = 8;
        while (p + 8 <= data.Length)
        {
            int len = ReadBE32(data, p);
            string type = System.Text.Encoding.ASCII.GetString(data, p + 4, 4);
            int body = p + 8;
            if (len < 0 || body + len > data.Length) return null;

            switch (type)
            {
                case "IHDR":
                    width = ReadBE32(data, body);
                    height = ReadBE32(data, body + 4);
                    bitDepth = data[body + 8];
                    colorType = data[body + 9];
                    interlace = data[body + 12];
                    break;
                case "PLTE":
                    palette = data[body..(body + len)];
                    break;
                case "IDAT":
                    idat.Write(data, body, len);
                    break;
                case "IEND":
                    p = data.Length;
                    continue;
            }
            p = body + len + 4; // skip CRC
        }

        if (width <= 0 || height <= 0 || idat.Length == 0) return null;
        if (interlace != 0) return null; // Adam7 interlacing unsupported

        byte[] idatBytes = idat.ToArray();
        return colorType switch
        {
            0 => Passthrough(idatBytes, width, height, bitDepth, "/DeviceGray", 1),
            2 => Passthrough(idatBytes, width, height, bitDepth, "/DeviceRGB", 3),
            3 when palette is { Length: > 0 } =>
                Passthrough(idatBytes, width, height, bitDepth,
                    $"[/Indexed /DeviceRGB {palette.Length / 3 - 1} <{Convert.ToHexString(palette)}>]", 1),
            4 when bitDepth == 8 => DecodeWithAlpha(idatBytes, width, height, gray: true),
            6 when bitDepth == 8 => DecodeWithAlpha(idatBytes, width, height, gray: false),
            _ => null,
        };
    }

    private static PdfImage Passthrough(byte[] idat, int width, int height, int bitDepth, string colorSpace, int colors) =>
        new()
        {
            Width = width,
            Height = height,
            ColorSpace = colorSpace,
            BitsPerComponent = bitDepth,
            Filter = "/FlateDecode",
            DecodeParms = $"<< /Predictor 15 /Colors {colors} /BitsPerComponent {bitDepth} /Columns {width} >>",
            Data = idat,
        };

    private static PdfImage? DecodeWithAlpha(byte[] idat, int width, int height, bool gray)
    {
        byte[] raw;
        try
        {
            raw = Inflate(idat);
        }
        catch (InvalidDataException)
        {
            return null;
        }

        int bpp = gray ? 2 : 4;
        int stride = width * bpp;
        if (raw.Length < (stride + 1) * height) return null;

        byte[] pixels = Unfilter(raw, width, height, bpp);

        int colorChannels = gray ? 1 : 3;
        var color = new byte[width * height * colorChannels];
        var alpha = new byte[width * height];
        for (int i = 0; i < width * height; i++)
        {
            for (int ch = 0; ch < colorChannels; ch++)
                color[i * colorChannels + ch] = pixels[i * bpp + ch];
            alpha[i] = pixels[i * bpp + colorChannels];
        }

        return new PdfImage
        {
            Width = width,
            Height = height,
            ColorSpace = gray ? "/DeviceGray" : "/DeviceRGB",
            BitsPerComponent = 8,
            Filter = "/FlateDecode",
            Data = PdfWriter.FlateEncode(color),
            SMask = new PdfImage
            {
                Width = width,
                Height = height,
                ColorSpace = "/DeviceGray",
                BitsPerComponent = 8,
                Filter = "/FlateDecode",
                Data = PdfWriter.FlateEncode(alpha),
            },
        };
    }

    private static byte[] Unfilter(byte[] raw, int width, int height, int bpp)
    {
        int stride = width * bpp;
        var output = new byte[stride * height];
        int ip = 0;
        for (int y = 0; y < height; y++)
        {
            byte filter = raw[ip++];
            for (int x = 0; x < stride; x++)
            {
                byte v = raw[ip++];
                int a = x >= bpp ? output[y * stride + x - bpp] : 0;
                int b = y > 0 ? output[(y - 1) * stride + x] : 0;
                int c = x >= bpp && y > 0 ? output[(y - 1) * stride + x - bpp] : 0;
                int recon = filter switch
                {
                    1 => v + a,
                    2 => v + b,
                    3 => v + (a + b) / 2,
                    4 => v + Paeth(a, b, c),
                    _ => v,
                };
                output[y * stride + x] = (byte)recon;
            }
        }
        return output;
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    private static byte[] Inflate(byte[] src)
    {
        using var input = new MemoryStream(src);
        using var z = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        z.CopyTo(output);
        return output.ToArray();
    }

    private static int ReadBE32(byte[] d, int p) =>
        (d[p] << 24) | (d[p + 1] << 16) | (d[p + 2] << 8) | d[p + 3];
}
