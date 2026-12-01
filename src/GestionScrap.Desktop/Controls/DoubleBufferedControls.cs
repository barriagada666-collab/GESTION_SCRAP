using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using GestionScrap.Application.DTOs;
using GestionScrap.Desktop.Theme;

namespace GestionScrap.Desktop.Controls;

/// <summary>
/// DataGridView optimizado con doble búfer para evitar parpadeos y desplazamiento fluido con miles de filas.
/// </summary>
public sealed class DoubleBufferedDataGridView : DataGridView
{
    public DoubleBufferedDataGridView()
    {
        DoubleBuffered = true;
        AppTheme.StyleDataGridView(this);
    }
}

public enum ChartRenderMode
{
    AreaComparison,
    HorizontalBars,
    MaterialDonut
}

/// <summary>
/// Control gráfico vectorial GDI+ con doble búfer estilizado con paleta corporativa Cambiaso.
/// </summary>
public sealed class DashboardChartControl : Control
{
    private static readonly CultureInfo EsCl = CultureInfo.GetCultureInfo("es-CL");

    private ChartRenderMode _mode;
    private IReadOnlyList<WeekComparisonDto> _weekData = [];
    private IReadOnlyList<BarChartItemDto> _barData = [];
    private IReadOnlyList<GrupoKilosItem> _donutData = [];
    private string _title = string.Empty;
    private string _seriesActualLabel = "Período actual";
    private string _seriesPrevLabel = "Anterior";

    private static readonly Color[] Palette =
    [
        Color.FromArgb(8, 145, 178),   // Cian técnico
        Color.FromArgb(201, 164, 110), // Dorado Cambiaso
        Color.FromArgb(11, 60, 93),    // Azul petróleo
        Color.FromArgb(5, 150, 105),   // Esmeralda
        Color.FromArgb(37, 99, 235),   // Azul cobalto
        Color.FromArgb(217, 119, 6),   // Ámbar
        Color.FromArgb(100, 116, 139)  // Pizarra
    ];

    public DashboardChartControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.White;
    }

    public void SetComparisonData(
        string title,
        IReadOnlyList<WeekComparisonDto> data,
        string seriesActualLabel = "Actual",
        string seriesPrevLabel = "Anterior / YoY")
    {
        _mode = ChartRenderMode.AreaComparison;
        _title = title;
        _weekData = data;
        _seriesActualLabel = seriesActualLabel;
        _seriesPrevLabel = seriesPrevLabel;
        Invalidate();
    }

    public void SetBarData(string title, IReadOnlyList<BarChartItemDto> data)
    {
        _mode = ChartRenderMode.HorizontalBars;
        _title = title;
        _barData = data;
        Invalidate();
    }

    public void SetDonutData(string title, IReadOnlyList<GrupoKilosItem> data)
    {
        _mode = ChartRenderMode.MaterialDonut;
        _title = title;
        _donutData = data;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(BackColor);

        using Pen border = new(AppTheme.CardBorder);
        g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

        using (SolidBrush topStrip = new(AppTheme.AccentCyan))
        {
            g.FillRectangle(topStrip, 1, 1, Math.Max(0, Width - 2), 3);
        }

        using SolidBrush titleBrush = new(AppTheme.HeaderDark);
        g.DrawString(_title, AppTheme.FontSection, titleBrush, 14, 11);

        switch (_mode)
        {
            case ChartRenderMode.AreaComparison:
                DrawAreaComparison(g);
                break;
            case ChartRenderMode.HorizontalBars:
                DrawHorizontalBars(g);
                break;
            case ChartRenderMode.MaterialDonut:
                DrawMaterialDonut(g);
                break;
        }
    }

    private void DrawAreaComparison(Graphics g)
    {
        if (_weekData.Count == 0)
        {
            DrawEmpty(g);
            return;
        }

        Rectangle plot = new(60, 58, Math.Max(80, Width - 102), Math.Max(52, Height - 86));
        long maxVal = Math.Max(1, _weekData.Max(w => Math.Max(w.KilosActual, w.KilosAnterior)));

        using Pen gridPen = new(Color.FromArgb(226, 232, 240)) { DashStyle = DashStyle.Dash };
        using SolidBrush labelBrush = new(AppTheme.TextSecondary);
        using StringFormat rightAxisFmt = new() { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        Font axisFont = AppTheme.FontCaption;

        for (int i = 0; i <= 4; i++)
        {
            float y = plot.Bottom - plot.Height * (i / 4f);
            g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            long tick = maxVal * i / 4;
            g.DrawString(string.Create(EsCl, $"{tick / 1000.0:N0}t"), axisFont, labelBrush, new RectangleF(4, y - 8, plot.Left - 10, 16), rightAxisFmt);
        }

        int count = _weekData.Count;
        PointF[] ptsActual = new PointF[count];
        PointF[] ptsPrev = new PointF[count];
        int labelStep = count <= 1 ? 1 : Math.Max(1, (int)Math.Ceiling(66.0 / Math.Max(12, plot.Width / (double)(count - 1))));

        for (int i = 0; i < count; i++)
        {
            float x = count == 1 ? plot.Left + plot.Width / 2f : plot.Left + i * (plot.Width / (float)(count - 1));
            float yA = plot.Bottom - (_weekData[i].KilosActual / (float)maxVal) * plot.Height;
            float yP = plot.Bottom - (_weekData[i].KilosAnterior / (float)maxVal) * plot.Height;
            ptsActual[i] = new PointF(x, yA);
            ptsPrev[i] = new PointF(x, yP);

            if (i == 0 || i == count - 1 || i % labelStep == 0)
            {
                using StringFormat sf = new()
                {
                    Alignment = i == count - 1 && count > 1 ? StringAlignment.Far : (i == 0 && count > 1 ? StringAlignment.Near : StringAlignment.Center)
                };
                float lx = i == count - 1 && count > 1 ? Math.Min(Width - 6, x + 12) : x;
                g.DrawString(_weekData[i].Periodo, axisFont, labelBrush, lx, plot.Bottom + 6, sf);
            }
        }

        if (count >= 2)
        {
            List<PointF> areaPts = [new(ptsActual[0].X, plot.Bottom), .. ptsActual, new(ptsActual[^1].X, plot.Bottom)];
            using SolidBrush areaBrush = new(Color.FromArgb(45, 8, 145, 178));
            g.FillPolygon(areaBrush, [.. areaPts]);
        }

        using Pen prevPen = new(AppTheme.AccentGold, 2f) { DashStyle = DashStyle.Dash };
        using Pen actPen = new(AppTheme.AccentCyan, 2.5f);
        if (count >= 2)
        {
            g.DrawLines(prevPen, ptsPrev);
            g.DrawLines(actPen, ptsActual);
        }

        using SolidBrush dotAct = new(AppTheme.AccentCyan);
        using SolidBrush dotPrev = new(AppTheme.AccentGold);
        for (int i = 0; i < count; i++)
        {
            g.FillEllipse(dotPrev, ptsPrev[i].X - 3.5f, ptsPrev[i].Y - 3.5f, 7, 7);
            g.FillEllipse(dotAct, ptsActual[i].X - 4f, ptsActual[i].Y - 4f, 8, 8);
        }

        // Leyenda en fila dedicada debajo del título (sin solapamiento)
        int ax = 14;
        int ly = 32;
        int aWidth = TextRenderer.MeasureText(g, _seriesActualLabel, axisFont).Width + 28;
        g.FillRectangle(dotAct, ax, ly + 2, 10, 10);
        g.DrawString(_seriesActualLabel, axisFont, labelBrush, ax + 15, ly);
        int bx = ax + aWidth;
        g.FillRectangle(dotPrev, bx, ly + 2, 10, 10);
        g.DrawString(_seriesPrevLabel, axisFont, labelBrush, bx + 15, ly);
    }

    private void DrawHorizontalBars(Graphics g)
    {
        if (_barData.Count == 0)
        {
            DrawEmpty(g);
            return;
        }

        int top = Height < 185 ? 36 : 44;
        int availH = Math.Max(40, Height - top - 8);
        int maxRows = Math.Max(1, availH / 18);
        int visibleCount = Math.Min(_barData.Count, maxRows);
        long maxVal = Math.Max(1, _barData.Take(visibleCount).Max(b => b.Value));
        int rowH = Math.Clamp(availH / visibleCount, 18, 30);

        Font f = Height < 185 ? AppTheme.FontCaption : AppTheme.FontSmall;
        int maxValueTextW = _barData.Take(visibleCount).Max(b => TextRenderer.MeasureText(g, string.Create(EsCl, $"{b.Value:N0} Kg"), f).Width) + 18;
        int labelW = Math.Clamp(Width / 3, 120, 190);
        int barX = labelW + 18;
        int barMaxW = Math.Max(44, Width - barX - maxValueTextW - 14);

        using SolidBrush textBrush = new(AppTheme.TextPrimary);
        using SolidBrush subBrush = new(AppTheme.TextSecondary);
        using SolidBrush trackBrush = new(Color.FromArgb(241, 245, 249));
        using StringFormat sfLabel = new() { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center };

        for (int i = 0; i < visibleCount; i++)
        {
            int y = top + i * rowH;
            RectangleF labelRect = new(14, y, labelW - 4, rowH);
            g.DrawString(_barData[i].Label, f, textBrush, labelRect, sfLabel);

            int barH = Math.Clamp(rowH - 7, 9, 15);
            int barY = y + (rowH - barH) / 2;
            int bw = Math.Max(6, (int)(_barData[i].Value * (double)barMaxW / maxVal));

            g.FillRectangle(trackBrush, barX, barY, barMaxW, barH);
            using SolidBrush barBrush = new(Palette[i % Palette.Length]);
            g.FillRectangle(barBrush, barX, barY, bw, barH);
            g.DrawString(string.Create(EsCl, $"{_barData[i].Value:N0} Kg"), f, subBrush, new RectangleF(barX + bw + 8, y, maxValueTextW, rowH), sfLabel);
        }
    }

    private void DrawMaterialDonut(Graphics g)
    {
        if (_donutData.Count == 0)
        {
            DrawEmpty(g);
            return;
        }

        long total = Math.Max(1, _donutData.Sum(d => d.Kilos));
        int topPad = 44;
        int availH = Math.Max(48, Height - topPad - 14);
        int diam = Math.Max(48, Math.Min(availH, (int)(Width * 0.35)));
        int circleY = topPad + Math.Max(0, (availH - diam) / 2);
        Rectangle rect = new(18, circleY, diam, diam);

        float startAngle = -90f;
        using Pen sliceSepPen = new(BackColor, 1.8f);
        for (int i = 0; i < _donutData.Count; i++)
        {
            float sweep = (float)(_donutData[i].Kilos * 360.0 / total);
            float safeSweep = Math.Max(1.5f, sweep);
            using SolidBrush slice = new(Palette[i % Palette.Length]);
            g.FillPie(slice, rect, startAngle, safeSweep);
            g.DrawPie(sliceSepPen, rect, startAngle, safeSweep);
            startAngle += sweep;
        }

        int hole = (int)(diam * 0.56);
        int offset = (diam - hole) / 2;
        using (SolidBrush holeBrush = new(BackColor))
        {
            g.FillEllipse(holeBrush, rect.X + offset, rect.Y + offset, hole, hole);
        }

        if (hole >= 48)
        {
            using SolidBrush centerBrush = new(AppTheme.TextSecondary);
            using StringFormat centerFmt = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString($"{_donutData.Count}\ngrupos", AppTheme.FontCaption, centerBrush, rect, centerFmt);
        }

        Font f = AppTheme.FontCaption;
        using SolidBrush textBrush = new(AppTheme.TextPrimary);
        using StringFormat sfLegend = new() { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center };
        int lx = rect.Right + 22;
        int legendW = Math.Max(60, Width - lx - 20);
        int maxItems = Math.Max(1, Math.Min(7, availH / 18));
        int showCount = Math.Min(maxItems, _donutData.Count);
        int step = Math.Min(22, Math.Max(17, availH / showCount));
        int ly = topPad + Math.Max(0, (availH - (showCount * step)) / 2);

        for (int i = 0; i < showCount; i++)
        {
            using SolidBrush swatch = new(Palette[i % Palette.Length]);
            g.FillRectangle(swatch, lx, ly + 4, 10, 10);
            double pct = _donutData[i].Kilos * 100.0 / total;
            string lbl = string.Create(EsCl, $"{_donutData[i].Grupo} ({pct:N1}%)");
            g.DrawString(lbl, f, textBrush, new RectangleF(lx + 15, ly, legendW, step), sfLegend);
            ly += step;
        }
    }

    private void DrawEmpty(Graphics g)
    {
        using SolidBrush muted = new(AppTheme.TextSecondary);
        using StringFormat sf = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString("Sin datos en el período seleccionado", AppTheme.FontBody, muted, ClientRectangle, sf);
    }
}
