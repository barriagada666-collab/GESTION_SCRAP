using System.Globalization;
using GestionScrap.Domain;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Interfaces;

namespace GestionScrap.Infrastructure.Export;

/// <summary>
/// Generador nativo multipágina .pdf (PDF 1.4 vectorial + FlateDecode + WinAnsiEncoding)
/// con cero dependencias externas para distribuir el informe oficial
/// <c>AVANCE DE RECEPCION DE SCRAP AL DD-MM-AAAA</c>.
/// </summary>
public sealed class PdfAvanceExportService : IPdfAvanceExportService
{
    private const double PageWidth = 595.28;   // A4 Portrait (pt)
    private const double PageHeight = 841.89;
    private const double Margin = 28.0;
    private const double ContentWidth = PageWidth - (Margin * 2.0); // 539.28 pt
    private const double MaxBodyBottomY = 772.0;

    private const string PetrolDark = "#0B3C5D";
    private const string HeaderDeep = "#0B253A";
    private const string GoldAccent = "#C9A46E";
    private const string CyanAccent = "#0891B2";
    private const string TealGiaier = "#0F766E";
    private const string TealSoft = "#E6F4F1";
    private const string EmeraldTint = "#D1FAE5";
    private const string EmeraldBorder = "#10B981";
    private const string SubtotalFill = "#EFE7DA";
    private const string BodSubtotalFill = "#E0F2FE";
    private const string ZebraFill = "#F8FAFC";
    private const string HeaderBandLight = "#F1F5F9";
    private const string SlateBorder = "#CBD5E1";
    private const string TextDark = "#0F172A";
    private const string TextMuted = "#475569";

    private static readonly CultureInfo EsCl = CultureInfo.GetCultureInfo("es-CL");

    private static readonly string[] CanonicalBlocks =
    [
        "PROVEEDORES AGRÍCOLA",
        "PROVEEDORES PESQUERAS Y OTROS",
        "PROVEEDORES MIX",
        "PROVEEDORES ALTA",
        "PROVEEDORES MENORES"
    ];

    public byte[] GenerateAvancePdfBytes(AvanceRecepcionExportPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        List<NativeVectorPdfCanvas> pages = [];
        string headerTag = ResolveHeaderPlantTag(payload.PlantaLabel);
        NativeVectorPdfCanvas page1 = CreatePageWithBanner(payload, headerTag, compact: false, out double curY);
        pages.Add(page1);

        // 1. Tarjetas KPI ejecutivas del período al corte
        curY = DrawKpiSummaryStrip(page1, payload, curY);

        // 2. Sección 1: Análisis de Proveedores por Bloque (5 bloques + subtotales + Total General)
        curY = DrawSectionTitle(page1, curY, $"1. ANALISIS DE PROVEEDORES POR BLOQUE ({headerTag}) - KILOS NETOS");
        NativeVectorPdfCanvas active = page1;
        DrawProveedoresTableHeader(active, payload, ref curY);

        List<string> orderedBlocks = [.. CanonicalBlocks];
        foreach (string extra in payload.FilasProveedores
                     .Select(f => f.Bloque)
                     .Where(b => !string.IsNullOrWhiteSpace(b) && !orderedBlocks.Contains(b, StringComparer.OrdinalIgnoreCase))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            orderedBlocks.Add(extra);
        }

        foreach (string bloque in orderedBlocks)
        {
            List<AvanceProveedorFilaPayload> blockRows = [.. payload.FilasProveedores
                .Where(f => string.Equals(f.Bloque, bloque, StringComparison.OrdinalIgnoreCase))];

            // Garantizar cabecera de bloque + al menos 1 fila antes de saltar página
            if (curY + 34.0 > MaxBodyBottomY)
            {
                active = CreatePageWithBanner(payload, headerTag, compact: true, out curY);
                pages.Add(active);
                curY = DrawSectionTitle(active, curY, $"1. ANALISIS DE PROVEEDORES ({headerTag}) - CONTINUACION");
                DrawProveedoresTableHeader(active, payload, ref curY);
            }

            active.FillRect(Margin, curY, ContentWidth, 15.5, HeaderBandLight);
            active.StrokeRect(Margin, curY, ContentWidth, 15.5, SlateBorder, 0.5);
            active.DrawText(
                NativeVectorPdfAssets.FitText(bloque.ToUpper(EsCl), 7.8, true, ContentWidth - 12.0),
                Margin + 6.0,
                curY + 11.0,
                7.8,
                bold: true,
                PetrolDark);
            curY += 15.5;

            if (blockRows.Count == 0)
            {
                if (curY + 15.5 > MaxBodyBottomY)
                {
                    active = CreatePageWithBanner(payload, headerTag, compact: true, out curY);
                    pages.Add(active);
                    curY = DrawSectionTitle(active, curY, $"1. ANALISIS DE PROVEEDORES ({headerTag}) - CONTINUACION");
                    DrawProveedoresTableHeader(active, payload, ref curY);
                }

                active.FillRect(Margin, curY, ContentWidth, 15.0, "#FFFFFF");
                active.StrokeRect(Margin, curY, ContentWidth, 15.0, SlateBorder, 0.4);
                active.DrawText("(Sin recepciones en este bloque para el periodo)", Margin + 6.0, curY + 10.6, 7.4, false, TextMuted);
                curY += 15.0;
            }
            else
            {
                for (int i = 0; i < blockRows.Count; i++)
                {
                    if (curY + 15.0 > MaxBodyBottomY)
                    {
                        active = CreatePageWithBanner(payload, headerTag, compact: true, out curY);
                        pages.Add(active);
                        curY = DrawSectionTitle(active, curY, $"1. ANALISIS DE PROVEEDORES ({headerTag}) - CONTINUACION");
                        DrawProveedoresTableHeader(active, payload, ref curY);
                    }

                    DrawProveedorDataRow(active, blockRows[i], ref curY, i);
                }
            }

            if (curY + 17.5 > MaxBodyBottomY)
            {
                active = CreatePageWithBanner(payload, headerTag, compact: true, out curY);
                pages.Add(active);
                curY = DrawSectionTitle(active, curY, $"1. ANALISIS DE PROVEEDORES ({headerTag}) - CONTINUACION");
                DrawProveedoresTableHeader(active, payload, ref curY);
            }

            long subAnio = blockRows.Sum(r => r.KilosMismoMesAnioAnt);
            long subMesAnt = blockRows.Sum(r => r.KilosMesAnterior);
            long subDia = blockRows.Sum(r => r.KilosDiaAnterior);
            long subCorte = blockRows.Sum(r => r.KilosAcumuladoCorte);
            DrawProveedorSummaryRow(active, $"Subtotal {bloque}", subAnio, subMesAnt, subDia, subCorte, isGrandTotal: false, ref curY);
        }

        if (curY + 22.0 > MaxBodyBottomY)
        {
            active = CreatePageWithBanner(payload, headerTag, compact: true, out curY);
            pages.Add(active);
            curY = DrawSectionTitle(active, curY, $"1. ANALISIS DE PROVEEDORES ({headerTag}) - TOTAL GENERAL");
            DrawProveedoresTableHeader(active, payload, ref curY);
        }

        long totAnio = payload.FilasProveedores.Sum(r => r.KilosMismoMesAnioAnt);
        long totMesAnt = payload.FilasProveedores.Sum(r => r.KilosMesAnterior);
        long totDia = payload.FilasProveedores.Sum(r => r.KilosDiaAnterior);
        long totCorte = payload.FilasProveedores.Sum(r => r.KilosAcumuladoCorte);
        DrawProveedorSummaryRow(active, "TOTAL GENERAL RECEPCION DE SCRAP (KG)", totAnio, totMesAnt, totDia, totCorte, isGrandTotal: true, ref curY);

        // 3. Nueva página ejecutiva para Resumen de Compras, Consolidado Giaier y Detalle Productos BOD. VICKY
        active = CreatePageWithBanner(payload, headerTag, compact: true, out curY);
        pages.Add(active);

        curY = DrawSectionTitle(active, curY, "2. RESUMEN DE COMPRAS POR MATERIAL EN KILOS");
        curY = DrawMaterialSummaryTable(active, payload, curY);

        curY += 14.0;
        List<AvanceDetalleProductoPayload> giaierMerged = ConsolidateGiaierByProduct(payload.DetalleGiaier);
        if (curY + 56.0 > MaxBodyBottomY)
        {
            active = CreatePageWithBanner(payload, headerTag, compact: true, out curY);
            pages.Add(active);
        }

        curY = DrawSectionTitle(active, curY, "3. PROCESO INTERNO PROCESADORA GIAIER SPA (POR PRODUCTO)", TealGiaier);
        curY = DrawProductoDetalleTable(
            active,
            giaierMerged,
            payload.TotalGiaierKilos,
            TealGiaier,
            TealSoft,
            "TOTAL PROCESADORA GIAIER SPA",
            pages,
            payload,
            headerTag,
            curY);
        active = pages[^1];

        curY += 14.0;
        if (curY + 56.0 > MaxBodyBottomY)
        {
            active = CreatePageWithBanner(payload, headerTag, compact: true, out curY);
            pages.Add(active);
        }

        string bodSectionTitle = payload.PlantaLabel.Contains("Santiago", StringComparison.OrdinalIgnoreCase)
            ? "4. DETALLE DE RECEPCION POR PRODUCTO Y PROVEEDOR (BOD. VICKY)"
            : $"4. DETALLE DE RECEPCION POR PRODUCTO Y PROVEEDOR ({payload.PlantaLabel.ToUpperInvariant()})";

        curY = DrawSectionTitle(active, curY, bodSectionTitle);
        long vickySum = payload.DetalleBodegaVicky.Sum(x => x.Kilos);
        _ = DrawProductoDetalleTable(
            active,
            payload.DetalleBodegaVicky,
            vickySum,
            PetrolDark,
            BodSubtotalFill,
            payload.PlantaLabel.Contains("Santiago", StringComparison.OrdinalIgnoreCase) ? "TOTAL BOD. VICKY" : "TOTAL PLANTA",
            pages,
            payload,
            headerTag,
            curY);

        // 4. Pie de página corporativo con numeración exacta "Página X de Y"
        for (int i = 0; i < pages.Count; i++)
        {
            DrawFooter(pages[i], payload, i + 1, pages.Count);
        }

        List<byte[]> streams = [.. pages.Select(p => p.ToStreamBytes())];
        return NativeVectorPdfDocumentWriter.BuildMultiPagePdf(
            PageWidth,
            PageHeight,
            streams,
            NativeVectorPdfAssets.WordmarkRgba.Value);
    }

    public string ExportAvancePdf(string filePath, AvanceRecepcionExportPayload payload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(payload);

        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        byte[] pdfBytes = GenerateAvancePdfBytes(payload);
        File.WriteAllBytes(filePath, pdfBytes);
        return filePath;
    }

    private static NativeVectorPdfCanvas CreatePageWithBanner(
        AvanceRecepcionExportPayload p,
        string headerTag,
        bool compact,
        out double nextY)
    {
        NativeVectorPdfCanvas g = new(PageHeight);
        const double hdrY = 26.0;
        double hdrH = compact ? 56.0 : 66.0;

        g.FillRoundRect(Margin, hdrY, ContentWidth, hdrH, 4.0, PetrolDark);
        g.FillRect(Margin, hdrY + hdrH - 3.0, ContentWidth, 3.0, GoldAccent);

        double titleSize = compact ? 10.8 : 11.4;
        string title = $"AVANCE DE RECEPCION DE SCRAP AL {p.FechaHasta:dd-MM-yyyy} ({headerTag})";
        g.DrawText(NativeVectorPdfAssets.FitText(title, titleSize, true, ContentWidth - 106.0), Margin + 14.0, hdrY + 23.0, titleSize, bold: true, "#FFFFFF");

        string sub = $"Periodo: {p.FechaDesde:dd/MM/yyyy} AL {p.FechaHasta:dd/MM/yyyy} | Planta: {p.PlantaLabel} | {AppMetadata.CompanyName}";
        g.DrawText(NativeVectorPdfAssets.FitText(sub, 8.2, false, ContentWidth - 135.0), Margin + 14.0, hdrY + (compact ? 40.0 : 42.0), 8.2, bold: true, GoldAccent);

        if (!compact)
        {
            string line3 = $"RUT: {AppMetadata.CompanyRut} | Corte calendario oficial (Dia anterior a emision) | Recepciones confirmadas (Kg Netos)";
            g.DrawText(NativeVectorPdfAssets.FitText(line3, 7.6, false, ContentWidth - 135.0), Margin + 14.0, hdrY + 55.0, 7.6, bold: false, "#CBD5E1");
        }

        if (NativeVectorPdfAssets.WordmarkRgba.Value is { } wm)
        {
            double targetH = compact ? 32.0 : 38.0;
            double targetW = targetH * wm.Width / Math.Max(1.0, wm.Height);
            g.DrawLogoWordmark(Margin + ContentWidth - targetW - 12.0, hdrY + ((hdrH - targetH) / 2.0) - 1.0, targetW, targetH);
        }

        nextY = hdrY + hdrH + 10.0;
        return g;
    }

    private static double DrawKpiSummaryStrip(NativeVectorPdfCanvas g, AvanceRecepcionExportPayload p, double startY)
    {
        const double gap = 8.0;
        const double boxH = 44.0;
        double boxW = (ContentWidth - (gap * 3.0)) / 4.0;
        long totalAnioAnt = p.FilasProveedores.Sum(r => r.KilosMismoMesAnioAnt);

        (string Title, string Value, string Fill, string Border, string ValColor)[] cards =
        [
            ($"AÑO ANT. ({p.MesAnioAntLabel})", $"{totalAnioAnt.ToString("N0", EsCl)} Kg", "#FFFFFF", SlateBorder, TextDark),
            ($"MES ANT. ({p.MesAnteriorLabel})", $"{p.TotalMesAnteriorGlobal.ToString("N0", EsCl)} Kg", "#FFFFFF", CyanAccent, PetrolDark),
            ($"DIA ANT. ({p.FechaDiaAnterior:dd-MM})", $"{p.TotalDiaAnteriorGlobal.ToString("N0", EsCl)} Kg", "#FFFFFF", GoldAccent, PetrolDark),
            ($"AVANCE CORTE ({p.FechaHasta:dd-MM})", $"{p.TotalCorteGlobal.ToString("N0", EsCl)} Kg", EmeraldTint, EmeraldBorder, "#064E3B")
        ];

        for (int i = 0; i < cards.Length; i++)
        {
            double x = Margin + (i * (boxW + gap));
            g.FillRoundRect(x, startY, boxW, boxH, 4.0, cards[i].Fill);
            g.StrokeRoundRect(x, startY, boxW, boxH, 4.0, cards[i].Border, i == 3 ? 1.2 : 0.8);
            g.DrawText(NativeVectorPdfAssets.FitText(cards[i].Title, 7.2, true, boxW - 14.0), x + 8.0, startY + 15.0, 7.2, bold: true, TextMuted);
            g.DrawText(NativeVectorPdfAssets.FitText(cards[i].Value, 11.5, true, boxW - 14.0), x + 8.0, startY + 34.0, 11.5, bold: true, cards[i].ValColor);
        }

        return startY + boxH + 12.0;
    }

    private static double DrawSectionTitle(NativeVectorPdfCanvas g, double curY, string title, string accentColor = PetrolDark)
    {
        g.FillRect(Margin, curY + 1.0, 4.0, 13.0, accentColor);
        g.DrawText(NativeVectorPdfAssets.FitText(title, 9.2, true, ContentWidth - 10.0), Margin + 9.0, curY + 11.5, 9.2, bold: true, accentColor);
        return curY + 18.0;
    }

    private static void DrawProveedoresTableHeader(NativeVectorPdfCanvas g, AvanceRecepcionExportPayload p, ref double curY)
    {
        const double h = 19.0;
        g.FillRect(Margin, curY, ContentWidth, h, PetrolDark);

        g.DrawText("Ciudad", Margin + 6.0, curY + 13.0, 7.8, true, "#FFFFFF");
        g.DrawText("Proveedor", Margin + 96.0, curY + 13.0, 7.8, true, "#FFFFFF");
        g.DrawRightText(p.MesAnioAntLabel, Margin + 346.0, curY + 13.0, 7.8, true, "#FFFFFF");
        g.DrawRightText(p.MesAnteriorLabel, Margin + 406.0, curY + 13.0, 7.8, true, "#FFFFFF");
        g.DrawRightText(p.FechaDiaAnterior.ToString("dd-MM", EsCl), Margin + 464.0, curY + 13.0, 7.8, true, "#FFFFFF");
        g.DrawRightText($"{p.FechaHasta:dd-MM} Acum.", Margin + ContentWidth - 6.0, curY + 13.0, 7.8, true, GoldAccent);
        curY += h;
    }

    private static void DrawProveedorDataRow(NativeVectorPdfCanvas g, AvanceProveedorFilaPayload row, ref double curY, int zebraIdx)
    {
        const double h = 15.0;
        g.FillRect(Margin, curY, ContentWidth, h, zebraIdx % 2 == 1 ? ZebraFill : "#FFFFFF");
        g.StrokeRect(Margin, curY, ContentWidth, h, SlateBorder, 0.4);
        double textY = curY + 10.6;

        g.DrawText(NativeVectorPdfAssets.FitText(row.Ciudad, 7.3, false, 84.0), Margin + 6.0, textY, 7.3, false, TextMuted);
        g.DrawText(NativeVectorPdfAssets.FitText(row.Proveedor, 7.5, false, 188.0), Margin + 96.0, textY, 7.5, false, TextDark);
        g.DrawRightText(row.KilosMismoMesAnioAnt.ToString("N0", EsCl), Margin + 346.0, textY, 7.5, false, TextDark);
        g.DrawRightText(row.KilosMesAnterior.ToString("N0", EsCl), Margin + 406.0, textY, 7.5, false, TextDark);
        g.DrawRightText(row.KilosDiaAnterior.ToString("N0", EsCl), Margin + 464.0, textY, 7.5, false, TextDark);
        g.DrawRightText(row.KilosAcumuladoCorte.ToString("N0", EsCl), Margin + ContentWidth - 6.0, textY, 7.6, true, PetrolDark);
        curY += h;
    }

    private static void DrawProveedorSummaryRow(
        NativeVectorPdfCanvas g,
        string label,
        long kilosAnio,
        long kilosMesAnt,
        long kilosDia,
        long kilosAcum,
        bool isGrandTotal,
        ref double curY)
    {
        double h = isGrandTotal ? 20.0 : 17.0;
        string fill = isGrandTotal ? PetrolDark : SubtotalFill;
        string txtColor = isGrandTotal ? "#FFFFFF" : PetrolDark;

        g.FillRect(Margin, curY, ContentWidth, h, fill);
        g.StrokeRect(Margin, curY, ContentWidth, h, isGrandTotal ? PetrolDark : SlateBorder, isGrandTotal ? 0.8 : 0.45);
        if (isGrandTotal)
        {
            g.FillRect(Margin, curY, ContentWidth, 1.8, GoldAccent);
        }

        double textY = curY + (h * 0.71);
        g.DrawText(NativeVectorPdfAssets.FitText(label, 7.8, true, 275.0), Margin + 6.0, textY, 7.8, true, txtColor);
        g.DrawRightText(kilosAnio.ToString("N0", EsCl), Margin + 346.0, textY, 7.7, true, txtColor);
        g.DrawRightText(kilosMesAnt.ToString("N0", EsCl), Margin + 406.0, textY, 7.7, true, txtColor);
        g.DrawRightText(kilosDia.ToString("N0", EsCl), Margin + 464.0, textY, 7.7, true, txtColor);
        g.DrawRightText(kilosAcum.ToString("N0", EsCl), Margin + ContentWidth - 6.0, textY, 8.0, true, isGrandTotal ? GoldAccent : txtColor);
        curY += h;
    }

    private static double DrawMaterialSummaryTable(NativeVectorPdfCanvas g, AvanceRecepcionExportPayload p, double curY)
    {
        const double hdrH = 19.0;
        g.FillRect(Margin, curY, ContentWidth, hdrH, PetrolDark);
        g.DrawText("Categoria Material", Margin + 6.0, curY + 13.0, 8.0, true, "#FFFFFF");
        g.DrawRightText("BOD. VICKY (Kg)", Margin + 318.0, curY + 13.0, 8.0, true, "#FFFFFF");
        g.DrawRightText($"MES ANT. ({p.MesAnteriorLabel})", Margin + 432.0, curY + 13.0, 8.0, true, "#FFFFFF");
        g.DrawRightText("TOTAL CORTE (Kg)", Margin + ContentWidth - 6.0, curY + 13.0, 8.0, true, GoldAccent);
        curY += hdrH;

        for (int i = 0; i < p.ResumenMateriales.Count; i++)
        {
            AvanceMaterialResumenPayload m = p.ResumenMateriales[i];
            const double rh = 16.5;
            g.FillRect(Margin, curY, ContentWidth, rh, i % 2 == 1 ? ZebraFill : "#FFFFFF");
            g.StrokeRect(Margin, curY, ContentWidth, rh, SlateBorder, 0.45);
            double textY = curY + 11.8;

            g.DrawText(NativeVectorPdfAssets.FitText(m.Material, 8.0, true, 210.0), Margin + 6.0, textY, 8.0, true, TextDark);
            g.DrawRightText(m.KilosBodegaVicky.ToString("N0", EsCl), Margin + 318.0, textY, 8.0, false, TextDark);
            g.DrawRightText(m.KilosMesAnterior.ToString("N0", EsCl), Margin + 432.0, textY, 8.0, false, TextMuted);
            g.DrawRightText(m.KilosTotalPlanta.ToString("N0", EsCl), Margin + ContentWidth - 6.0, textY, 8.0, true, PetrolDark);
            curY += rh;
        }

        const double totH = 19.0;
        g.FillRect(Margin, curY, ContentWidth, totH, PetrolDark);
        g.FillRect(Margin, curY, ContentWidth, 1.5, GoldAccent);
        long sumVicky = p.ResumenMateriales.Sum(m => m.KilosBodegaVicky);
        long sumMesAnt = p.ResumenMateriales.Sum(m => m.KilosMesAnterior);
        long sumPlanta = p.ResumenMateriales.Sum(m => m.KilosTotalPlanta);

        g.DrawText("TOTAL MATERIALES CLASIFICADOS", Margin + 6.0, curY + 13.0, 8.0, true, "#FFFFFF");
        g.DrawRightText(sumVicky.ToString("N0", EsCl), Margin + 318.0, curY + 13.0, 8.0, true, "#FFFFFF");
        g.DrawRightText(sumMesAnt.ToString("N0", EsCl), Margin + 432.0, curY + 13.0, 8.0, true, "#FFFFFF");
        g.DrawRightText(sumPlanta.ToString("N0", EsCl), Margin + ContentWidth - 6.0, curY + 13.0, 8.2, true, GoldAccent);
        return curY + totH;
    }

    private static double DrawProductoDetalleTable(
        NativeVectorPdfCanvas active,
        IReadOnlyList<AvanceDetalleProductoPayload> rows,
        long totalKilos,
        string headerColor,
        string totalFillColor,
        string totalLabel,
        List<NativeVectorPdfCanvas> pages,
        AvanceRecepcionExportPayload payload,
        string headerTag,
        double curY)
    {
        void DrawHeader(NativeVectorPdfCanvas g, ref double y)
        {
            const double hdrH = 18.0;
            g.FillRect(Margin, y, ContentWidth, hdrH, headerColor);
            g.DrawText("Codigo", Margin + 6.0, y + 12.4, 7.8, true, "#FFFFFF");
            g.DrawText("Producto", Margin + 80.0, y + 12.4, 7.8, true, "#FFFFFF");
            g.DrawText("Proveedor / Entidad", Margin + 275.0, y + 12.4, 7.8, true, "#FFFFFF");
            g.DrawRightText("Kilos Netos", Margin + ContentWidth - 6.0, y + 12.4, 7.8, true, GoldAccent);
            y += hdrH;
        }

        DrawHeader(active, ref curY);

        if (rows.Count == 0)
        {
            active.FillRect(Margin, curY, ContentWidth, 16.0, ZebraFill);
            active.StrokeRect(Margin, curY, ContentWidth, 16.0, SlateBorder, 0.45);
            active.DrawText("Sin movimientos registrados en el periodo al corte.", Margin + 6.0, curY + 11.4, 7.6, false, TextMuted);
            curY += 16.0;
        }
        else
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (curY + 15.5 > MaxBodyBottomY)
                {
                    active = CreatePageWithBanner(payload, headerTag, compact: true, out curY);
                    pages.Add(active);
                    curY = DrawSectionTitle(active, curY, $"{totalLabel} - CONTINUACION", headerColor);
                    DrawHeader(active, ref curY);
                }

                AvanceDetalleProductoPayload item = rows[i];
                const double rh = 15.5;
                active.FillRect(Margin, curY, ContentWidth, rh, i % 2 == 1 ? ZebraFill : "#FFFFFF");
                active.StrokeRect(Margin, curY, ContentWidth, rh, SlateBorder, 0.4);
                double textY = curY + 11.0;

                active.DrawText(NativeVectorPdfAssets.FitText(item.Codigo, 7.5, false, 68.0), Margin + 6.0, textY, 7.5, false, TextMuted);
                active.DrawText(NativeVectorPdfAssets.FitText(item.Producto, 7.6, true, 188.0), Margin + 80.0, textY, 7.6, true, TextDark);
                active.DrawText(NativeVectorPdfAssets.FitText(item.Proveedor, 7.5, false, 188.0), Margin + 275.0, textY, 7.5, false, TextDark);
                active.DrawRightText(item.Kilos.ToString("N0", EsCl), Margin + ContentWidth - 6.0, textY, 7.7, true, TextDark);
                curY += rh;
            }
        }

        if (curY + 19.0 > MaxBodyBottomY)
        {
            active = CreatePageWithBanner(payload, headerTag, compact: true, out curY);
            pages.Add(active);
        }

        const double totH = 19.0;
        active.FillRect(Margin, curY, ContentWidth, totH, totalFillColor);
        active.StrokeRect(Margin, curY, ContentWidth, totH, headerColor, 0.8);
        active.DrawText(NativeVectorPdfAssets.FitText(totalLabel, 8.0, true, 300.0), Margin + 6.0, curY + 13.0, 8.0, true, headerColor);
        active.DrawRightText($"{totalKilos.ToString("N0", EsCl)} Kg", Margin + ContentWidth - 6.0, curY + 13.0, 8.2, true, headerColor);
        return curY + totH;
    }

    private static void DrawFooter(
        NativeVectorPdfCanvas g,
        AvanceRecepcionExportPayload p,
        int pageNumber,
        int totalPages)
    {
        const double footY = 798.0;
        g.DrawLine(Margin, footY, Margin + ContentWidth, footY, SlateBorder, 0.7);
        string leftText = $"{AppMetadata.CompanyName} | RUT {AppMetadata.CompanyRut} | {AppMetadata.ProductName} {AppMetadata.ShortVersion} | Corte {p.FechaHasta:dd-MM-yyyy}";
        g.DrawText(NativeVectorPdfAssets.FitText(leftText, 7.8, false, 390.0), Margin, footY + 14.0, 7.8, false, HeaderDeep);
        g.DrawRightText($"Pagina {pageNumber} de {totalPages}", Margin + ContentWidth, footY + 14.0, 7.8, true, TextDark);
    }

    private static List<AvanceDetalleProductoPayload> ConsolidateGiaierByProduct(
        IReadOnlyList<AvanceDetalleProductoPayload> source)
    {
        if (source.Count == 0)
        {
            return [];
        }

        return [.. source
            .GroupBy(x => x.Codigo.Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                AvanceDetalleProductoPayload first = g.First();
                return new AvanceDetalleProductoPayload(
                    g.Key,
                    first.Producto,
                    "PROCESADORA GIAIER SPA",
                    "PROCESO",
                    g.Sum(x => x.Viajes),
                    g.Sum(x => x.Kilos));
            })];
    }

    private static string ResolveHeaderPlantTag(string plantaLabel)
    {
        if (string.IsNullOrWhiteSpace(plantaLabel) || plantaLabel.Contains("Todas", StringComparison.OrdinalIgnoreCase))
        {
            return "TODAS";
        }

        if (plantaLabel.Contains("Santiago", StringComparison.OrdinalIgnoreCase) ||
            plantaLabel.Contains("Vicky", StringComparison.OrdinalIgnoreCase))
        {
            return "VICKY";
        }

        return plantaLabel.ToUpperInvariant();
    }
}
