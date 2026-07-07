namespace PdfMe.Pdf;

/// <summary>
/// JPEG embedding: the file passes into the PDF untouched (/DCTDecode);
/// only the SOF header is parsed for dimensions and color space.
/// </summary>
internal static class JpegInfo
{
    public static PdfImage? TryParse(byte[] data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8) return null;

        int p = 2;
        while (p + 9 < data.Length)
        {
            if (data[p] != 0xFF) { p++; continue; }
            byte marker = data[p + 1];
            if (marker == 0xFF) { p++; continue; }
            if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD9)) { p += 2; continue; } // standalone markers
            if (marker == 0xDA) return null; // scan data reached without SOF

            int len = (data[p + 2] << 8) | data[p + 3];
            if (marker is 0xC0 or 0xC1 or 0xC2) // baseline / extended / progressive SOF
            {
                int bits = data[p + 4];
                int height = (data[p + 5] << 8) | data[p + 6];
                int width = (data[p + 7] << 8) | data[p + 8];
                int components = data[p + 9];
                string? colorSpace = components switch
                {
                    1 => "/DeviceGray",
                    3 => "/DeviceRGB",
                    _ => null, // CMYK JPEGs (often Adobe-inverted) are not supported
                };
                if (colorSpace is null || width == 0 || height == 0) return null;
                return new PdfImage
                {
                    Width = width,
                    Height = height,
                    ColorSpace = colorSpace,
                    BitsPerComponent = bits,
                    Filter = "/DCTDecode",
                    Data = data,
                };
            }
            p += 2 + len;
        }
        return null;
    }
}
