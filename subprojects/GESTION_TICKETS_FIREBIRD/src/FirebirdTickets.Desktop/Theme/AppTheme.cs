using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace FirebirdTickets.Desktop.Theme;

/// <summary>Catálogo de iconos vectoriales nítidos para la interfaz Firebird Directo.</summary>
public enum IconKind
{
    Search,
    Plus,
    Clone,
    Edit,
    Save,
    Play,
    Trash,
    Ban,
    Check,
    Close,
    Refresh,
    Settings,
    Database,
    TicketPdf,
    Printer,
    ZoomIn,
    ZoomOut,
    FitWidth,
    Swap,
    Clock,
    OpenExternal,
    Users
}

/// <summary>Paleta visual corporativa y utilidades High-DPI para WinForms.</summary>
public static class AppTheme
{
    public static readonly Color HeaderDark = Color.FromArgb(11, 37, 58);      // #0B253A
    public static readonly Color HeaderEmerald = Color.FromArgb(6, 78, 59);    // #064E3B
    public static readonly Color CanvasLight = Color.FromArgb(241, 245, 249);  // #F1F5F9
    public static readonly Color CardSurface = Color.White;
    public static readonly Color CardBorder = Color.FromArgb(203, 213, 225);   // #CBD5E1
    public static readonly Color TextPrimary = Color.FromArgb(15, 23, 42);     // #0F172A
    public static readonly Color TextSecondary = Color.FromArgb(71, 85, 105);  // #475569
    public static readonly Color AccentCyan = Color.FromArgb(8, 145, 178);     // #0891B2
    public static readonly Color AccentBlue = Color.FromArgb(14, 96, 138);     // #0E608A
    public static readonly Color AccentGold = Color.FromArgb(201, 164, 110);   // #C9A46E
    public static readonly Color AccentEmerald = Color.FromArgb(5, 150, 105);  // #059669
    public static readonly Color AccentAmber = Color.FromArgb(217, 119, 6);    // #D97706
    public static readonly Color AccentRed = Color.FromArgb(220, 38, 38);      // #DC2626
    public static readonly Color GridAltRow = Color.FromArgb(248, 250, 252);
    public static readonly Color GridSelRow = Color.FromArgb(224, 242, 254);

    public static readonly Font FontHeader = new("Segoe UI", 12.5F, FontStyle.Bold);
    public static readonly Font FontSection = new("Segoe UI", 9.8F, FontStyle.Bold);
    public static readonly Font FontBody = new("Segoe UI", 9.2F, FontStyle.Regular);
    public static readonly Font FontBodyBold = new("Segoe UI", 9.2F, FontStyle.Bold);
    public static readonly Font FontButton = new("Segoe UI", 8.8F, FontStyle.Bold);
    public static readonly Font FontSmall = new("Segoe UI", 8.2F, FontStyle.Regular);
    public static readonly Font FontSmallBold = new("Segoe UI", 8.2F, FontStyle.Bold);
    public static readonly Font FontMonoBold = new("Consolas", 10.5F, FontStyle.Bold);
    public static readonly Font FontKpiValue = new("Segoe UI", 13.5F, FontStyle.Bold);

    public enum ButtonVariant
    {
        Primary,
        Success,
        Secondary,
        Warning,
        Danger,
        Gold,
        GhostDark
    }

    public static Button CreateButton(
        string text,
        IconKind icon,
        ButtonVariant variant,
        EventHandler? onClick = null,
        string? tooltip = null,
        ToolTip? tipControl = null,
        int minWidth = 0,
        int height = 32,
        Font? font = null)
    {
        (Color bg, Color fg, Color border, Color hover) = variant switch
        {
            ButtonVariant.Primary => (AccentCyan, Color.White, AccentCyan, Color.FromArgb(14, 116, 144)),
            ButtonVariant.Success => (AccentEmerald, Color.White, AccentEmerald, Color.FromArgb(4, 120, 87)),
            ButtonVariant.Warning => (AccentAmber, Color.White, AccentAmber, Color.FromArgb(180, 83, 9)),
            ButtonVariant.Danger => (AccentRed, Color.White, AccentRed, Color.FromArgb(185, 28, 28)),
            ButtonVariant.Gold => (Color.FromArgb(175, 134, 72), Color.White, AccentGold, Color.FromArgb(150, 112, 58)),
            ButtonVariant.GhostDark => (Color.FromArgb(17, 52, 82), Color.FromArgb(226, 232, 240), Color.FromArgb(30, 80, 115), Color.FromArgb(24, 72, 108)),
            _ => (Color.White, TextPrimary, CardBorder, Color.FromArgb(241, 245, 249))
        };

        string cleanText = text.Trim();
        bool hasText = !string.IsNullOrEmpty(cleanText);
        int iconSize = height <= 30 ? 15 : 16;

        Button btn = new()
        {
            Text = hasText ? "  " + cleanText : string.Empty,
            Image = IconFactory.GetIcon(icon, fg, iconSize),
            ImageAlign = hasText ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleCenter,
            TextAlign = ContentAlignment.MiddleCenter,
            TextImageRelation = hasText ? TextImageRelation.ImageBeforeText : TextImageRelation.Overlay,
            UseCompatibleTextRendering = false,
            UseMnemonic = false,
            AutoEllipsis = false,
            BackColor = bg,
            ForeColor = fg,
            FlatStyle = FlatStyle.Flat,
            Font = font ?? FontButton,
            Cursor = Cursors.Hand,
            AutoSize = false,
            Padding = hasText ? new Padding(10, 0, 12, 0) : new Padding(4),
            Margin = new Padding(0, 2, 6, 2),
            AccessibleName = hasText ? cleanText : icon.ToString(),
            AccessibleDescription = tooltip ?? cleanText
        };

        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.BorderColor = border;
        btn.FlatAppearance.MouseOverBackColor = hover;

        EnsureButtonFitsText(btn, minWidth, height);
        btn.HandleCreated += (_, _) => EnsureButtonFitsText(btn, minWidth, height);
        btn.DpiChangedAfterParent += (_, _) => EnsureButtonFitsText(btn, minWidth, height);
        btn.TextChanged += (_, _) => EnsureButtonFitsText(btn, minWidth, height);

        if (onClick is not null)
        {
            btn.Click += onClick;
        }

        if (!string.IsNullOrWhiteSpace(tooltip) && tipControl is not null)
        {
            tipControl.SetToolTip(btn, tooltip);
        }

        return btn;
    }

    public static void EnsureButtonFitsText(Button btn, int baseMinWidth = 0, int baseMinHeight = 32)
    {
        ArgumentNullException.ThrowIfNull(btn);
        float dpiScale = btn.DeviceDpi > 0 ? btn.DeviceDpi / 96f : 1f;
        Size measured = string.IsNullOrEmpty(btn.Text)
            ? new Size(8, 16)
            : TextRenderer.MeasureText(btn.Text, btn.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

        int iconAllowance = btn.Image is not null ? btn.Image.Width + (string.IsNullOrEmpty(btn.Text) ? 4 : 10) : 0;
        int safetyBuffer = (int)Math.Ceiling((string.IsNullOrEmpty(btn.Text) ? 8 : 14) * dpiScale);
        int reqW = measured.Width + iconAllowance + btn.Padding.Horizontal + safetyBuffer;
        int reqH = Math.Max((int)Math.Ceiling(baseMinHeight * dpiScale), measured.Height + (int)Math.Ceiling(10 * dpiScale));

        int minW = (int)Math.Ceiling(baseMinWidth * dpiScale);
        int finalW = Math.Max(minW, reqW);
        if (btn.MinimumSize.Width != finalW || btn.MinimumSize.Height != reqH)
        {
            btn.MinimumSize = new Size(finalW, reqH);
        }

        if (btn.Width != finalW || btn.Height != reqH)
        {
            btn.Size = new Size(finalW, reqH);
        }
    }

    public static void StyleDataGridView(DataGridView dgv)
    {
        ArgumentNullException.ThrowIfNull(dgv);
        dgv.BackgroundColor = CardSurface;
        dgv.BorderStyle = BorderStyle.FixedSingle;
        dgv.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        dgv.GridColor = Color.FromArgb(226, 232, 240);
        dgv.EnableHeadersVisualStyles = false;
        dgv.AllowUserToAddRows = false;
        dgv.AllowUserToDeleteRows = false;
        dgv.AllowUserToResizeRows = false;
        dgv.ReadOnly = true;
        dgv.MultiSelect = false;
        dgv.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        dgv.RowHeadersVisible = false;
        dgv.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        dgv.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        dgv.ColumnHeadersHeight = 34;
        dgv.RowTemplate.Height = 28;

        dgv.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = HeaderDark,
            ForeColor = Color.White,
            SelectionBackColor = HeaderDark,
            SelectionForeColor = Color.White,
            Font = FontSmallBold,
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            WrapMode = DataGridViewTriState.False,
            Padding = new Padding(6, 0, 6, 0)
        };

        dgv.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = CardSurface,
            ForeColor = TextPrimary,
            Font = FontSmall,
            SelectionBackColor = GridSelRow,
            SelectionForeColor = TextPrimary,
            Padding = new Padding(6, 2, 6, 2)
        };

        dgv.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = GridAltRow,
            ForeColor = TextPrimary,
            Font = FontSmall,
            SelectionBackColor = GridSelRow,
            SelectionForeColor = TextPrimary,
            Padding = new Padding(6, 2, 6, 2)
        };
    }

    private sealed class CorporateCardConfig(Color borderColor, Color? topAccentColor, Color? leftAccentColor)
    {
        public Color BorderColor { get; set; } = borderColor;
        public Color? TopAccentColor { get; set; } = topAccentColor;
        public Color? LeftAccentColor { get; set; } = leftAccentColor;
    }

    private static readonly ConditionalWeakTable<Panel, CorporateCardConfig> CardConfigs = new();

    /// <summary>Aplica bordes corporativos Cambiaso sobre un panel contenedor eliminando marcos negros Win32.</summary>
    public static void StyleCorporateCard(
        Panel panel,
        Color? topAccentColor = null,
        Color? leftAccentColor = null,
        Color? borderColor = null)
    {
        ArgumentNullException.ThrowIfNull(panel);
        panel.BorderStyle = BorderStyle.None;
        if (panel.BackColor == CanvasLight || panel.BackColor == SystemColors.Control)
        {
            panel.BackColor = CardSurface;
        }

        Color resolvedBorder = borderColor ?? CardBorder;
        if (CardConfigs.TryGetValue(panel, out CorporateCardConfig? existing))
        {
            existing.BorderColor = resolvedBorder;
            existing.TopAccentColor = topAccentColor;
            existing.LeftAccentColor = leftAccentColor;
            panel.Invalidate();
            return;
        }

        CorporateCardConfig cfg = new(resolvedBorder, topAccentColor, leftAccentColor);
        CardConfigs.Add(panel, cfg);
        panel.Paint += (_, e) =>
        {
            int w = Math.Max(1, panel.ClientSize.Width);
            int h = Math.Max(1, panel.ClientSize.Height);
            if (cfg.TopAccentColor is { } topC)
            {
                using SolidBrush bTop = new(topC);
                e.Graphics.FillRectangle(bTop, 0, 0, w, 3);
            }

            if (cfg.LeftAccentColor is { } leftC)
            {
                using SolidBrush bLeft = new(leftC);
                e.Graphics.FillRectangle(bLeft, 0, 0, 4, h);
            }

            using Pen p = new(cfg.BorderColor, 1f);
            e.Graphics.DrawRectangle(p, 0, 0, w - 1, h - 1);
        };
        panel.SizeChanged += (_, _) => panel.Invalidate();
    }

    /// <summary>Estiliza un contenedor de grilla con borde corporativo y quita el borde negro exterior del DataGridView.</summary>
    public static void StyleCorporateGridHost(Panel host, DataGridView dgv, Color? topAccent = null, Color? borderColor = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(dgv);
        StyleDataGridView(dgv);
        dgv.BorderStyle = BorderStyle.None;
        if (host.Padding == Padding.Empty)
        {
            host.Padding = new Padding(4, topAccent.HasValue ? 5 : 4, 4, 4);
        }

        StyleCorporateCard(host, topAccent ?? AccentBlue, null, borderColor ?? CardBorder);
    }

    /// <summary>Crea un contenedor autoajustable que envuelve controles y botones sin recortes horizontales.</summary>
    public static Panel BuildAutoWrapToolbar(
        Color? backColor = null,
        Color? borderColor = null,
        Color? topAccent = null,
        Padding? padding = null,
        params Control[] controls)
    {
        Panel host = new()
        {
            Dock = DockStyle.Top,
            BackColor = backColor ?? CardSurface,
            Padding = padding ?? new Padding(10, 6, 10, 6),
            Height = 42
        };
        StyleCorporateCard(host, topAccent, null, borderColor ?? CardBorder);

        FlowLayoutPanel flow = new()
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            AutoSize = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        flow.Controls.AddRange(controls);
        host.Controls.Add(flow);

        bool syncing = false;
        void SyncHeight()
        {
            if (syncing || host.IsDisposed || flow.Controls.Count == 0) return;
            syncing = true;
            try
            {
                int availW = Math.Max(220, host.ClientSize.Width - host.Padding.Horizontal);
                Size pref = flow.GetPreferredSize(new Size(availW, 0));
                int flowH = Math.Max(30, pref.Height + 2);
                int needed = flowH + host.Padding.Vertical + (topAccent.HasValue ? 2 : 0);
                if (host.Height != needed) host.Height = needed;
                Rectangle bounds = new(host.Padding.Left, host.Padding.Top, availW, flowH);
                if (flow.Bounds != bounds)
                {
                    flow.Bounds = bounds;
                    flow.PerformLayout();
                }
            }
            finally
            {
                syncing = false;
            }
        }

        host.HandleCreated += (_, _) => SyncHeight();
        host.SizeChanged += (_, _) => SyncHeight();
        host.Layout += (_, _) => SyncHeight();
        return host;
    }

    /// <summary>Aplica estilo tipográfico uniforme a cuadros de texto.</summary>
    public static void ApplyInputStyle(TextBox tb)
    {
        ArgumentNullException.ThrowIfNull(tb);
        tb.BorderStyle = BorderStyle.FixedSingle;
        if (!tb.ReadOnly) tb.BackColor = Color.White;
        tb.ForeColor = TextPrimary;
    }

    /// <summary>Genera barra inferior uniforme para diálogos con botones alineados a la derecha y borde superior corporativo.</summary>
    public static Panel CreateDialogFooter(params Button[] buttonsLeftToRight)
    {
        int maxBtnH = buttonsLeftToRight.Length > 0 ? buttonsLeftToRight.Max(b => b.Height) : 34;
        Panel footer = new()
        {
            Dock = DockStyle.Bottom,
            Height = maxBtnH + 22,
            BackColor = Color.White,
            Padding = new Padding(14, 10, 14, 10)
        };
        footer.Paint += (_, e) =>
        {
            using Pen divider = new(CardBorder, 1f);
            e.Graphics.DrawLine(divider, 0, 0, footer.Width, 0);
        };

        FlowLayoutPanel flow = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        for (int i = buttonsLeftToRight.Length - 1; i >= 0; i--)
        {
            Button btn = buttonsLeftToRight[i];
            btn.Margin = i == buttonsLeftToRight.Length - 1
                ? Padding.Empty
                : new Padding(0, 0, 8, 0);
            flow.Controls.Add(btn);
        }

        void SyncHeight()
        {
            int h = buttonsLeftToRight.Length > 0 ? buttonsLeftToRight.Max(b => b.Height) : 34;
            int needed = h + footer.Padding.Vertical;
            if (footer.Height != needed) footer.Height = needed;
        }

        footer.HandleCreated += (_, _) => SyncHeight();
        footer.DpiChangedAfterParent += (_, _) => SyncHeight();
        footer.Controls.Add(flow);
        return footer;
    }

    private static Bitmap? LoadEmbeddedImage(string resourceName)
    {
        Assembly asm = typeof(AppTheme).Assembly;
        using Stream? s = asm.GetManifestResourceStream(resourceName);
        if (s is null) return null;
        using MemoryStream copy = new();
        s.CopyTo(copy);
        copy.Position = 0;
        using Image loaded = Image.FromStream(copy);
        return new Bitmap(loaded);
    }

    public static Image LoadAppLogo() =>
        LoadEmbeddedImage("FirebirdTickets.Desktop.Assets.app_logo.png")
        ?? IconFactory.GetIcon(IconKind.Database, AccentGold, 48);

    public static Image LoadCambiasoWordmark() =>
        LoadEmbeddedImage("FirebirdTickets.Desktop.Assets.cambiaso_wordmark.png")
        ?? LoadAppLogo();

    public static Icon? LoadAppIcon()
    {
        Assembly asm = typeof(AppTheme).Assembly;
        using Stream? s = asm.GetManifestResourceStream("FirebirdTickets.Desktop.Assets.app_icon.ico");
        if (s is not null)
        {
            return new Icon(s);
        }

        string diskPath = Path.Combine(AppContext.BaseDirectory, "app_icon.ico");
        return File.Exists(diskPath) ? new Icon(diskPath) : null;
    }

    /// <summary>Configura un SplitContainer una vez que el formulario es visible para evitar fallos GDI+ durante Load.</summary>
    public static void AttachSafeSplitter(Form owner, SplitContainer split, int panel1Min, int panel2Min, double ratio, int? fixedDistance = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(split);

        bool initialized = false;
        void Apply(bool forceTarget)
        {
            if (owner.IsDisposed || split.IsDisposed || !split.IsHandleCreated || !owner.Visible)
            {
                return;
            }

            int p1 = Math.Max(0, panel1Min);
            int p2 = Math.Max(0, panel2Min);
            int maxBound = split.Width - p2 - split.SplitterWidth;
            if (maxBound < p1)
            {
                return;
            }

            if (split.Panel1MinSize != p1)
            {
                split.Panel1MinSize = p1;
            }

            if (split.Panel2MinSize != p2)
            {
                split.Panel2MinSize = p2;
            }

            if (forceTarget || split.SplitterDistance < p1 || split.SplitterDistance > maxBound)
            {
                int rawTarget = fixedDistance ?? (int)(split.Width * ratio);
                int clamped = Math.Clamp(rawTarget, p1, maxBound);
                if (split.SplitterDistance != clamped)
                {
                    split.SplitterDistance = clamped;
                }
            }
        }

        owner.Shown += (_, _) =>
        {
            if (initialized)
            {
                return;
            }

            initialized = true;
            Apply(forceTarget: true);
        };
        owner.SizeChanged += (_, _) =>
        {
            if (initialized)
            {
                Apply(forceTarget: false);
            }
        };
    }
}

/// <summary>Panel DataGridView con doble búfer habilitado para eliminar parpadeos al filtrar.</summary>
public sealed class DoubleBufferedGrid : DataGridView
{
    public DoubleBufferedGrid()
    {
        DoubleBuffered = true;
    }
}

/// <summary>Generador vectorial cacheado de iconos GDI+ de la interfaz.</summary>
public static class IconFactory
{
    private static readonly ConcurrentDictionary<(IconKind Kind, int Size, int Argb), Bitmap> Cache = new();

    public static Bitmap GetIcon(IconKind kind, Color color, int size = 16) =>
        Cache.GetOrAdd((kind, size, color.ToArgb()), key => Render(key.Kind, Color.FromArgb(key.Argb), key.Size));

    private static PointF P(float x, float y) => new(x, y);

    private static Bitmap Render(IconKind kind, Color color, int size)
    {
        Bitmap bmp = new(size, size);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float u = size / 16f;
        using Pen pen = new(color, Math.Max(1.4f, 1.6f * u))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        using SolidBrush brush = new(color);

        switch (kind)
        {
            case IconKind.Search:
                g.DrawEllipse(pen, 2.2f * u, 2.2f * u, 8.5f * u, 8.5f * u);
                g.DrawLine(pen, 9.5f * u, 9.5f * u, 13.8f * u, 13.8f * u);
                break;

            case IconKind.Plus:
                g.DrawEllipse(pen, 2 * u, 2 * u, 12 * u, 12 * u);
                g.DrawLine(pen, 8 * u, 4.8f * u, 8 * u, 11.2f * u);
                g.DrawLine(pen, 4.8f * u, 8 * u, 11.2f * u, 8 * u);
                break;

            case IconKind.Clone:
                g.DrawRectangle(pen, 5 * u, 5 * u, 8.5f * u, 8.8f * u);
                g.DrawLines(pen, [P(3 * u, 10.5f * u), P(2.2f * u, 10.5f * u), P(2.2f * u, 2.2f * u), P(10.5f * u, 2.2f * u), P(10.5f * u, 4.8f * u)]);
                break;

            case IconKind.Edit:
                g.DrawPolygon(pen, [P(2.5f * u, 13.5f * u), P(3.5f * u, 10 * u), P(11 * u, 2.5f * u), P(13.5f * u, 5 * u), P(6 * u, 12.5f * u)]);
                break;

            case IconKind.Save:
                g.DrawPolygon(pen, [P(2.2f * u, 2.2f * u), P(11.5f * u, 2.2f * u), P(13.8f * u, 4.5f * u), P(13.8f * u, 13.8f * u), P(2.2f * u, 13.8f * u)]);
                g.DrawRectangle(pen, 4.8f * u, 2.2f * u, 5.2f * u, 4 * u);
                g.DrawRectangle(pen, 4.5f * u, 9 * u, 7 * u, 4.8f * u);
                break;

            case IconKind.Play:
                g.FillPolygon(brush, [P(4 * u, 2.5f * u), P(13 * u, 8 * u), P(4 * u, 13.5f * u)]);
                break;

            case IconKind.Trash:
                g.DrawLine(pen, 2.5f * u, 4.2f * u, 13.5f * u, 4.2f * u);
                g.DrawRectangle(pen, 6 * u, 2 * u, 4 * u, 2.2f * u);
                g.DrawPolygon(pen, [P(3.8f * u, 4.2f * u), P(12.2f * u, 4.2f * u), P(11.4f * u, 14 * u), P(4.6f * u, 14 * u)]);
                g.DrawLine(pen, 6.8f * u, 6.6f * u, 6.8f * u, 11.8f * u);
                g.DrawLine(pen, 9.2f * u, 6.6f * u, 9.2f * u, 11.8f * u);
                break;

            case IconKind.Ban:
                g.DrawEllipse(pen, 2.2f * u, 2.2f * u, 11.6f * u, 11.6f * u);
                g.DrawLine(pen, 4.2f * u, 11.8f * u, 11.8f * u, 4.2f * u);
                break;

            case IconKind.Check:
                g.DrawLines(pen, [P(2.5f * u, 8.5f * u), P(6.2f * u, 12.2f * u), P(13.5f * u, 4 * u)]);
                break;

            case IconKind.Close:
                g.DrawLine(pen, 3.2f * u, 3.2f * u, 12.8f * u, 12.8f * u);
                g.DrawLine(pen, 12.8f * u, 3.2f * u, 3.2f * u, 12.8f * u);
                break;

            case IconKind.Refresh:
                g.DrawArc(pen, 2.5f * u, 2.5f * u, 11 * u, 11 * u, 30, 290);
                g.FillPolygon(brush, [P(12.5f * u, 2.5f * u), P(14 * u, 6 * u), P(10.5f * u, 5.5f * u)]);
                break;

            case IconKind.Settings:
                g.DrawEllipse(pen, 5.6f * u, 5.6f * u, 4.8f * u, 4.8f * u);
                g.DrawEllipse(pen, 3.3f * u, 3.3f * u, 9.4f * u, 9.4f * u);
                for (int i = 0; i < 8; i++)
                {
                    double rad = i * Math.PI / 4.0;
                    float cos = (float)Math.Cos(rad);
                    float sin = (float)Math.Sin(rad);
                    g.DrawLine(pen, (8f + 4.7f * cos) * u, (8f + 4.7f * sin) * u, (8f + 6.5f * cos) * u, (8f + 6.5f * sin) * u);
                }
                break;

            case IconKind.Database:
                g.DrawEllipse(pen, 2.5f * u, 2 * u, 11 * u, 4 * u);
                g.DrawLine(pen, 2.5f * u, 4 * u, 2.5f * u, 12 * u);
                g.DrawLine(pen, 13.5f * u, 4 * u, 13.5f * u, 12 * u);
                g.DrawArc(pen, 2.5f * u, 6 * u, 11 * u, 4 * u, 0, 180);
                g.DrawArc(pen, 2.5f * u, 10 * u, 11 * u, 4 * u, 0, 180);
                break;

            case IconKind.TicketPdf:
                g.DrawRectangle(pen, 2.5f * u, 2 * u, 11 * u, 12 * u);
                g.FillRectangle(brush, 4 * u, 3.8f * u, 8 * u, 2.4f * u);
                g.DrawLine(pen, 4.2f * u, 8.6f * u, 11.8f * u, 8.6f * u);
                g.DrawLine(pen, 4.2f * u, 11.2f * u, 9.5f * u, 11.2f * u);
                break;

            case IconKind.Printer:
                g.DrawRectangle(pen, 4 * u, 2 * u, 8 * u, 3.5f * u);
                g.DrawRectangle(pen, 2 * u, 5.5f * u, 12 * u, 5.5f * u);
                g.DrawRectangle(pen, 4.2f * u, 9 * u, 7.6f * u, 5 * u);
                g.DrawLine(pen, 5.6f * u, 11.6f * u, 10.4f * u, 11.6f * u);
                break;

            case IconKind.ZoomIn:
                g.DrawEllipse(pen, 2.5f * u, 2.5f * u, 8.5f * u, 8.5f * u);
                g.DrawLine(pen, 9.8f * u, 9.8f * u, 13.8f * u, 13.8f * u);
                g.DrawLine(pen, 6.8f * u, 4.6f * u, 6.8f * u, 8.9f * u);
                g.DrawLine(pen, 4.6f * u, 6.8f * u, 8.9f * u, 6.8f * u);
                break;

            case IconKind.ZoomOut:
                g.DrawEllipse(pen, 2.5f * u, 2.5f * u, 8.5f * u, 8.5f * u);
                g.DrawLine(pen, 9.8f * u, 9.8f * u, 13.8f * u, 13.8f * u);
                g.DrawLine(pen, 4.6f * u, 6.8f * u, 8.9f * u, 6.8f * u);
                break;

            case IconKind.FitWidth:
                g.DrawRectangle(pen, 2 * u, 2.8f * u, 12 * u, 10.4f * u);
                g.DrawLine(pen, 4.2f * u, 8 * u, 11.8f * u, 8 * u);
                g.DrawLines(pen, [P(5.9f * u, 6.3f * u), P(4.2f * u, 8 * u), P(5.9f * u, 9.7f * u)]);
                g.DrawLines(pen, [P(10.1f * u, 6.3f * u), P(11.8f * u, 8 * u), P(10.1f * u, 9.7f * u)]);
                break;

            case IconKind.Swap:
                g.DrawLine(pen, 3 * u, 5.5f * u, 13 * u, 5.5f * u);
                g.DrawLines(pen, [P(10 * u, 3 * u), P(13 * u, 5.5f * u), P(10 * u, 8 * u)]);
                g.DrawLine(pen, 3 * u, 10.5f * u, 13 * u, 10.5f * u);
                g.DrawLines(pen, [P(6 * u, 8 * u), P(3 * u, 10.5f * u), P(6 * u, 13 * u)]);
                break;

            case IconKind.Clock:
                g.DrawEllipse(pen, 2 * u, 2 * u, 12 * u, 12 * u);
                g.DrawLine(pen, 8 * u, 4.5f * u, 8 * u, 8.2f * u);
                g.DrawLine(pen, 8 * u, 8.2f * u, 10.8f * u, 10 * u);
                break;

            case IconKind.OpenExternal:
                g.DrawLines(pen, [P(7 * u, 3 * u), P(2.8f * u, 3 * u), P(2.8f * u, 13.2f * u), P(13 * u, 13.2f * u), P(13 * u, 9 * u)]);
                g.DrawLine(pen, 8 * u, 8 * u, 13.5f * u, 2.5f * u);
                g.DrawLines(pen, [P(9.5f * u, 2.5f * u), P(13.5f * u, 2.5f * u), P(13.5f * u, 6.5f * u)]);
                break;

            case IconKind.Users:
                g.DrawEllipse(pen, 4.5f * u, 2.4f * u, 5.2f * u, 5.2f * u);
                g.DrawArc(pen, 2 * u, 8.8f * u, 10.2f * u, 5.4f * u, 180, 180);
                g.DrawLine(pen, 11.8f * u, 6.2f * u, 14.4f * u, 6.2f * u);
                g.DrawLine(pen, 13.1f * u, 4.9f * u, 13.1f * u, 7.5f * u);
                break;
        }

        return bmp;
    }
}
