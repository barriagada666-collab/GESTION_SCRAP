using System.Globalization;
using System.IO.Compression;
using System.Text;
using GestionScrap.Domain;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Interfaces;

namespace GestionScrap.Infrastructure.Export;

/// <summary>
/// Generador nativo .pdf (PDF 1.4 vectorial + FlateDecode + WinAnsiEncoding) con cero dependencias externas
/// para emitir tickets estandarizados de pesaje comercial con logotipo Cambiaso embebido.
/// </summary>
public sealed class PdfTicketExportService : IPdfTicketExportService
{
    private const double PageWidth = 595.28;   // A4 Portrait (pt)
    private const double PageHeight = 841.89;
    private const double Margin = 28.0;
    private const double ContentWidth = PageWidth - (Margin * 2.0); // 539.28 pt

    private static readonly CultureInfo EsCl = CultureInfo.GetCultureInfo("es-CL");
    private static readonly Encoding WinAnsi = InitializeWinAnsiEncoding();
    private static readonly Lazy<(int Width, int Height, byte[] Rgb, byte[] Alpha)?> WordmarkRgba = new(LoadEmbeddedWordmarkPng);

    public byte[] GenerateTicketPdfBytes(TicketPesajePdfModel ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        PdfCanvas canvas = new(PageHeight);
        RenderTicketLayout(canvas, ticket);
        return NativeVectorPdfWriter.BuildSinglePagePdf(
            PageWidth,
            PageHeight,
            canvas.ToStreamBytes(),
            WordmarkRgba.Value);
    }

    public string ExportTicketPdf(string filePath, TicketPesajePdfModel ticket)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(ticket);

        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        byte[] pdfBytes = GenerateTicketPdfBytes(ticket);
        File.WriteAllBytes(filePath, pdfBytes);
        return filePath;
    }

    private static void RenderTicketLayout(PdfCanvas g, TicketPesajePdfModel t)
    {
        const string petrolDark = "#0B3C5D";
        const string headerDark = "#0B253A";
        const string goldAccent = "#C9A46E";
        const string cyanAccent = "#0891B2";
        const string emeraldAccent = "#10B981";
        const string emeraldDark = "#064E3B";
        const string amberAccent = "#D97706";
        const string amberDark = "#78350F";
        const string redAccent = "#EF4444";
        const string redDark = "#7F1D1D";
        const string slateBorder = "#CBD5E1";
        const string cardLight = "#F8FAFC";
        const string headerSubStrip = "#F1F5F9";
        const string textDark = "#0F172A";
        const string textMuted = "#475569";

        // 1. Cabecera Corporativa Dark Petrol + Logo Cambiaso + RUT fijo 91.438.000-6
        const double hdrY = 28.0;
        const double hdrH = 78.0;
        g.FillRoundRect(Margin, hdrY, ContentWidth, hdrH, 4.0, petrolDark);
        g.FillRect(Margin, hdrY + hdrH - 3.0, ContentWidth, 3.0, goldAccent);

        string headerSubLine = NormalizePlantaHeaderWithRut(t.PlantaEncabezado);
        g.DrawText("TICKET DE PESAJE COMERCIAL", Margin + 18.0, hdrY + 26.0, 16.0, bold: true, "#FFFFFF");
        g.DrawText(t.EmpresaNombre, Margin + 18.0, hdrY + 46.0, 10.5, bold: true, goldAccent);
        g.DrawText(FitText(headerSubLine, 8.5, false, ContentWidth - 140.0), Margin + 18.0, hdrY + 62.0, 8.5, bold: false, "#CBD5E1");

        if (WordmarkRgba.Value is { } wm)
        {
            double targetH = 44.0;
            double targetW = targetH * wm.Width / Math.Max(1.0, wm.Height);
            g.DrawLogoWordmark(Margin + ContentWidth - targetW - 14.0, hdrY + 14.0, targetW, targetH);
        }

        // 2. Banda de Folio y Badge Tipo / Estado
        const double stripY = 120.0;
        const double stripH = 44.0;
        g.FillRoundRect(Margin, stripY, ContentWidth, stripH, 4.0, headerSubStrip);
        g.StrokeRoundRect(Margin, stripY, ContentWidth, stripH, 4.0, slateBorder, 0.8);

        g.DrawText($"N° Folio: {t.FolioTexto}", Margin + 16.0, stripY + 27.5, 15.0, bold: true, petrolDark);

        string badgeBg = t.EsAnulado ? redDark : t.EsPendienteSegunda ? amberDark : emeraldDark;
        string badgeStroke = t.EsAnulado ? redAccent : t.EsPendienteSegunda ? amberAccent : emeraldAccent;
        string badgeLabel = t.EsAnulado
            ? $"ANULADO · {t.TipoPesajeTitulo}"
            : t.EsPendienteSegunda
                ? $"PENDIENTE 2ª · {t.TipoPesajeTitulo}"
                : $"Tipo de Pesaje: {t.TipoPesajeTitulo}";
        badgeLabel = FitText(badgeLabel, 9.0, bold: true, maxWidthPt: 256.0);
        double badgeTextW = PdfCanvas.MeasureTextWidth(badgeLabel, 9.0, bold: true);
        double badgeW = Math.Clamp(badgeTextW + 24.0, 155.0, 272.0);
        double badgeX = Margin + ContentWidth - badgeW - 14.0;
        g.FillRoundRect(badgeX, stripY + 9.0, badgeW, 26.0, 3.0, badgeBg);
        g.StrokeRoundRect(badgeX, stripY + 9.0, badgeW, 26.0, 3.0, badgeStroke, 1.1);
        g.DrawCenteredText(badgeLabel, badgeX, badgeW, stripY + 25.0, 9.0, bold: true, "#FFFFFF");

        TicketDisplayOptions opt = t.EffectiveDisplayOptions;
        double curY = 176.0;

        // 3. Tabla de Datos Comerciales y Logísticos (sin Transportista; Fardos y Guía lado a lado)
        List<(string Kind, string Label, string Value, bool Bold)> detailRows = [];
        if (opt.MostrarPatenteAcoplado)
        {
            string patVal = opt.MostrarBascula ? $"{t.PatenteAcoplado}    ·    Báscula: {t.BasculaTexto}" : t.PatenteAcoplado;
            detailRows.Add(("STD", "PATENTE / ACOPLADO:", patVal, true));
        }
        if (opt.MostrarCliente) detailRows.Add(("STD", "CLIENTE / PROVEEDOR:", t.ClienteTexto, false));
        if (opt.MostrarProducto) detailRows.Add(("STD", "PRODUCTO / MATERIAL:", t.ProductoTexto, true));
        if (opt.MostrarFardos || opt.MostrarGuia) detailRows.Add(("SPLIT_FG", string.Empty, string.Empty, true));
        if (opt.MostrarRuta) detailRows.Add(("STD", "RUTA / DESTINO:", t.OrigenDestinoTexto, false));
        if (opt.MostrarChofer) detailRows.Add(("STD", "CHOFER:", t.ChoferTexto, false));
        if (opt.MostrarEstadoReferencia) detailRows.Add(("STD", "ESTADO / ORDEN ERP:", $"{t.EstadoTexto}    ·    Referencia: {t.OrdenErpTexto}", false));

        if (detailRows.Count > 0)
        {
            const double rowH = 31.0;
            double tblH = detailRows.Count * rowH + 14.0;
            g.StrokeRoundRect(Margin, curY, ContentWidth, tblH, 4.0, "#0E608A", 1.0);

            double labelColW = 162.0;
            double valueMaxW = ContentWidth - labelColW - 28.0;

            for (int i = 0; i < detailRows.Count; i++)
            {
                double ry = curY + 7.0 + (i * rowH);
                if (i % 2 == 1)
                {
                    g.FillRect(Margin + 1.0, ry, ContentWidth - 2.0, rowH, cardLight);
                }

                if (i > 0)
                {
                    g.DrawLine(Margin + 8.0, ry, Margin + ContentWidth - 8.0, ry, "#E2E8F0", 0.5);
                }

                if (detailRows[i].Kind == "SPLIT_FG")
                {
                    double midX = Margin + (ContentWidth / 2.0);
                    g.DrawLine(midX, ry + 4.0, midX, ry + rowH - 4.0, slateBorder, 0.8);

                    if (opt.MostrarFardos)
                    {
                        g.DrawText("CANTIDAD DE FARDOS:", Margin + 14.0, ry + 19.5, 8.5, bold: true, textMuted);
                        g.DrawText(FitText(t.CantidadFardosTexto, 10.0, true, (ContentWidth / 2.0) - 160.0), Margin + 150.0, ry + 19.5, 10.0, bold: true, textDark);
                    }

                    if (opt.MostrarGuia)
                    {
                        g.DrawText("GUÍA DE DESPACHO:", midX + 14.0, ry + 19.5, 8.5, bold: true, textMuted);
                        g.DrawText(FitText(t.GuiaDespachoTexto, 10.0, true, (ContentWidth / 2.0) - 150.0), midX + 140.0, ry + 19.5, 10.0, bold: true, textDark);
                    }
                }
                else
                {
                    g.DrawText(detailRows[i].Label, Margin + 14.0, ry + 19.5, 8.6, bold: true, textMuted);
                    g.DrawText(FitText(detailRows[i].Value, 9.4, detailRows[i].Bold, valueMaxW), Margin + 14.0 + labelColW, ry + 19.5, 9.4, bold: detailRows[i].Bold, textDark);
                }
            }

            curY += tblH + 12.0;
        }

        // 4. Bloque de Pesos EN COLUMNA (bordes ajustados dinámicamente al texto/números con marco corporativo Cambiaso, textos/cifras en negro)
        if (opt.MostrarPesosColumna)
        {
            const double topPad = 5.0;
            const double brutoRowH = 35.0;
            const double taraRowH = 35.0;
            const double netoRowH = 54.0;
            const double heroH = topPad + brutoRowH + taraRowH + netoRowH + 2.0;

            string unitLower = t.UnidadMedida.Equals("TON", StringComparison.OrdinalIgnoreCase) ? "ton" : "kg";
            string brutoLabel = t.EsPendienteSegunda ? "1ª MEDICIÓN" : "PESO BRUTO";
            string taraLabel = "PESO TARA";
            string netoLabel = t.EsAnulado ? "NETO (ANULADO)" : "PESO NETO";

            string brutoVal = t.EsPendienteSegunda && t.PrimeraMedicionKg.HasValue
                ? $"{t.PrimeraMedicionKg.Value.ToString("N0", EsCl)} {unitLower}"
                : $"{t.PesoBrutoKg.ToString("N0", EsCl)} {unitLower}";
            string taraVal = t.EsPendienteSegunda ? "Pendiente" : $"{t.PesoTaraKg.ToString("N0", EsCl)} {unitLower}";
            string netoVal = t.EsPendienteSegunda ? "Pendiente 2ª" : $"{t.PesoNetoKg.ToString("N0", EsCl)} {unitLower}";

            double taraFontPt = t.EsPendienteSegunda ? 15.0 : 17.5;
            double netoFontPt = t.EsPendienteSegunda ? 18.0 : 24.5;

            double maxLblW = Math.Max(
                PdfCanvas.MeasureTextWidth(brutoLabel, 10.8, bold: true),
                Math.Max(
                    PdfCanvas.MeasureTextWidth(taraLabel, 10.8, bold: true),
                    PdfCanvas.MeasureTextWidth(netoLabel, 12.5, bold: true)));
            double maxValW = Math.Max(
                PdfCanvas.MeasureTextWidth(brutoVal, 17.5, bold: true),
                Math.Max(
                    PdfCanvas.MeasureTextWidth(taraVal, taraFontPt, bold: true),
                    PdfCanvas.MeasureTextWidth(netoVal, netoFontPt, bold: true)));

            const double pairGap = 16.0;
            const double innerPadX = 16.0;
            const double outerInsetX = 6.0;
            double pairW = Math.Ceiling(maxLblW) + pairGap + Math.Ceiling(maxValW);
            double boxW = Math.Clamp(pairW + (innerPadX + outerInsetX) * 2.0, 214.0, ContentWidth);
            double boxX = Margin + (ContentWidth - boxW) / 2.0;
            double spanOffset = (boxW - pairW) / 2.0;
            double lblX = boxX + spanOffset;
            double valRightX = lblX + pairW;

            g.FillRoundRect(boxX, curY, boxW, heroH, 6.0, "#FFFFFF");
            g.StrokeRoundRect(boxX, curY, boxW, heroH, 6.0, petrolDark, 1.5);
            g.DrawLine(boxX + 8.0, curY + 2.5, boxX + boxW - 8.0, curY + 2.5, goldAccent, 1.3);

            double yBruto = curY + topPad;
            g.DrawText(brutoLabel, lblX, yBruto + 22.0, 10.8, bold: true, "#000000");
            g.DrawRightText(brutoVal, valRightX, yBruto + 23.5, 17.5, bold: true, "#000000");
            g.DrawLine(boxX + 12.0, yBruto + brutoRowH, boxX + boxW - 12.0, yBruto + brutoRowH, slateBorder, 0.85);

            double yTara = yBruto + brutoRowH;
            g.DrawText(taraLabel, lblX, yTara + 22.0, 10.8, bold: true, "#000000");
            g.DrawRightText(taraVal, valRightX, yTara + 23.5, taraFontPt, bold: true, "#000000");

            double yNeto = yTara + taraRowH;
            g.DrawLine(boxX + 2.0, yNeto, boxX + boxW - 2.0, yNeto, petrolDark, 1.2);
            g.StrokeRoundRect(boxX + 5.0, yNeto + 4.0, boxW - 10.0, netoRowH - 6.0, 4.0, petrolDark, 1.4);
            g.StrokeRoundRect(boxX + 7.0, yNeto + 6.0, boxW - 14.0, netoRowH - 10.0, 3.0, goldAccent, 0.9);

            g.DrawText(netoLabel, lblX, yNeto + 31.5, 12.5, bold: true, "#000000");
            g.DrawRightText(netoVal, valRightX, yNeto + 35.0, netoFontPt, bold: true, "#000000");

            curY += heroH + 12.0;
        }

        // 5. Bloque Tiempos de Planta, Operadores y Observaciones (adaptativo según checkboxes)
        bool showTiming = opt.MostrarEntradaSalida || opt.MostrarOperadores;
        bool showObs = opt.MostrarObservaciones;
        if (showTiming || showObs)
        {
            double timingH = showTiming ? (opt.MostrarEntradaSalida && opt.MostrarOperadores ? 74.0 : 54.0) : 0.0;
            double obsH = showObs ? 74.0 : 0.0;
            double boxH = timingH + obsH + 12.0;

            g.FillRoundRect(Margin, curY, ContentWidth, boxH, 4.0, cardLight);
            g.StrokeRoundRect(Margin, curY, ContentWidth, boxH, 4.0, "#0E608A", 1.0);

            if (showTiming)
            {
                double halfW = ContentWidth / 2.0;
                double splitX = Margin + halfW;
                g.DrawLine(splitX, curY + 12.0, splitX, curY + timingH - 6.0, slateBorder, 0.7);

                g.DrawText("ENTRADA A PLANTA", Margin + 16.0, curY + 24.0, 9.2, bold: true, cyanAccent);
                double rowLineY = curY + 42.0;
                if (opt.MostrarEntradaSalida)
                {
                    g.DrawText($"Fecha / Hora :  {t.EntradaFechaHora}", Margin + 16.0, rowLineY, 8.9, bold: false, textDark);
                    rowLineY += 17.0;
                }
                if (opt.MostrarOperadores)
                {
                    g.DrawText(FitText($"Operador       :  {t.OperadorEntrada}", 8.9, false, halfW - 28.0), Margin + 16.0, rowLineY, 8.9, bold: false, textDark);
                }

                g.DrawText("SALIDA DE PLANTA", splitX + 16.0, curY + 24.0, 9.2, bold: true, cyanAccent);
                double rowLineOutY = curY + 42.0;
                if (opt.MostrarEntradaSalida)
                {
                    g.DrawText($"Fecha / Hora :  {t.SalidaFechaHora}", splitX + 16.0, rowLineOutY, 8.9, bold: false, textDark);
                    rowLineOutY += 17.0;
                }
                if (opt.MostrarOperadores)
                {
                    g.DrawText(FitText($"Operador       :  {t.OperadorSalida}", 8.9, false, halfW - 28.0), splitX + 16.0, rowLineOutY, 8.9, bold: false, textDark);
                }
            }

            if (showObs)
            {
                double obsTopY = curY + timingH;
                if (showTiming)
                {
                    g.DrawLine(Margin + 14.0, obsTopY + 4.0, Margin + ContentWidth - 14.0, obsTopY + 4.0, slateBorder, 0.7);
                }

                double obsTextY = obsTopY + 22.0;
                g.DrawText("OBSERVACIONES:", Margin + 16.0, obsTextY, 8.8, bold: true, textMuted);

                List<string> obsLines = WrapText(t.Observaciones, 9.0, false, ContentWidth - 134.0, maxLines: 3);
                for (int i = 0; i < obsLines.Count; i++)
                {
                    g.DrawText(obsLines[i], Margin + 118.0, obsTextY + (i * 14.5), 9.0, bold: false, textDark);
                }
            }
        }

        // 6. Firmas y Pie de Página Corporativo
        if (opt.MostrarFirmas)
        {
            const double sigY = 758.0;
            const double sigLineW = 205.0;
            g.DrawLine(Margin + 12.0, sigY, Margin + 12.0 + sigLineW, sigY, "#94A3B8", 0.8);
            g.DrawCenteredText("Firma / Timbre Operador Báscula", Margin + 12.0, sigLineW, sigY + 14.0, 8.2, bold: false, textMuted);

            double rightSigX = Margin + ContentWidth - 12.0 - sigLineW;
            g.DrawLine(rightSigX, sigY, rightSigX + sigLineW, sigY, "#94A3B8", 0.8);
            g.DrawCenteredText("Firma Conductor / Recepción Conforme", rightSigX, sigLineW, sigY + 14.0, 8.2, bold: false, textMuted);
        }

        const double footY = 796.0;
        g.DrawLine(Margin, footY, Margin + ContentWidth, footY, slateBorder, 0.7);
        g.DrawText(FitText(t.FooterSistemaTexto, 8.0, false, 340.0), Margin, footY + 14.0, 8.0, bold: false, headerDark);
        g.DrawRightText("Documento Estandarizado · Página 1 de 1", Margin + ContentWidth, footY + 14.0, 8.0, bold: true, textDark);
    }

    private static string NormalizePlantaHeaderWithRut(string raw)
    {
        string clean = NormalizeSingleLine(raw);
        if (clean.Contains(AppMetadata.CompanyRut, StringComparison.Ordinal))
        {
            return clean;
        }

        int rutIdx = clean.IndexOf("RUT", StringComparison.OrdinalIgnoreCase);
        if (rutIdx >= 0)
        {
            string head = clean[..rutIdx].TrimEnd(' ', '|', '-', ':');
            return string.IsNullOrEmpty(head)
                ? $"RUT: {AppMetadata.CompanyRut}"
                : $"{head} | RUT: {AppMetadata.CompanyRut}";
        }

        return clean == "-" ? $"RUT: {AppMetadata.CompanyRut}" : $"{clean} | RUT: {AppMetadata.CompanyRut}";
    }

    private static string FitText(string text, double sizePt, bool bold, double maxWidthPt)
    {
        string clean = NormalizeSingleLine(text);
        if (PdfCanvas.MeasureTextWidth(clean, sizePt, bold) <= maxWidthPt)
        {
            return clean;
        }

        const string ellipsis = "...";
        int len = clean.Length;
        while (len > 1 && PdfCanvas.MeasureTextWidth(clean[..len] + ellipsis, sizePt, bold) > maxWidthPt)
        {
            len--;
        }

        return clean[..Math.Max(1, len)].TrimEnd() + ellipsis;
    }

    private static List<string> WrapText(string text, double sizePt, bool bold, double maxWidthPt, int maxLines)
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
            if (PdfCanvas.MeasureTextWidth(candidate, sizePt, bold) <= maxWidthPt)
            {
                if (current.Length > 0) current.Append(' ');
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

    private static string NormalizeSingleLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "-";
        }

        return text.Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    private static Encoding InitializeWinAnsiEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1252);
    }

    private static (int Width, int Height, byte[] Rgb, byte[] Alpha)? LoadEmbeddedWordmarkPng()
    {
        using Stream? stream = typeof(PdfTicketExportService).Assembly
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

    private sealed class PdfCanvas(double heightPt)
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

            byte[] bytes = WinAnsi.GetBytes(normalized);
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

    private static class NativeVectorPdfWriter
    {
        public static byte[] BuildSinglePagePdf(
            double pageW,
            double pageH,
            byte[] contentBytes,
            (int Width, int Height, byte[] Rgb, byte[] Alpha)? wordmark)
        {
            byte[] compressedContent = CompressZlib(contentBytes);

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

            // Header PDF 1.4 con comentario binario estándar
            WriteAscii("%PDF-1.4\n");
            ms.Write([0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A], 0, 6);

            bool hasLogo = wordmark is not null;
            int objCatalog = 1;
            int objPages = 2;
            int objPage = 3;
            int objFontReg = 4;
            int objFontBold = 5;
            int objContents = 6;
            int objImgRgb = 7;
            int objImgMask = 8;

            BeginObject(objCatalog);
            WriteAscii($"<< /Type /Catalog /Pages {objPages} 0 R >>");
            EndObject();

            BeginObject(objPages);
            WriteAscii($"<< /Type /Pages /Kids [ {objPage} 0 R ] /Count 1 >>");
            EndObject();

            BeginObject(objPage);
            string xObjectRes = hasLogo ? $"/XObject << /Im1 {objImgRgb} 0 R >> " : string.Empty;
            WriteAscii(string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Type /Page /Parent {objPages} 0 R /MediaBox [0 0 {pageW:0.##} {pageH:0.##}] /Resources << /Font << /F1 {objFontReg} 0 R /F2 {objFontBold} 0 R >> {xObjectRes}>> /Contents {objContents} 0 R >>"));
            EndObject();

            BeginObject(objFontReg);
            WriteAscii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
            EndObject();

            BeginObject(objFontBold);
            WriteAscii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
            EndObject();

            BeginObject(objContents);
            WriteAscii($"<< /Length {compressedContent.Length} /Filter /FlateDecode >>\nstream\n");
            ms.Write(compressedContent, 0, compressedContent.Length);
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
}
