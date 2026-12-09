using GestionScrap.Desktop.Theme;
using GestionScrap.Domain.Entities;

namespace GestionScrap.Desktop.Controls;

/// <summary>
/// Barra universal de checkboxes para elegir qué campos se muestran y exportan en el Ticket PDF/Visual.
/// Calcula automáticamente su altura según el ancho disponible evitando recortes de botones al envolver filas.
/// </summary>
public sealed class TicketDisplayOptionsBar : Panel
{
    private readonly ToolTip _tip = new();
    private readonly FlowLayoutPanel _flow = new()
    {
        WrapContents = true,
        FlowDirection = FlowDirection.LeftToRight,
        AutoSize = false,
        Margin = Padding.Empty
    };
    private readonly CheckBox _chkPatente = MakeCheck("Patente");
    private readonly CheckBox _chkCliente = MakeCheck("Cliente");
    private readonly CheckBox _chkProducto = MakeCheck("Producto");
    private readonly CheckBox _chkFardos = MakeCheck("Fardos");
    private readonly CheckBox _chkGuia = MakeCheck("Guía");
    private readonly CheckBox _chkRuta = MakeCheck("Ruta");
    private readonly CheckBox _chkChofer = MakeCheck("Chofer");
    private readonly CheckBox _chkEstado = MakeCheck("Estado/ERP");
    private readonly CheckBox _chkPesos = MakeCheck("Bruto/Tara/Neto");
    private readonly CheckBox _chkFechas = MakeCheck("Fechas/Horas");
    private readonly CheckBox _chkOperadores = MakeCheck("Operadores");
    private readonly CheckBox _chkObs = MakeCheck("Observaciones");
    private readonly CheckBox _chkFirmas = MakeCheck("Firmas");
    private bool _suppress;
    private bool _updatingLayout;

    public event EventHandler? OptionsChanged;

    public TicketDisplayOptionsBar()
    {
        Dock = DockStyle.Top;
        Height = 68;
        BackColor = Color.FromArgb(248, 250, 252);
        Padding = new Padding(8, 4, 8, 6);
        Paint += (_, e) =>
        {
            using Pen p = new(AppTheme.CardBorder, 1f);
            e.Graphics.DrawLine(p, 0, Height - 1, Width, Height - 1);
        };

        Label lbl = new()
        {
            Text = "Datos en Ticket:",
            Font = AppTheme.FontSmallBold,
            ForeColor = AppTheme.SidebarDark,
            AutoSize = true,
            Margin = new Padding(0, 5, 6, 3),
            UseMnemonic = false
        };

        Button btnAll = AppTheme.CreateButton("Todos", IconKind.Check, ButtonVariant.Secondary,
            (_, _) => ApplyPreset(TicketDisplayOptions.CreateAllVisible()), "Mostrar todos los campos en el Ticket PDF", _tip, 76, 28, AppTheme.FontButtonCompact);
        Button btnMin = AppTheme.CreateButton("Esencial", IconKind.Layers, ButtonVariant.Secondary,
            (_, _) => ApplyPreset(TicketDisplayOptions.CreateMinimal()), "Dejar solo los campos esenciales del Ticket PDF", _tip, 84, 28, AppTheme.FontButtonCompact);
        btnAll.Margin = new Padding(4, 1, 4, 2);
        btnMin.Margin = new Padding(0, 1, 2, 2);

        _flow.Controls.Add(lbl);
        foreach (CheckBox chk in AllCheckBoxes())
        {
            chk.CheckedChanged += (_, _) =>
            {
                if (!_suppress)
                {
                    OptionsChanged?.Invoke(this, EventArgs.Empty);
                }
            };
            _flow.Controls.Add(chk);
        }

        _flow.Controls.Add(btnAll);
        _flow.Controls.Add(btnMin);
        Controls.Add(_flow);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        SyncFlowBoundsAndHeight();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        SyncFlowBoundsAndHeight();
    }

    private void SyncFlowBoundsAndHeight()
    {
        if (_updatingLayout || IsDisposed || _flow.Controls.Count == 0)
        {
            return;
        }

        _updatingLayout = true;
        try
        {
            int availW = Math.Max(260, ClientSize.Width - Padding.Horizontal);
            Size pref = _flow.GetPreferredSize(new Size(availW, 0));
            int flowH = Math.Max(34, pref.Height + 4);
            int targetBarH = flowH + Padding.Vertical + 2;

            if (Height != targetBarH)
            {
                Height = targetBarH;
            }

            Rectangle nextBounds = new(Padding.Left, Padding.Top, availW, flowH);
            if (_flow.Bounds != nextBounds)
            {
                _flow.Bounds = nextBounds;
                _flow.PerformLayout();
            }
        }
        finally
        {
            _updatingLayout = false;
        }
    }

    public void LoadFromOptions(TicketDisplayOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _suppress = true;
        _chkPatente.Checked = options.MostrarPatenteAcoplado;
        _chkCliente.Checked = options.MostrarCliente;
        _chkProducto.Checked = options.MostrarProducto;
        _chkFardos.Checked = options.MostrarFardos;
        _chkGuia.Checked = options.MostrarGuia;
        _chkRuta.Checked = options.MostrarRuta;
        _chkChofer.Checked = options.MostrarChofer;
        _chkEstado.Checked = options.MostrarEstadoReferencia;
        _chkPesos.Checked = options.MostrarPesosColumna;
        _chkFechas.Checked = options.MostrarEntradaSalida;
        _chkOperadores.Checked = options.MostrarOperadores;
        _chkObs.Checked = options.MostrarObservaciones;
        _chkFirmas.Checked = options.MostrarFirmas;
        _suppress = false;
    }

    public TicketDisplayOptions BuildOptions() => new()
    {
        MostrarPatenteAcoplado = _chkPatente.Checked,
        MostrarCliente = _chkCliente.Checked,
        MostrarProducto = _chkProducto.Checked,
        MostrarFardos = _chkFardos.Checked,
        MostrarGuia = _chkGuia.Checked,
        MostrarRuta = _chkRuta.Checked,
        MostrarChofer = _chkChofer.Checked,
        MostrarBascula = _chkPatente.Checked,
        MostrarEstadoReferencia = _chkEstado.Checked,
        MostrarPesosColumna = _chkPesos.Checked,
        MostrarEntradaSalida = _chkFechas.Checked,
        MostrarOperadores = _chkOperadores.Checked,
        MostrarObservaciones = _chkObs.Checked,
        MostrarFirmas = _chkFirmas.Checked
    };

    private void ApplyPreset(TicketDisplayOptions preset)
    {
        LoadFromOptions(preset);
        OptionsChanged?.Invoke(this, EventArgs.Empty);
    }

    private CheckBox[] AllCheckBoxes() =>
    [
        _chkPatente,
        _chkCliente,
        _chkProducto,
        _chkFardos,
        _chkGuia,
        _chkRuta,
        _chkChofer,
        _chkEstado,
        _chkPesos,
        _chkFechas,
        _chkOperadores,
        _chkObs,
        _chkFirmas
    ];

    private static CheckBox MakeCheck(string text) => new()
    {
        Text = text,
        Checked = true,
        AutoSize = true,
        Font = AppTheme.FontSmall,
        ForeColor = AppTheme.TextPrimary,
        Margin = new Padding(0, 4, 8, 2),
        UseMnemonic = false
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tip.Dispose();
        }

        base.Dispose(disposing);
    }
}
