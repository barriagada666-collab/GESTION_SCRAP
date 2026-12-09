using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using GestionScrap.Domain;
using GestionScrap.Domain.Entities;

namespace GestionScrap.Desktop.Theme;

/// <summary>
/// Renderizador vectorial GDI+ 1:1 sobre coordenadas A4 (595.28 x 841.89 pt) compartido entre el
/// previsualizador integrado de Tickets PDF y el controlador nativo de impresión de Windows.
/// </summary>
public static class TicketPesajeVisualRenderer
{
    public const float PageWidthPt = 595.28f;
    public const float PageHeightPt = 841.89f;
    private const float MarginPt = 28.0f;
    private const float ContentWidthPt = PageWidthPt - (MarginPt * 2.0f);

    private static readonly CultureInfo EsCl = CultureInfo.GetCultureInfo("es-CL");

    public static void Render(Graphics g, RectangleF targetBounds, TicketPesajePdfModel t)
    {
        ArgumentNullException.ThrowIfNull(g);
        ArgumentNullException.ThrowIfNull(t);

        GraphicsState saved = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            float scaleX = targetBounds.Width / PageWidthPt;
            float scaleY = targetBounds.Height / PageHeightPt;
            float scale = Math.Min(scaleX, scaleY);
            float ox = targetBounds.X + ((targetBounds.Width - (PageWidthPt * scale)) / 2f);
            float oy = targetBounds.Y + ((targetBounds.Height - (PageHeightPt * scale)) / 2f);

            g.TranslateTransform(ox, oy);
            g.ScaleTransform(scale, scale);

            DrawDocument(g, t);
        }
        finally
        {
            g.Restore(saved);
        }
    }

    private static void DrawDocument(Graphics g, TicketPesajePdfModel t)
    {
        Color petrolDark = Color.FromArgb(11, 60, 93);
        Color headerDark = Color.FromArgb(11, 37, 58);
        Color goldAccent = Color.FromArgb(201, 164, 110);
        Color cyanAccent = Color.FromArgb(8, 145, 178);
        Color emeraldAccent = Color.FromArgb(16, 185, 129);
        Color emeraldDark = Color.FromArgb(6, 78, 59);
        Color amberAccent = Color.FromArgb(217, 119, 6);
        Color amberDark = Color.FromArgb(120, 53, 15);
        Color redAccent = Color.FromArgb(239, 68, 68);
        Color redDark = Color.FromArgb(127, 29, 29);
        Color slateBorder = Color.FromArgb(203, 213, 225);
        Color dividerLight = Color.FromArgb(226, 232, 240);
        Color cardLight = Color.FromArgb(248, 250, 252);
        Color stripBg = Color.FromArgb(241, 245, 249);
        Color textDark = Color.FromArgb(15, 23, 42);
        Color textMuted = Color.FromArgb(71, 85, 105);

        using SolidBrush bWhite = new(Color.White);
        g.FillRectangle(bWhite, 0, 0, PageWidthPt, PageHeightPt);

        using Font fTitle = new("Segoe UI", 14.5f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fSubGold = new("Segoe UI", 9.8f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fSubSlate = new("Segoe UI", 8.2f, FontStyle.Regular, GraphicsUnit.Point);
        using Font fFolio = new("Segoe UI", 13.8f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fBadge = new("Segoe UI", 8.4f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fLbl = new("Segoe UI", 8.3f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fVal = new("Segoe UI", 8.9f, FontStyle.Regular, GraphicsUnit.Point);
        using Font fValBold = new("Segoe UI", 9.1f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fHeroLbl = new("Segoe UI", 9.6f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fHeroVal = new("Segoe UI", 16.5f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fHeroNetLbl = new("Segoe UI", 11.4f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fHeroNet = new("Segoe UI", 23.5f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fHeroPend = new("Segoe UI", 16.5f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fSec = new("Segoe UI", 8.8f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fFoot = new("Segoe UI", 7.8f, FontStyle.Regular, GraphicsUnit.Point);
        using Font fFootBold = new("Segoe UI", 7.8f, FontStyle.Bold, GraphicsUnit.Point);

        using SolidBrush bPetrol = new(petrolDark);
        using SolidBrush bGold = new(goldAccent);
        using SolidBrush bSlate = new(Color.FromArgb(203, 213, 225));
        using SolidBrush bStrip = new(stripBg);
        using SolidBrush bCard = new(cardLight);
        using SolidBrush bDark = new(textDark);
        using SolidBrush bMuted = new(textMuted);
        using SolidBrush bCyan = new(cyanAccent);
        using SolidBrush bHeaderDark = new(headerDark);
        using Pen pBorder = new(slateBorder, 0.9f);
        using Pen pDiv = new(dividerLight, 0.7f);
        using Pen pSig = new(Color.FromArgb(148, 163, 184), 0.9f);

        using StringFormat sfTrim = new() { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using StringFormat sfLeftCenter = new() { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using StringFormat sfRightCenter = new() { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using StringFormat sfCenter = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using StringFormat sfRight = new() { Alignment = StringAlignment.Far };
        using StringFormat sfWrap = new() { Trimming = StringTrimming.EllipsisWord };

        // 1. Header Dark Petrol + Logo Cambiaso + RUT fijo 91.438.000-6
        const float hdrY = 28f;
        const float hdrH = 78f;
        FillRoundedRect(g, bPetrol, MarginPt, hdrY, ContentWidthPt, hdrH, 4f);
        g.FillRectangle(bGold, MarginPt, hdrY + hdrH - 3f, ContentWidthPt, 3f);

        string headerSubLine = NormalizePlantaHeaderWithRut(t.PlantaEncabezado);
        g.DrawString("TICKET DE PESAJE COMERCIAL", fTitle, bWhite, new RectangleF(MarginPt + 16f, hdrY + 12f, ContentWidthPt - 135f, 24f), sfTrim);
        g.DrawString(t.EmpresaNombre, fSubGold, bGold, new RectangleF(MarginPt + 16f, hdrY + 35f, ContentWidthPt - 135f, 18f), sfTrim);
        g.DrawString(headerSubLine, fSubSlate, bSlate, new RectangleF(MarginPt + 16f, hdrY + 53f, ContentWidthPt - 135f, 16f), sfTrim);

        using Image wordmark = AppTheme.LoadCambiasoWordmark();
        float wmH = 44f;
        float wmW = wmH * wordmark.Width / Math.Max(1f, wordmark.Height);
        g.DrawImage(wordmark, new RectangleF(MarginPt + ContentWidthPt - wmW - 14f, hdrY + 14f, wmW, wmH));

        // 2. Banda Folio + Tipo Pesaje
        const float stripY = 120f;
        const float stripH = 44f;
        FillRoundedRect(g, bStrip, MarginPt, stripY, ContentWidthPt, stripH, 4f);
        DrawRoundedRect(g, pBorder, MarginPt, stripY, ContentWidthPt, stripH, 4f);

        g.DrawString($"N° Folio: {t.FolioTexto}", fFolio, bPetrol, new RectangleF(MarginPt + 14f, stripY + 9f, 240f, 26f), sfTrim);

        Color badgeBg = t.EsAnulado ? redDark : t.EsPendienteSegunda ? amberDark : emeraldDark;
        Color badgeStroke = t.EsAnulado ? redAccent : t.EsPendienteSegunda ? amberAccent : emeraldAccent;
        string badgeLabel = t.EsAnulado
            ? $"ANULADO · {t.TipoPesajeTitulo}"
            : t.EsPendienteSegunda
                ? $"PENDIENTE 2ª · {t.TipoPesajeTitulo}"
                : $"Tipo de Pesaje: {t.TipoPesajeTitulo}";

        float measuredBadge = g.MeasureString(badgeLabel, fBadge).Width + 24f;
        float badgeW = Math.Clamp(measuredBadge, 165f, 276f);
        float badgeX = MarginPt + ContentWidthPt - badgeW - 14f;
        using SolidBrush bBadge = new(badgeBg);
        using Pen pBadge = new(badgeStroke, 1.2f);
        FillRoundedRect(g, bBadge, badgeX, stripY + 9f, badgeW, 26f, 3f);
        DrawRoundedRect(g, pBadge, badgeX, stripY + 9f, badgeW, 26f, 3f);
        g.DrawString(badgeLabel, fBadge, bWhite, new RectangleF(badgeX, stripY + 9f, badgeW, 26f), sfCenter);

        TicketDisplayOptions opt = t.EffectiveDisplayOptions;
        float curY = 176f;

        // 3. Tabla de Datos (sin Transportista; Fardos y Guía lado a lado)
        List<(string Kind, string Label, string Value, bool BoldVal)> rows = [];
        if (opt.MostrarPatenteAcoplado)
        {
            string patVal = opt.MostrarBascula ? $"{t.PatenteAcoplado}    ·    Báscula: {t.BasculaTexto}" : t.PatenteAcoplado;
            rows.Add(("STD", "PATENTE / ACOPLADO:", patVal, true));
        }
        if (opt.MostrarCliente) rows.Add(("STD", "CLIENTE / PROVEEDOR:", t.ClienteTexto, false));
        if (opt.MostrarProducto) rows.Add(("STD", "PRODUCTO / MATERIAL:", t.ProductoTexto, true));
        if (opt.MostrarFardos || opt.MostrarGuia) rows.Add(("SPLIT_FG", string.Empty, string.Empty, true));
        if (opt.MostrarRuta) rows.Add(("STD", "RUTA / DESTINO:", t.OrigenDestinoTexto, false));
        if (opt.MostrarChofer) rows.Add(("STD", "CHOFER:", t.ChoferTexto, false));
        if (opt.MostrarEstadoReferencia) rows.Add(("STD", "ESTADO / ORDEN ERP:", $"{t.EstadoTexto}    ·    Referencia: {t.OrdenErpTexto}", false));

        if (rows.Count > 0)
        {
            const float rowH = 31f;
            float tblH = (rows.Count * rowH) + 14f;
            using Pen pCorpTbl = new(Color.FromArgb(14, 96, 138), 1.0f);
            DrawRoundedRect(g, pCorpTbl, MarginPt, curY, ContentWidthPt, tblH, 4f);

            const float lblColW = 162f;
            for (int i = 0; i < rows.Count; i++)
            {
                float ry = curY + 7f + (i * rowH);
                if (i % 2 == 1)
                {
                    g.FillRectangle(bCard, MarginPt + 1f, ry, ContentWidthPt - 2f, rowH);
                }
                if (i > 0)
                {
                    g.DrawLine(pDiv, MarginPt + 8f, ry, MarginPt + ContentWidthPt - 8f, ry);
                }

                if (rows[i].Kind == "SPLIT_FG")
                {
                    float midX = MarginPt + (ContentWidthPt / 2f);
                    g.DrawLine(pDiv, midX, ry + 4f, midX, ry + rowH - 4f);

                    if (opt.MostrarFardos)
                    {
                        g.DrawString("CANTIDAD DE FARDOS:", fLbl, bMuted, new RectangleF(MarginPt + 14f, ry + 6f, 144f, 20f), sfLeftCenter);
                        g.DrawString(t.CantidadFardosTexto, fValBold, bDark, new RectangleF(MarginPt + 158f, ry + 6f, (ContentWidthPt / 2f) - 166f, 20f), sfLeftCenter);
                    }

                    if (opt.MostrarGuia)
                    {
                        g.DrawString("GUÍA DE DESPACHO:", fLbl, bMuted, new RectangleF(midX + 14f, ry + 6f, 128f, 20f), sfLeftCenter);
                        g.DrawString(t.GuiaDespachoTexto, fValBold, bDark, new RectangleF(midX + 142f, ry + 6f, (ContentWidthPt / 2f) - 154f, 20f), sfLeftCenter);
                    }
                }
                else
                {
                    g.DrawString(rows[i].Label, fLbl, bMuted, new RectangleF(MarginPt + 14f, ry + 6f, lblColW - 10f, 20f), sfLeftCenter);
                    g.DrawString(rows[i].Value, rows[i].BoldVal ? fValBold : fVal, bDark, new RectangleF(MarginPt + 14f + lblColW, ry + 6f, ContentWidthPt - lblColW - 26f, 20f), sfLeftCenter);
                }
            }

            curY += tblH + 12f;
        }

        // 4. Bloque de Pesos EN COLUMNA (bordes ajustados dinámicamente al texto/números con marco corporativo Cambiaso, textos/cifras en negro)
        if (opt.MostrarPesosColumna)
        {
            const float topPad = 5f;
            const float brutoRowH = 35f;
            const float taraRowH = 35f;
            const float netoRowH = 54f;
            const float heroH = topPad + brutoRowH + taraRowH + netoRowH + 2f;

            using Pen pCorpNavy = new(petrolDark, 1.5f);
            using Pen pCorpGold = new(goldAccent, 1.3f);
            using Pen pCorpGoldThin = new(goldAccent, 0.9f);
            using Pen pCorpDiv = new(slateBorder, 0.85f);
            using Pen pCorpNetSplit = new(petrolDark, 1.2f);
            using SolidBrush bBlack = new(Color.Black);

            string unitLower = t.UnidadMedida.Equals("TON", StringComparison.OrdinalIgnoreCase) ? "ton" : "kg";
            string brutoLabel = t.EsPendienteSegunda ? "1ª MEDICIÓN" : "PESO BRUTO";
            string taraLabel = "PESO TARA";
            string netoLabel = t.EsAnulado ? "NETO (ANULADO)" : "PESO NETO";

            string brutoVal = t.EsPendienteSegunda && t.PrimeraMedicionKg.HasValue
                ? $"{t.PrimeraMedicionKg.Value.ToString("N0", EsCl)} {unitLower}"
                : $"{t.PesoBrutoKg.ToString("N0", EsCl)} {unitLower}";
            string taraVal = t.EsPendienteSegunda ? "Pendiente" : $"{t.PesoTaraKg.ToString("N0", EsCl)} {unitLower}";
            string netoVal = t.EsPendienteSegunda ? "Pendiente 2ª" : $"{t.PesoNetoKg.ToString("N0", EsCl)} {unitLower}";

            Font fTaraUse = t.EsPendienteSegunda ? fHeroPend : fHeroVal;
            Font fNetoUse = t.EsPendienteSegunda ? fHeroPend : fHeroNet;

            SizeF inf = new(600f, 80f);
            float maxLblW = Math.Max(
                g.MeasureString(brutoLabel, fHeroLbl, inf, sfLeftCenter).Width,
                Math.Max(
                    g.MeasureString(taraLabel, fHeroLbl, inf, sfLeftCenter).Width,
                    g.MeasureString(netoLabel, fHeroNetLbl, inf, sfLeftCenter).Width));
            float maxValW = Math.Max(
                g.MeasureString(brutoVal, fHeroVal, inf, sfRightCenter).Width,
                Math.Max(
                    g.MeasureString(taraVal, fTaraUse, inf, sfRightCenter).Width,
                    g.MeasureString(netoVal, fNetoUse, inf, sfRightCenter).Width));

            const float pairGap = 16f;
            const float innerPadX = 16f;
            const float outerInsetX = 6f;
            float pairW = MathF.Ceiling(maxLblW) + pairGap + MathF.Ceiling(maxValW);
            float boxW = Math.Clamp(pairW + (innerPadX + outerInsetX) * 2f, 214f, ContentWidthPt);
            float boxX = MarginPt + (ContentWidthPt - boxW) / 2f;
            float spanOffset = (boxW - pairW) / 2f;
            float lblX = boxX + spanOffset;
            float lblBoxW = MathF.Ceiling(maxLblW) + 6f;
            float valBoxX = lblX + MathF.Ceiling(maxLblW) + pairGap - 4f;
            float valBoxW = MathF.Ceiling(maxValW) + 6f;

            FillRoundedRect(g, bWhite, boxX, curY, boxW, heroH, 6f);
            DrawRoundedRect(g, pCorpNavy, boxX, curY, boxW, heroH, 6f);
            g.DrawLine(pCorpGold, boxX + 8f, curY + 2.5f, boxX + boxW - 8f, curY + 2.5f);

            float yBruto = curY + topPad;
            g.DrawString(brutoLabel, fHeroLbl, bBlack, new RectangleF(lblX, yBruto, lblBoxW, brutoRowH), sfLeftCenter);
            g.DrawString(brutoVal, fHeroVal, bBlack, new RectangleF(valBoxX, yBruto, valBoxW, brutoRowH), sfRightCenter);
            g.DrawLine(pCorpDiv, boxX + 12f, yBruto + brutoRowH, boxX + boxW - 12f, yBruto + brutoRowH);

            float yTara = yBruto + brutoRowH;
            g.DrawString(taraLabel, fHeroLbl, bBlack, new RectangleF(lblX, yTara, lblBoxW, taraRowH), sfLeftCenter);
            g.DrawString(taraVal, fTaraUse, bBlack, new RectangleF(valBoxX, yTara, valBoxW, taraRowH), sfRightCenter);

            float yNeto = yTara + taraRowH;
            g.DrawLine(pCorpNetSplit, boxX + 2f, yNeto, boxX + boxW - 2f, yNeto);
            DrawRoundedRect(g, pCorpNavy, boxX + 5f, yNeto + 4f, boxW - 10f, netoRowH - 6f, 4f);
            DrawRoundedRect(g, pCorpGoldThin, boxX + 7f, yNeto + 6f, boxW - 14f, netoRowH - 10f, 3f);

            g.DrawString(netoLabel, fHeroNetLbl, bBlack, new RectangleF(lblX, yNeto + 4f, lblBoxW, netoRowH - 6f), sfLeftCenter);
            g.DrawString(netoVal, fNetoUse, bBlack, new RectangleF(valBoxX, yNeto + 4f, valBoxW, netoRowH - 6f), sfRightCenter);

            curY += heroH + 12f;
        }

        // 5. Bloque Tiempos, Operadores y Observaciones (adaptativo según checkboxes)
        bool showTiming = opt.MostrarEntradaSalida || opt.MostrarOperadores;
        bool showObs = opt.MostrarObservaciones;
        if (showTiming || showObs)
        {
            float timingH = showTiming ? (opt.MostrarEntradaSalida && opt.MostrarOperadores ? 74f : 54f) : 0f;
            float obsH = showObs ? 74f : 0f;
            float boxH = timingH + obsH + 12f;

            FillRoundedRect(g, bCard, MarginPt, curY, ContentWidthPt, boxH, 4f);
            using Pen pCorpCard = new(Color.FromArgb(14, 96, 138), 1.0f);
            DrawRoundedRect(g, pCorpCard, MarginPt, curY, ContentWidthPt, boxH, 4f);

            if (showTiming)
            {
                float halfW = ContentWidthPt / 2f;
                float splitX = MarginPt + halfW;
                g.DrawLine(pBorder, splitX, curY + 12f, splitX, curY + timingH - 6f);

                g.DrawString("ENTRADA A PLANTA", fSec, bCyan, MarginPt + 16f, curY + 12f);
                float rowLineY = curY + 31f;
                if (opt.MostrarEntradaSalida)
                {
                    g.DrawString($"Fecha / Hora :  {t.EntradaFechaHora}", fVal, bDark, new RectangleF(MarginPt + 16f, rowLineY, halfW - 26f, 18f), sfTrim);
                    rowLineY += 17f;
                }
                if (opt.MostrarOperadores)
                {
                    g.DrawString($"Operador       :  {t.OperadorEntrada}", fVal, bDark, new RectangleF(MarginPt + 16f, rowLineY, halfW - 26f, 18f), sfTrim);
                }

                g.DrawString("SALIDA DE PLANTA", fSec, bCyan, splitX + 16f, curY + 12f);
                float rowLineOutY = curY + 31f;
                if (opt.MostrarEntradaSalida)
                {
                    g.DrawString($"Fecha / Hora :  {t.SalidaFechaHora}", fVal, bDark, new RectangleF(splitX + 16f, rowLineOutY, halfW - 26f, 18f), sfTrim);
                    rowLineOutY += 17f;
                }
                if (opt.MostrarOperadores)
                {
                    g.DrawString($"Operador       :  {t.OperadorSalida}", fVal, bDark, new RectangleF(splitX + 16f, rowLineOutY, halfW - 26f, 18f), sfTrim);
                }
            }

            if (showObs)
            {
                float obsTopY = curY + timingH;
                if (showTiming)
                {
                    g.DrawLine(pBorder, MarginPt + 14f, obsTopY + 4f, MarginPt + ContentWidthPt - 14f, obsTopY + 4f);
                }

                g.DrawString("OBSERVACIONES:", fLbl, bMuted, MarginPt + 16f, obsTopY + 13f);
                g.DrawString(t.Observaciones, fVal, bDark, new RectangleF(MarginPt + 118f, obsTopY + 13f, ContentWidthPt - 134f, 52f), sfWrap);
            }
        }

        // 6. Firmas y Pie de Página
        if (opt.MostrarFirmas)
        {
            const float sigY = 758f;
            const float sigW = 205f;
            g.DrawLine(pSig, MarginPt + 12f, sigY, MarginPt + 12f + sigW, sigY);
            g.DrawString("Firma / Timbre Operador Báscula", fFoot, bMuted, new RectangleF(MarginPt + 12f, sigY + 6f, sigW, 16f), sfCenter);

            float rSigX = MarginPt + ContentWidthPt - 12f - sigW;
            g.DrawLine(pSig, rSigX, sigY, rSigX + sigW, sigY);
            g.DrawString("Firma Conductor / Recepción Conforme", fFoot, bMuted, new RectangleF(rSigX, sigY + 6f, sigW, 16f), sfCenter);
        }

        const float footY = 796f;
        g.DrawLine(pBorder, MarginPt, footY, MarginPt + ContentWidthPt, footY);
        g.DrawString(t.FooterSistemaTexto, fFoot, bHeaderDark, new RectangleF(MarginPt, footY + 6f, 290f, 16f), sfTrim);
        g.DrawString("Documento Estandarizado · Página 1 de 1", fFootBold, bDark, new RectangleF(MarginPt + ContentWidthPt - 255f, footY + 6f, 255f, 16f), sfRightCenter);
    }

    private static string NormalizePlantaHeaderWithRut(string raw)
    {
        string clean = string.IsNullOrWhiteSpace(raw) ? "-" : raw.Replace('\r', ' ').Replace('\n', ' ').Trim();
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

    private static void FillRoundedRect(Graphics g, Brush brush, float x, float y, float w, float h, float r)
    {
        using GraphicsPath path = CreateRoundedPath(x, y, w, h, r);
        g.FillPath(brush, path);
    }

    private static void DrawRoundedRect(Graphics g, Pen pen, float x, float y, float w, float h, float r)
    {
        using GraphicsPath path = CreateRoundedPath(x, y, w, h, r);
        g.DrawPath(pen, path);
    }

    private static GraphicsPath CreateRoundedPath(float x, float y, float w, float h, float r)
    {
        float d = Math.Min(r * 2f, Math.Min(w, h));
        GraphicsPath path = new();
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>
/// Lienzo con desplazamiento y zoom suave compartido por el visor de Tickets PDF y la vista previa de creación.
/// </summary>
internal sealed class TicketPdfPreviewCanvas : Panel
{
    private TicketPesajePdfModel? _model;
    private float _scale = 1.0f;
    private string _emptyText = "Ingrese un Folio y presione 'Buscar Folio' para visualizar el Ticket en PDF.";

    public event Action<float>? ZoomRequested;

    public TicketPdfPreviewCanvas(string? emptyText = null)
    {
        if (!string.IsNullOrWhiteSpace(emptyText))
        {
            _emptyText = emptyText;
        }

        DoubleBuffered = true;
        AutoScroll = true;
        BackColor = Color.FromArgb(51, 65, 85);
        ResizeRedraw = true;
    }

    public void SetEmptyText(string text)
    {
        _emptyText = text;
        Invalidate();
    }

    public void SetTicket(TicketPesajePdfModel? model, float scale)
    {
        _model = model;
        _scale = Math.Clamp(scale, 0.45f, 2.50f);
        UpdateScrollCanvas();
        Invalidate();
    }

    private void UpdateScrollCanvas()
    {
        if (_model is null)
        {
            AutoScrollMinSize = Size.Empty;
            return;
        }

        int pageW = (int)Math.Ceiling(TicketPesajeVisualRenderer.PageWidthPt * _scale);
        int pageH = (int)Math.Ceiling(TicketPesajeVisualRenderer.PageHeightPt * _scale);
        AutoScrollMinSize = new Size(pageW + 32, pageH + 32);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (ModifierKeys.HasFlag(Keys.Control))
        {
            ZoomRequested?.Invoke(e.Delta > 0 ? 0.12f : -0.12f);
            return;
        }

        base.OnMouseWheel(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        if (_model is null)
        {
            using StringFormat sf = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using SolidBrush b = new(Color.FromArgb(203, 213, 225));
            e.Graphics.DrawString(_emptyText, AppTheme.FontSection, b, ClientRectangle, sf);
            return;
        }

        float pageW = TicketPesajeVisualRenderer.PageWidthPt * _scale;
        float pageH = TicketPesajeVisualRenderer.PageHeightPt * _scale;
        float startX = Math.Max(16f, (ClientSize.Width - pageW) / 2f) + AutoScrollPosition.X;
        float startY = 16f + AutoScrollPosition.Y;

        using (SolidBrush shadow = new(Color.FromArgb(95, 15, 23, 42)))
        {
            e.Graphics.FillRectangle(shadow, startX + 5f, startY + 6f, pageW, pageH);
        }

        RectangleF pageRect = new(startX, startY, pageW, pageH);
        TicketPesajeVisualRenderer.Render(e.Graphics, pageRect, _model);

        using Pen pageBorder = new(Color.FromArgb(148, 163, 184), 1f);
        e.Graphics.DrawRectangle(pageBorder, pageRect.X, pageRect.Y, pageRect.Width, pageRect.Height);
    }
}
