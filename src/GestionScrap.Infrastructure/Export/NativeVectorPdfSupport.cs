using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace GestionScrap.Infrastructure.Export;

/// <summary>
/// Primitivas vectoriales PDF 1.4 multipágina compartidas (FlateDecode + WinAnsiEncoding + Wordmark PNG RGBA)
/// sin dependencias externas para generar Tickets y Reportes Ejecutivos corporativos.
/// </summary>
internal static class NativeVectorPdfAssets
{
    private static readonly Encoding WinAnsi = InitializeWinAnsiEncoding();
    public static readonly Lazy<(int Width, int Height, byte[] Rgb, byte[] Alpha)?> WordmarkRgba = new(LoadEmbeddedWordmarkPng);

    private static Encoding InitializeWinAnsiEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1252);
    }

    public static byte[] EncodeWinAnsi(string text) => WinAnsi.GetBytes(text);

    public static string FitText(string text, double sizePt, bool bold, double maxWidthPt)
    {
        string clean = NormalizeSingleLine(text);
        if (NativeVectorPdfCanvas.MeasureTextWidth(clean, sizePt, bold) <= maxWidthPt)
        {
            return clean;
        }

        const string ellipsis = "...";
        int len = clean.Length;
        while (len > 1 && NativeVectorPdfCanvas.MeasureTextWidth(clean[..len] + ellipsis, sizePt, bold) > maxWidthPt)
        {
            len--;
        }

        return clean[..Math.Max(1, len)].TrimEnd() + ellipsis;
    }

    public static List<string> WrapText(string text, double sizePt, bool bold, double maxWidthPt, int maxLines)
    {
        string clean = NormalizeSingleLine(text);
        List<string> lines = [];
        if (string.IsNullOrEmpty(clean))
        {
            lines.Add("-");
            return lines;
        }

        string[] words = clean.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        StringBuilder current = new();
        foreach (string w in words)
        {
            string candidate = current.Length == 0 ? w : $"{current} {w}";
            if (NativeVectorPdfCanvas.MeasureTextWidth(candidate, sizePt, bold) <= maxWidthPt)
            {
                if (current.Length > 0)
                {
                    current.Append(' ');
                }
                current.Append(w);
            }
            else
            {
                if (current.Length > 0)
                {
                    lines.Add(current.ToString());
                    current.Clear();
                    if (lines.Count >= maxLines)
                    {
                        break;
                    }
                }

                current.Append(w);
            }
        }

        if (lines.Count < maxLines && current.Length > 0)
        {
            lines.Add(FitText(current.ToString(), sizePt, bold, maxWidthPt));
        }

        if (lines.Count == 0)
        {
            lines.Add(FitText(clean, sizePt, bold, maxWidthPt));
        }

        return lines;
    }

    public static string NormalizeSingleLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "-";
        }

        return text.Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    private static (int Width, int Height, byte[] Rgb, byte[] Alpha)? LoadEmbeddedWordmarkPng()
    {
        using Stream? stream = typeof(NativeVectorPdfAssets).Assembly
            .GetManifestResourceStream("GestionScrap.Infrastructure.Assets.cambiaso_wordmark.png");
        if (stream is null)
        {
            return null;
        }

        return DecodePngRgba(stream);
    }

    private static (int Width, int Height, byte[] Rgb, byte[] Alpha)? DecodePngRgba(Stream pngStream)
    {
        using BinaryReader br = new(pngStream, Encoding.ASCII, leaveOpen: true);
        byte[] sig = br.ReadBytes(8);
        if (sig.Length < 8 || sig[0] != 137 || sig[1] != 80 || sig[2] != 78 || sig[3] != 71)
        {
            return null;
        }

        int width = 0;
        int height = 0;
        byte bitDepth = 0;
        byte colorType = 0;
        using MemoryStream idat = new();

        while (pngStream.Position + 8 <= pngStream.Length)
        {
            int chunkLen = ReadBigEndianInt32(br);
            string chunkType = Encoding.ASCII.GetString(br.ReadBytes(4));
            byte[] data = chunkLen > 0 ? br.ReadBytes(chunkLen) : [];
            _ = br.ReadBytes(4); // CRC

            if (chunkType == "IHDR" && data.Length >= 13)
            {
                width = (data[0] << 24) | (data[1] << 16) | (data[2] << 8) | data[3];
                height = (data[4] << 24) | (data[5] << 16) | (data[6] << 8) | data[7];
                bitDepth = data[8];
                colorType = data[9];
            }
            else if (chunkType == "IDAT")
            {
                idat.Write(data, 0, data.Length);
            }
            else if (chunkType == "IEND")
            {
                break;
            }
        }

        if (width <= 0 || height <= 0 || bitDepth != 8 || colorType is not (6 or 2))
        {
            return null;
        }

        int bpp = colorType == 6 ? 4 : 3;
        int stride = width * bpp;
        idat.Position = 0;
        byte[] rawScanlines = new byte[(stride + 1) * height];
        using (ZLibStream zlib = new(idat, CompressionMode.Decompress))
        {
            int totalRead = 0;
            while (totalRead < rawScanlines.Length)
            {
                int read = zlib.Read(rawScanlines, totalRead, rawScanlines.Length - totalRead);
                if (read <= 0)
                {
                    break;
                }

                totalRead += read;
            }

            if (totalRead < rawScanlines.Length)
            {
                return null;
            }
        }

        byte[] recon = new byte[stride * height];
        for (int y = 0; y < height; y++)
        {
            int srcOff = y * (stride + 1);
            byte filter = rawScanlines[srcOff];
            int rowOff = y * stride;
            int prevOff = (y - 1) * stride;

            for (int x = 0; x < stride; x++)
            {
                byte rawByte = rawScanlines[srcOff + 1 + x];
                byte a = x >= bpp ? recon[rowOff + x - bpp] : (byte)0;
                byte b = y > 0 ? recon[prevOff + x] : (byte)0;
                byte c = (y > 0 && x >= bpp) ? recon[prevOff + x - bpp] : (byte)0;

                byte val = filter switch
                {
                    0 => rawByte,
                    1 => unchecked((byte)(rawByte + a)),
                    2 => unchecked((byte)(rawByte + b)),
                    3 => unchecked((byte)(rawByte + ((a + b) >> 1))),
                    4 => unchecked((byte)(rawByte + PaethPredictor(a, b, c))),
                    _ => rawByte
                };
                recon[rowOff + x] = val;
            }
        }

        byte[] rgb = new byte[width * height * 3];
        byte[] alpha = new byte[width * height];
        for (int i = 0; i < width * height; i++)
        {
            int src = i * bpp;
            int dst = i * 3;
            rgb[dst] = recon[src];
            rgb[dst + 1] = recon[src + 1];
            rgb[dst + 2] = recon[src + 2];
            alpha[i] = bpp == 4 ? recon[src + 3] : (byte)255;
        }

        return (width, height, rgb, alpha);
    }

    private static byte PaethPredictor(byte a, byte b, byte c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a);
        int pb = Math.Abs(p - b);
        int pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    private static int ReadBigEndianInt32(BinaryReader br)
    {
        byte[] b = br.ReadBytes(4);
        return (b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3];
    }
}

internal sealed class NativeVectorPdfCanvas(double heightPt)
{
    private readonly double _heightPt = heightPt;
    private readonly StringBuilder _sb = new();
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private double ToY(double topY) => _heightPt - topY;
    private static string F(double v) => v.ToString("0.###", Inv);

    private static string HexRgb(string hex)
    {
        string h = hex.StartsWith('#') ? hex[1..] : hex;
        double r = Convert.ToInt32(h[..2], 16) / 255.0;
        double g = Convert.ToInt32(h.Substring(2, 2), 16) / 255.0;
        double b = Convert.ToInt32(h.Substring(4, 2), 16) / 255.0;
        return $"{F(r)} {F(g)} {F(b)}";
    }

    public void FillRect(double x, double topY, double w, double h, string hexColor)
    {
        _sb.AppendLine(string.Create(Inv, $"q {HexRgb(hexColor)} rg {F(x)} {F(ToY(topY + h))} {F(w)} {F(h)} re f Q"));
    }

    public void StrokeRect(double x, double topY, double w, double h, string hexColor, double lineWidth)
    {
        _sb.AppendLine(string.Create(Inv, $"q {HexRgb(hexColor)} RG {F(lineWidth)} w {F(x)} {F(ToY(topY + h))} {F(w)} {F(h)} re S Q"));
    }

    public void FillRoundRect(double x, double topY, double w, double h, double r, string hexColor) =>
        EmitRoundRect(x, topY, w, h, r, hexColor, isFill: true, lineWidth: 0);

    public void StrokeRoundRect(double x, double topY, double w, double h, double r, string hexColor, double lineWidth) =>
        EmitRoundRect(x, topY, w, h, r, hexColor, isFill: false, lineWidth);

    private void EmitRoundRect(double x, double topY, double w, double h, double r, string hexColor, bool isFill, double lineWidth)
    {
        double y = ToY(topY + h);
        double radius = Math.Min(r, Math.Min(w, h) / 2.0);
        double k = radius * 0.55228475;

        _sb.Append("q ");
        if (isFill)
        {
            _sb.Append(HexRgb(hexColor)).Append(" rg ");
        }
        else
        {
            _sb.Append(HexRgb(hexColor)).Append(" RG ").Append(F(lineWidth)).Append(" w ");
        }

        _sb.AppendLine(string.Create(Inv, $"{F(x + radius)} {F(y)} m"));
        _sb.AppendLine(string.Create(Inv, $"{F(x + w - radius)} {F(y)} l"));
        _sb.AppendLine(string.Create(Inv, $"{F(x + w - radius + k)} {F(y)} {F(x + w)} {F(y + radius - k)} {F(x + w)} {F(y + radius)} c"));
        _sb.AppendLine(string.Create(Inv, $"{F(x + w)} {F(y + h - radius)} l"));
        _sb.AppendLine(string.Create(Inv, $"{F(x + w)} {F(y + h - radius + k)} {F(x + w - radius + k)} {F(y + h)} {F(x + w - radius)} {F(y + h)} c"));
        _sb.AppendLine(string.Create(Inv, $"{F(x + radius)} {F(y + h)} l"));
        _sb.AppendLine(string.Create(Inv, $"{F(x + radius - k)} {F(y + h)} {F(x)} {F(y + h - radius + k)} {F(x)} {F(y + h - radius)} c"));
        _sb.AppendLine(string.Create(Inv, $"{F(x)} {F(y + radius)} l"));
        _sb.AppendLine(string.Create(Inv, $"{F(x)} {F(y + radius - k)} {F(x + radius - k)} {F(y)} {F(x + radius)} {F(y)} c"));
        _sb.AppendLine(isFill ? "f Q" : "S Q");
    }

    public void DrawLine(double x1, double topY1, double x2, double topY2, string hexColor, double lineWidth)
    {
        _sb.AppendLine(string.Create(Inv, $"q {HexRgb(hexColor)} RG {F(lineWidth)} w {F(x1)} {F(ToY(topY1))} m {F(x2)} {F(ToY(topY2))} l S Q"));
    }

    public void DrawText(string text, double x, double baselineTopY, double sizePt, bool bold, string hexColor)
    {
        string fontRef = bold ? "/F2" : "/F1";
        string escaped = ToPdfAsciiOctalLiteral(text);
        _sb.AppendLine(string.Create(Inv, $"BT {fontRef} {F(sizePt)} Tf {HexRgb(hexColor)} rg 1 0 0 1 {F(x)} {F(ToY(baselineTopY))} Tm ({escaped}) Tj ET"));
    }

    public void DrawCenteredText(string text, double boxX, double boxW, double baselineTopY, double sizePt, bool bold, string hexColor)
    {
        double textW = MeasureTextWidth(text, sizePt, bold);
        double x = boxX + Math.Max(0.0, (boxW - textW) / 2.0);
        DrawText(text, x, baselineTopY, sizePt, bold, hexColor);
    }

    public void DrawRightText(string text, double rightX, double baselineTopY, double sizePt, bool bold, string hexColor)
    {
        double textW = MeasureTextWidth(text, sizePt, bold);
        DrawText(text, rightX - textW, baselineTopY, sizePt, bold, hexColor);
    }

    public void DrawLogoWordmark(double x, double topY, double w, double h)
    {
        _sb.AppendLine(string.Create(Inv, $"q {F(w)} 0 0 {F(h)} {F(x)} {F(ToY(topY + h))} cm /Im1 Do Q"));
    }

    public static double MeasureTextWidth(string text, double sizePt, bool bold)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        double units = 0;
        foreach (char ch in text)
        {
            units += GetHelveticaUnitWidth(ch, bold);
        }

        return units * sizePt / 1000.0;
    }

    private static int GetHelveticaUnitWidth(char ch, bool bold)
    {
        if (ch is 'i' or 'l' or '.' or ',' or ':' or ';' or '|' or '!' or 'I' or '\'' or 'í' or 'Í' or '¡')
        {
            return bold ? 320 : 278;
        }

        if (ch is ' ' or '-' or '/' or '(' or ')' or '[' or ']' or 'j' or 't' or 'r' or 'f')
        {
            return bold ? 360 : 330;
        }

        if (ch is 'W' or 'M' or 'm' or 'w' or 'Q' or 'O' or 'G' or 'Ó' or '@')
        {
            return bold ? 820 : 778;
        }

        if (char.IsUpper(ch))
        {
            return bold ? 710 : 667;
        }

        if (char.IsDigit(ch))
        {
            return 556;
        }

        return bold ? 590 : 540;
    }

    private static string ToPdfAsciiOctalLiteral(string text)
    {
        string normalized = text
            .Replace('—', '-')
            .Replace('–', '-')
            .Replace('•', '-')
            .Replace('“', '"')
            .Replace('”', '"')
            .Replace('‘', '\'')
            .Replace('’', '\'')
            .Replace("→", "->");

        byte[] bytes = NativeVectorPdfAssets.EncodeWinAnsi(normalized);
        StringBuilder outSb = new(bytes.Length * 2);
        foreach (byte b in bytes)
        {
            if (b is (byte)'\\' or (byte)'(' or (byte)')')
            {
                outSb.Append('\\').Append((char)b);
            }
            else if (b is >= 32 and <= 126)
            {
                outSb.Append((char)b);
            }
            else if (b >= 128)
            {
                outSb.Append('\\').Append(Convert.ToString(b, 8).PadLeft(3, '0'));
            }
            else
            {
                outSb.Append(' ');
            }
        }

        return outSb.ToString();
    }

    public byte[] ToStreamBytes() => Encoding.ASCII.GetBytes(_sb.ToString());
}

internal static class NativeVectorPdfDocumentWriter
{
    public static byte[] BuildSinglePagePdf(
        double pageW,
        double pageH,
        byte[] contentBytes,
        (int Width, int Height, byte[] Rgb, byte[] Alpha)? wordmark) =>
        BuildMultiPagePdf(pageW, pageH, [contentBytes], wordmark);

    public static byte[] BuildMultiPagePdf(
        double pageW,
        double pageH,
        IReadOnlyList<byte[]> pageStreams,
        (int Width, int Height, byte[] Rgb, byte[] Alpha)? wordmark)
    {
        if (pageStreams.Count == 0)
        {
            throw new ArgumentException("Debe proporcionar al menos una página PDF.", nameof(pageStreams));
        }

        using MemoryStream ms = new();
        List<long> offsets = [0]; // Índice 0 es el objeto libre 0

        void WriteAscii(string s)
        {
            byte[] b = Encoding.ASCII.GetBytes(s);
            ms.Write(b, 0, b.Length);
        }

        long BeginObject(int objNum)
        {
            long pos = ms.Position;
            while (offsets.Count <= objNum)
            {
                offsets.Add(0);
            }
            offsets[objNum] = pos;
            WriteAscii($"{objNum} 0 obj\n");
            return pos;
        }

        void EndObject() => WriteAscii("\nendobj\n");

        WriteAscii("%PDF-1.4\n");
        ms.Write([0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A], 0, 6);

        bool hasLogo = wordmark is not null;
        int objCatalog = 1;
        int objPages = 2;
        int objPage1 = 3;
        int objFontReg = 4;
        int objFontBold = 5;
        int objContent1 = 6;
        int objImgRgb = hasLogo ? 7 : 0;
        int objImgMask = hasLogo ? 8 : 0;
        int nextObj = hasLogo ? 9 : 7;

        List<int> pageObjIds = [objPage1];
        List<int> contentObjIds = [objContent1];
        for (int i = 1; i < pageStreams.Count; i++)
        {
            pageObjIds.Add(nextObj++);
            contentObjIds.Add(nextObj++);
        }

        string xObjectRes = hasLogo ? $"/XObject << /Im1 {objImgRgb} 0 R >> " : string.Empty;

        BeginObject(objCatalog);
        WriteAscii($"<< /Type /Catalog /Pages {objPages} 0 R >>");
        EndObject();

        BeginObject(objPages);
        string kids = string.Join(" ", pageObjIds.Select(id => $"{id} 0 R"));
        WriteAscii($"<< /Type /Pages /Kids [ {kids} ] /Count {pageObjIds.Count} >>");
        EndObject();

        BeginObject(objPage1);
        WriteAscii(string.Create(
            CultureInfo.InvariantCulture,
            $"<< /Type /Page /Parent {objPages} 0 R /MediaBox [0 0 {pageW:0.##} {pageH:0.##}] /Resources << /Font << /F1 {objFontReg} 0 R /F2 {objFontBold} 0 R >> {xObjectRes}>> /Contents {objContent1} 0 R >>"));
        EndObject();

        BeginObject(objFontReg);
        WriteAscii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        EndObject();

        BeginObject(objFontBold);
        WriteAscii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
        EndObject();

        byte[] compContent1 = CompressZlib(pageStreams[0]);
        BeginObject(objContent1);
        WriteAscii($"<< /Length {compContent1.Length} /Filter /FlateDecode >>\nstream\n");
        ms.Write(compContent1, 0, compContent1.Length);
        WriteAscii("\nendstream");
        EndObject();

        if (wordmark is { } wm)
        {
            byte[] compRgb = CompressZlib(wm.Rgb);
            byte[] compAlpha = CompressZlib(wm.Alpha);

            BeginObject(objImgRgb);
            WriteAscii($"<< /Type /XObject /Subtype /Image /Width {wm.Width} /Height {wm.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /SMask {objImgMask} 0 R /Filter /FlateDecode /Length {compRgb.Length} >>\nstream\n");
            ms.Write(compRgb, 0, compRgb.Length);
            WriteAscii("\nendstream");
            EndObject();

            BeginObject(objImgMask);
            WriteAscii($"<< /Type /XObject /Subtype /Image /Width {wm.Width} /Height {wm.Height} /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /FlateDecode /Length {compAlpha.Length} >>\nstream\n");
            ms.Write(compAlpha, 0, compAlpha.Length);
            WriteAscii("\nendstream");
            EndObject();
        }

        for (int i = 1; i < pageStreams.Count; i++)
        {
            int pageId = pageObjIds[i];
            int contentId = contentObjIds[i];
            byte[] compressedContent = CompressZlib(pageStreams[i]);

            BeginObject(pageId);
            WriteAscii(string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Type /Page /Parent {objPages} 0 R /MediaBox [0 0 {pageW:0.##} {pageH:0.##}] /Resources << /Font << /F1 {objFontReg} 0 R /F2 {objFontBold} 0 R >> {xObjectRes}>> /Contents {contentId} 0 R >>"));
            EndObject();

            BeginObject(contentId);
            WriteAscii($"<< /Length {compressedContent.Length} /Filter /FlateDecode >>\nstream\n");
            ms.Write(compressedContent, 0, compressedContent.Length);
            WriteAscii("\nendstream");
            EndObject();
        }

        long xrefStart = ms.Position;
        WriteAscii($"xref\n0 {offsets.Count}\n0000000000 65535 f \r\n");
        for (int i = 1; i < offsets.Count; i++)
        {
            WriteAscii($"{offsets[i]:D10} 00000 n \r\n");
        }

        WriteAscii($"trailer\n<< /Size {offsets.Count} /Root {objCatalog} 0 R >>\nstartxref\n{xrefStart}\n%%EOF\n");
        return ms.ToArray();
    }

    private static byte[] CompressZlib(byte[] raw)
    {
        using MemoryStream ms = new();
        using (ZLibStream zlib = new(ms, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw, 0, raw.Length);
        }

        return ms.ToArray();
    }
}
