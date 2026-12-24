using System.Globalization;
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

    public byte[] GenerateTicketPdfBytes(TicketPesajePdfModel ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        NativeVectorPdfCanvas canvas = new(PageHeight);
        RenderTicketLayout(canvas, ticket);
        return NativeVectorPdfDocumentWriter.BuildSinglePagePdf(
            PageWidth,
            PageHeight,
            canvas.ToStreamBytes(),
            NativeVectorPdfAssets.WordmarkRgba.Value);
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

    private static void RenderTicketLayout(NativeVectorPdfCanvas g, TicketPesajePdfModel t)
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
        g.DrawText(NativeVectorPdfAssets.FitText(headerSubLine, 8.5, false, ContentWidth - 140.0), Margin + 18.0, hdrY + 62.0, 8.5, bold: false, "#CBD5E1");

        if (NativeVectorPdfAssets.WordmarkRgba.Value is { } wm)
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
        badgeLabel = NativeVectorPdfAssets.FitText(badgeLabel, 9.0, bold: true, maxWidthPt: 256.0);
        double badgeTextW = NativeVectorPdfCanvas.MeasureTextWidth(badgeLabel, 9.0, bold: true);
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
                        g.DrawText(NativeVectorPdfAssets.FitText(t.CantidadFardosTexto, 10.0, true, (ContentWidth / 2.0) - 160.0), Margin + 150.0, ry + 19.5, 10.0, bold: true, textDark);
                    }

                    if (opt.MostrarGuia)
                    {
                        g.DrawText("GUÍA DE DESPACHO:", midX + 14.0, ry + 19.5, 8.5, bold: true, textMuted);
                        g.DrawText(NativeVectorPdfAssets.FitText(t.GuiaDespachoTexto, 10.0, true, (ContentWidth / 2.0) - 150.0), midX + 140.0, ry + 19.5, 10.0, bold: true, textDark);
                    }
                }
                else
                {
                    g.DrawText(detailRows[i].Label, Margin + 14.0, ry + 19.5, 8.6, bold: true, textMuted);
                    g.DrawText(NativeVectorPdfAssets.FitText(detailRows[i].Value, 9.4, detailRows[i].Bold, valueMaxW), Margin + 14.0 + labelColW, ry + 19.5, 9.4, bold: detailRows[i].Bold, textDark);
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
                NativeVectorPdfCanvas.MeasureTextWidth(brutoLabel, 10.8, bold: true),
                Math.Max(
                    NativeVectorPdfCanvas.MeasureTextWidth(taraLabel, 10.8, bold: true),
                    NativeVectorPdfCanvas.MeasureTextWidth(netoLabel, 12.5, bold: true)));
            double maxValW = Math.Max(
                NativeVectorPdfCanvas.MeasureTextWidth(brutoVal, 17.5, bold: true),
                Math.Max(
                    NativeVectorPdfCanvas.MeasureTextWidth(taraVal, taraFontPt, bold: true),
                    NativeVectorPdfCanvas.MeasureTextWidth(netoVal, netoFontPt, bold: true)));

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
                    g.DrawText(NativeVectorPdfAssets.FitText($"Operador       :  {t.OperadorEntrada}", 8.9, false, halfW - 28.0), Margin + 16.0, rowLineY, 8.9, bold: false, textDark);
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
                    g.DrawText(NativeVectorPdfAssets.FitText($"Operador       :  {t.OperadorSalida}", 8.9, false, halfW - 28.0), splitX + 16.0, rowLineOutY, 8.9, bold: false, textDark);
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

                List<string> obsLines = NativeVectorPdfAssets.WrapText(t.Observaciones, 9.0, false, ContentWidth - 134.0, maxLines: 3);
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
        g.DrawText(NativeVectorPdfAssets.FitText(t.FooterSistemaTexto, 8.0, false, 340.0), Margin, footY + 14.0, 8.0, bold: false, headerDark);
        g.DrawRightText("Documento Estandarizado · Página 1 de 1", Margin + ContentWidth, footY + 14.0, 8.0, bold: true, textDark);
    }

    private static string NormalizePlantaHeaderWithRut(string raw)
    {
        string clean = NativeVectorPdfAssets.NormalizeSingleLine(raw);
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
}
