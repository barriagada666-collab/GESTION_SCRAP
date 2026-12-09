using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Core.Pdf;

namespace FirebirdTickets.Desktop.Theme;

/// <summary>
/// Renderizador vectorial GDI+ 1:1 del Ticket Comercial estandarizado para pantalla e impresión Windows,
/// con RUT corporativo fijo 91.438.000-6, Fardos y Guía lado a lado, Bruto/Tara/Neto en columna
/// (Neto resaltado y más grande) y checkboxes universales de visibilidad.
/// </summary>
public static class TicketVisualRenderer
{
    public const float PageWidthPt = 595.28f;
    public const float PageHeightPt = 841.89f;
    private const float MarginPt = 28.0f;
    private const float ContentWidthPt = PageWidthPt - (MarginPt * 2.0f);
    private static readonly CultureInfo EsCl = CultureInfo.GetCultureInfo("es-CL");

    public static void Render(Graphics g, RectangleF targetBounds, TicketPdfDocumentModel t)
    {
        ArgumentNullException.ThrowIfNull(g);
        ArgumentNullException.ThrowIfNull(t);

        GraphicsState saved = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            float scale = Math.Min(targetBounds.Width / PageWidthPt, targetBounds.Height / PageHeightPt);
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

    private static void DrawDocument(Graphics g, TicketPdfDocumentModel t)
    {
        TicketDisplayOptions opt = t.DisplayOptions ?? new TicketDisplayOptions();

        Color petrolDark = Color.FromArgb(11, 60, 93);
        Color headerDark = Color.FromArgb(11, 37, 58);
        Color goldAccent = Color.FromArgb(201, 164, 110);
        Color cyanAccent = Color.FromArgb(8, 145, 178);
        Color emeraldAccent = Color.FromArgb(16, 185, 129);
        Color emeraldText = Color.FromArgb(52, 211, 153);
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
        Color textLightMuted = Color.FromArgb(186, 200, 216);

        using SolidBrush bWhite = new(Color.White);
        g.FillRectangle(bWhite, 0, 0, PageWidthPt, PageHeightPt);

        using Font fTitle = new("Segoe UI", 14.2f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fSubGold = new("Segoe UI", 9.6f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fSubSlate = new("Segoe UI", 8.2f, FontStyle.Regular, GraphicsUnit.Point);
        using Font fFolio = new("Segoe UI", 13.6f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fBadge = new("Segoe UI", 8.2f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fLbl = new("Segoe UI", 8.1f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fVal = new("Segoe UI", 8.9f, FontStyle.Regular, GraphicsUnit.Point);
        using Font fValBold = new("Segoe UI", 8.9f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fHeroLbl = new("Segoe UI", 10.0f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fHeroVal = new("Segoe UI", 16.5f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fHeroNetLbl = new("Segoe UI", 11.8f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fHeroNet = new("Segoe UI", 23.0f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fHeroPend = new("Segoe UI", 16.5f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fSec = new("Segoe UI", 9.0f, FontStyle.Bold, GraphicsUnit.Point);
        using Font fFoot = new("Segoe UI", 7.8f, FontStyle.Regular, GraphicsUnit.Point);
        using Font fFootBold = new("Segoe UI", 7.8f, FontStyle.Bold, GraphicsUnit.Point);

        using SolidBrush bPetrol = new(petrolDark);
        using SolidBrush bGold = new(goldAccent);
        using SolidBrush bSlate = new(slateBorder);
        using SolidBrush bStrip = new(stripBg);
        using SolidBrush bCard = new(cardLight);
        using SolidBrush bDark = new(textDark);
        using SolidBrush bMuted = new(textMuted);
        using SolidBrush bLightMuted = new(textLightMuted);
        using SolidBrush bCyan = new(cyanAccent);
        using SolidBrush bHeaderDark = new(headerDark);
        using Pen pBorder = new(slateBorder, 0.9f);
        using Pen pDiv = new(dividerLight, 0.7f);
        using Pen pHeroDiv = new(Color.FromArgb(30, 78, 109), 1.0f);
        using Pen pSig = new(Color.FromArgb(148, 163, 184), 0.9f);

        using StringFormat sfTrim = new() { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using StringFormat sfCenter = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using StringFormat sfRight = new() { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        using StringFormat sfRightPlain = new() { Alignment = StringAlignment.Far };
        using StringFormat sfLeftMid = new() { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        using StringFormat sfWrap = new() { Trimming = StringTrimming.EllipsisWord };

        // 1. Cabecera (RUT fijo 91.438.000-6)
        const float hdrY = 26f;
        const float hdrH = 74f;
        FillRoundedRect(g, bPetrol, MarginPt, hdrY, ContentWidthPt, hdrH, 4f);
        g.FillRectangle(bGold, MarginPt, hdrY + hdrH - 3f, ContentWidthPt, 3f);

        g.DrawString("TICKET DE PESAJE COMERCIAL", fTitle, bWhite, new RectangleF(MarginPt + 16f, hdrY + 11f, ContentWidthPt - 135f, 23f), sfTrim);
        g.DrawString(CorporateConstants.CompanyName, fSubGold, bGold, new RectangleF(MarginPt + 16f, hdrY + 34f, ContentWidthPt - 135f, 17f), sfTrim);
        g.DrawString(t.BasculaEncabezado, fSubSlate, bSlate, new RectangleF(MarginPt + 16f, hdrY + 51f, ContentWidthPt - 135f, 15f), sfTrim);

        using Image wordmark = AppTheme.LoadCambiasoWordmark();
        float wmH = 42f;
        float wmW = wmH * wordmark.Width / Math.Max(1f, wordmark.Height);
        g.DrawImage(wordmark, new RectangleF(MarginPt + ContentWidthPt - wmW - 14f, hdrY + 14f, wmW, wmH));

        // 2. Banda Folio
        const float stripY = 110f;
        const float stripH = 42f;
        FillRoundedRect(g, bStrip, MarginPt, stripY, ContentWidthPt, stripH, 4f);
        DrawRoundedRect(g, pBorder, MarginPt, stripY, ContentWidthPt, stripH, 4f);
        g.DrawString($"N° Folio: {t.FolioTexto}", fFolio, bPetrol, new RectangleF(MarginPt + 14f, stripY + 8f, 240f, 26f), sfTrim);

        Color badgeBg = t.EsAnulado ? redDark : t.EsEnTransito ? amberDark : emeraldDark;
        Color badgeStroke = t.EsAnulado ? redAccent : t.EsEnTransito ? amberAccent : emeraldAccent;
        string badgeLabel = t.EsAnulado
            ? $"ANULADO · {t.TipoPesajeTitulo}"
            : t.EsEnTransito
                ? $"EN TRÁNSITO 1ª · {t.TipoPesajeTitulo}"
                : $"Tipo de Pesaje: {t.TipoPesajeTitulo}";

        float badgeW = Math.Clamp(g.MeasureString(badgeLabel, fBadge).Width + 24f, 165f, 276f);
        float badgeX = MarginPt + ContentWidthPt - badgeW - 14f;
        using SolidBrush bBadge = new(badgeBg);
        using Pen pBadge = new(badgeStroke, 1.2f);
        FillRoundedRect(g, bBadge, badgeX, stripY + 8f, badgeW, 26f, 3f);
        DrawRoundedRect(g, pBadge, badgeX, stripY + 8f, badgeW, 26f, 3f);
        g.DrawString(badgeLabel, fBadge, bWhite, new RectangleF(badgeX, stripY + 8f, badgeW, 26f), sfCenter);

        float curY = stripY + stripH + 12f;

        // 3. Tabla de Datos (sin Transportista; Fardos y Guía por separado lado a lado)
        List<(bool IsSplit, string Lbl1, string Val1, string Lbl2, string Val2, bool BoldVal)> rows = [];
        if (opt.MostrarPatenteAcoplado) rows.Add((false, "PATENTE / ACOPLADO:", t.PatenteAcoplado, "", "", true));
        if (opt.MostrarCliente) rows.Add((false, "CLIENTE:", t.ClienteTexto, "", "", false));
        if (opt.MostrarProducto) rows.Add((false, "PRODUCTO:", t.ProductoTexto, "", "", true));
        if (opt.MostrarFardos && opt.MostrarGuia)
        {
            rows.Add((true, "CANTIDAD DE FARDOS:", t.CantidadFardosTexto, "GUÍA DE DESPACHO:", t.GuiaDespachoTexto, true));
        }
        else if (opt.MostrarFardos)
        {
            rows.Add((false, "CANTIDAD DE FARDOS:", t.CantidadFardosTexto, "", "", true));
        }
        else if (opt.MostrarGuia)
        {
            rows.Add((false, "GUÍA DE DESPACHO:", t.GuiaDespachoTexto, "", "", true));
        }
        if (opt.MostrarRuta) rows.Add((false, "ORIGEN / DESTINO:", t.OrigenDestinoTexto, "", "", false));
        if (opt.MostrarChofer) rows.Add((false, "CHOFER:", t.ChoferTexto, "", "", false));
        if (opt.MostrarEstadoReferencia) rows.Add((false, "ORIGEN FIREBIRD / ESTADO:", $"{t.TablaFirebirdTexto}    ·    Estado: {t.EstadoTexto}", "", "", false));

        if (rows.Count > 0)
        {
            const float rowH = 29f;
            float tblH = (rows.Count * rowH) + 12f;
            DrawRoundedRect(g, pBorder, MarginPt, curY, ContentWidthPt, tblH, 4f);
            const float lblW = 160f;
            float halfW = ContentWidthPt / 2f;

            for (int i = 0; i < rows.Count; i++)
            {
                float ry = curY + 6f + (i * rowH);
                if (i % 2 == 1) g.FillRectangle(bCard, MarginPt + 1f, ry, ContentWidthPt - 2f, rowH);
                if (i > 0) g.DrawLine(pDiv, MarginPt + 8f, ry, MarginPt + ContentWidthPt - 8f, ry);

                var row = rows[i];
                if (row.IsSplit)
                {
                    float midX = MarginPt + halfW;
                    g.DrawLine(pBorder, midX, ry + 4f, midX, ry + rowH - 4f);
                    g.DrawString(row.Lbl1, fLbl, bMuted, new RectangleF(MarginPt + 14f, ry + 7f, 126f, 18f), sfTrim);
                    g.DrawString(row.Val1, fValBold, bDark, new RectangleF(MarginPt + 140f, ry + 7f, halfW - 148f, 18f), sfTrim);
                    g.DrawString(row.Lbl2, fLbl, bMuted, new RectangleF(midX + 14f, ry + 7f, 116f, 18f), sfTrim);
                    g.DrawString(row.Val2, fValBold, bDark, new RectangleF(midX + 132f, ry + 7f, halfW - 140f, 18f), sfTrim);
                }
                else
                {
                    g.DrawString(row.Lbl1, fLbl, bMuted, new RectangleF(MarginPt + 14f, ry + 7f, lblW - 10f, 18f), sfTrim);
                    g.DrawString(row.Val1, row.BoldVal ? fValBold : fVal, bDark, new RectangleF(MarginPt + 14f + lblW, ry + 7f, ContentWidthPt - lblW - 26f, 18f), sfTrim);
                }
            }

            curY += tblH + 12f;
        }

        // 4. Pesos EN COLUMNA (solo borde negro, fondo blanco, textos y kg en negro, centrados y cercanos)
        if (opt.MostrarPesosColumna)
        {
            const float brutoH = 36f;
            const float taraH = 36f;
            const float netoH = 54f;
            const float heroH = 6f + brutoH + taraH + netoH;

            using Pen pBlackBox = new(Color.Black, 1.3f);
            using Pen pBlackThin = new(Color.Black, 0.8f);
            using Pen pBlackNet = new(Color.Black, 1.6f);
            using SolidBrush bBlack = new(Color.Black);

            FillRoundedRect(g, bWhite, MarginPt, curY, ContentWidthPt, heroH, 5f);
            DrawRoundedRect(g, pBlackBox, MarginPt, curY, ContentWidthPt, heroH, 5f);

            string unitLower = t.UnidadMedida.Equals("TON", StringComparison.OrdinalIgnoreCase) ? "ton" : "kg";
            string brutoVal = $"{t.PesoBrutoKg.ToString("N0", EsCl)} {unitLower}";
            string taraVal = t.EsEnTransito && t.PesoTaraKg == 0 ? "Pendiente" : $"{t.PesoTaraKg.ToString("N0", EsCl)} {unitLower}";
            string netoVal = t.EsEnTransito ? "Pendiente 2ª" : $"{t.PesoNetoKg.ToString("N0", EsCl)} {unitLower}";

            float centerX = MarginPt + (ContentWidthPt / 2f);
            float lblX = centerX - 110f;
            float pairW = 220f;

            float yBruto = curY + 3f;
            g.DrawString("PESO BRUTO", fHeroLbl, bBlack, new RectangleF(lblX, yBruto, 115f, brutoH), sfLeftMid);
            g.DrawString(brutoVal, fHeroVal, bBlack, new RectangleF(lblX, yBruto, pairW, brutoH), sfRight);
            g.DrawLine(pBlackThin, MarginPt + 12f, yBruto + brutoH, MarginPt + ContentWidthPt - 12f, yBruto + brutoH);

            float yTara = yBruto + brutoH;
            g.DrawString("PESO TARA", fHeroLbl, bBlack, new RectangleF(lblX, yTara, 115f, taraH), sfLeftMid);
            g.DrawString(taraVal, t.EsEnTransito && t.PesoTaraKg == 0 ? fHeroPend : fHeroVal, bBlack, new RectangleF(lblX, yTara, pairW, taraH), sfRight);

            float yNeto = yTara + taraH;
            g.DrawLine(pBlackNet, MarginPt, yNeto, MarginPt + ContentWidthPt, yNeto);
            DrawRoundedRect(g, pBlackNet, MarginPt + 5f, yNeto + 4f, ContentWidthPt - 10f, netoH - 8f, 3f);

            string netoLabel = t.EsAnulado ? "NETO (ANULADO)" : "PESO NETO";
            g.DrawString(netoLabel, fHeroNetLbl, bBlack, new RectangleF(lblX, yNeto, 128f, netoH), sfLeftMid);
            g.DrawString(netoVal, t.EsEnTransito ? fHeroPend : fHeroNet, bBlack, new RectangleF(lblX, yNeto, pairW, netoH), sfRight);

            curY += heroH + 12f;
        }

        // 5. Bloque Tiempos y Observaciones adaptativo
        bool showTiming = opt.MostrarEntradaSalida || opt.MostrarOperadores;
        bool showObs = opt.MostrarObservaciones;
        if (showTiming || showObs)
        {
            float timingH = showTiming ? (opt.MostrarEntradaSalida && opt.MostrarOperadores ? 74f : 54f) : 0f;
            float obsH = showObs ? 74f : 0f;
            float boxH = timingH + obsH + 12f;

            FillRoundedRect(g, bCard, MarginPt, curY, ContentWidthPt, boxH, 4f);
            DrawRoundedRect(g, pBorder, MarginPt, curY, ContentWidthPt, boxH, 4f);

            if (showTiming)
            {
                float halfW = ContentWidthPt / 2f;
                float splitX = MarginPt + halfW;
                g.DrawLine(pBorder, splitX, curY + 12f, splitX, curY + timingH - 6f);

                g.DrawString("ENTRADA A PLANTA", fSec, bCyan, MarginPt + 16f, curY + 12f);
                float lineInY = curY + 31f;
                if (opt.MostrarEntradaSalida)
                {
                    g.DrawString($"Fecha / Hora :  {t.EntradaFechaHora}", fVal, bDark, new RectangleF(MarginPt + 16f, lineInY, halfW - 26f, 18f), sfTrim);
                    lineInY += 17f;
                }
                if (opt.MostrarOperadores)
                {
                    g.DrawString($"Operador       :  {t.OperadorEntrada}", fVal, bDark, new RectangleF(MarginPt + 16f, lineInY, halfW - 26f, 18f), sfTrim);
                }

                g.DrawString("SALIDA DE PLANTA", fSec, bCyan, splitX + 16f, curY + 12f);
                float lineOutY = curY + 31f;
                if (opt.MostrarEntradaSalida)
                {
                    g.DrawString($"Fecha / Hora :  {t.SalidaFechaHora}", fVal, bDark, new RectangleF(splitX + 16f, lineOutY, halfW - 26f, 18f), sfTrim);
                    lineOutY += 17f;
                }
                if (opt.MostrarOperadores)
                {
                    g.DrawString($"Operador       :  {t.OperadorSalida}", fVal, bDark, new RectangleF(splitX + 16f, lineOutY, halfW - 26f, 18f), sfTrim);
                }
            }

            if (showObs)
            {
                float obsTopY = curY + timingH;
                if (showTiming)
                {
                    g.DrawLine(pBorder, MarginPt + 14f, obsTopY + 2f, MarginPt + ContentWidthPt - 14f, obsTopY + 2f);
                }

                g.DrawString("OBSERVACIONES:", fLbl, bMuted, MarginPt + 16f, obsTopY + 12f);
                g.DrawString(t.Observaciones, fVal, bDark, new RectangleF(MarginPt + 118f, obsTopY + 12f, ContentWidthPt - 134f, 52f), sfWrap);
            }
        }

        // 6. Firmas y Pie de Página
        if (opt.MostrarFirmas)
        {
            const float sigY = 756f;
            const float sigW = 205f;
            g.DrawLine(pSig, MarginPt + 12f, sigY, MarginPt + 12f + sigW, sigY);
            g.DrawString("Firma / Timbre Operador Báscula", fFoot, bMuted, new RectangleF(MarginPt + 12f, sigY + 6f, sigW, 16f), sfCenter);

            float rSigX = MarginPt + ContentWidthPt - 12f - sigW;
            g.DrawLine(pSig, rSigX, sigY, rSigX + sigW, sigY);
            g.DrawString("Firma Conductor / Recepción Conforme", fFoot, bMuted, new RectangleF(rSigX, sigY + 6f, sigW, 16f), sfCenter);
        }

        const float footY = 796f;
        g.DrawLine(pBorder, MarginPt, footY, MarginPt + ContentWidthPt, footY);
        g.DrawString(t.FooterSistemaTexto, fFoot, bHeaderDark, new RectangleF(MarginPt, footY + 6f, 340f, 16f), sfTrim);
        g.DrawString("Documento Estandarizado · Página 1 de 1", fFootBold, bDark, new RectangleF(MarginPt + ContentWidthPt - 200f, footY + 6f, 200f, 16f), sfRightPlain);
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

/// <summary>Lienzo con scroll y zoom suave para previsualización 1:1 del ticket.</summary>
public sealed class TicketCanvasPanel : Panel
{
    private TicketPdfDocumentModel? _model;
    private float _scale = 0.85f;
    private readonly string _emptyText = "Seleccione un Ticket o edite un borrador para visualizar el comprobante 1:1.";

    public event Action<float>? ZoomChanged;

    public TicketCanvasPanel()
    {
        DoubleBuffered = true;
        AutoScroll = true;
        BackColor = Color.FromArgb(51, 65, 85);
        ResizeRedraw = true;
    }

    public void SetTicket(TicketPdfDocumentModel? model)
    {
        _model = model;
        UpdateScrollArea();
        Invalidate();
    }

    public void SetZoom(float scale)
    {
        _scale = Math.Clamp(scale, 0.35f, 2.2f);
        UpdateScrollArea();
        Invalidate();
    }

    public void FitWidth()
    {
        int availW = Math.Max(300, ClientSize.Width - 36);
        _scale = Math.Clamp(availW / TicketVisualRenderer.PageWidthPt, 0.4f, 1.45f);
        UpdateScrollArea();
        Invalidate();
        ZoomChanged?.Invoke(_scale);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateScrollArea();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (ModifierKeys.HasFlag(Keys.Control))
        {
            float delta = e.Delta > 0 ? 0.1f : -0.1f;
            SetZoom(_scale + delta);
            ZoomChanged?.Invoke(_scale);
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

        float w = TicketVisualRenderer.PageWidthPt * _scale;
        float h = TicketVisualRenderer.PageHeightPt * _scale;
        float x = AutoScrollPosition.X + Math.Max(16f, (ClientSize.Width - w) / 2f);
        float y = AutoScrollPosition.Y + 14f;

        using SolidBrush shadow = new(Color.FromArgb(95, 15, 23, 42));
        e.Graphics.FillRectangle(shadow, x + 5f, y + 6f, w, h);

        TicketVisualRenderer.Render(e.Graphics, new RectangleF(x, y, w, h), _model);
    }

    private void UpdateScrollArea()
    {
        if (_model is null)
        {
            AutoScrollMinSize = Size.Empty;
            return;
        }

        int w = (int)Math.Ceiling(TicketVisualRenderer.PageWidthPt * _scale) + 32;
        int h = (int)Math.Ceiling(TicketVisualRenderer.PageHeightPt * _scale) + 28;
        AutoScrollMinSize = new Size(w, h);
    }
}
