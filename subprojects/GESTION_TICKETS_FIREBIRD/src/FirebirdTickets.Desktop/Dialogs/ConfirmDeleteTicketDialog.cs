using System.Globalization;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Desktop.Theme;

namespace FirebirdTickets.Desktop.Dialogs;

/// <summary>Diálogo de confirmación estricta para eliminar físicamente un Ticket directamente de Firebird.</summary>
public sealed class ConfirmDeleteTicketDialog : Form
{
    private readonly long _folio;
    private readonly TextBox _txtConfirmFolio = new() { Width = 140, Font = AppTheme.FontMonoBold };
    private readonly CheckBox _chkAdjustCounter = new()
    {
        Text = "Si era el último Folio generado, retroceder correlativo (DBFOLIOS / PARAMETROS)",
        Checked = true,
        AutoSize = true,
        Font = AppTheme.FontSmall
    };
    private readonly Button _btnDelete;
    private readonly ToolTip _tip = new();

    public ConfirmDeleteTicketDialog(FirebirdEndpointConfig endpoint, TicketPesajeRecord ticket)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(ticket);
        _folio = ticket.Folio;

        Text = $"Eliminar Físicamente Folio {ticket.FolioFormateado} en Firebird";
        Icon = AppTheme.LoadAppIcon();
        Width = 560;
        Height = 360;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = AppTheme.CanvasLight;

        Panel top = new() { Dock = DockStyle.Top, Height = 46, BackColor = AppTheme.AccentRed, Padding = new Padding(14, 0, 14, 0) };
        Label lblTop = new()
        {
            Dock = DockStyle.Fill,
            Text = $"ADVERTENCIA: Eliminación física irreversible en {ticket.TablaFirebirdTexto}",
            Font = AppTheme.FontSection,
            ForeColor = Color.White,
            TextAlign = ContentAlignment.MiddleLeft
        };
        top.Controls.Add(lblTop);

        Panel body = new() { Dock = DockStyle.Fill, Padding = new Padding(14) };
        AppTheme.ApplyInputStyle(_txtConfirmFolio);

        Panel infoCard = new() { Dock = DockStyle.Top, Height = 122, BackColor = Color.White, Padding = new Padding(12, 10, 12, 8) };
        AppTheme.StyleCorporateCard(infoCard, null, AppTheme.AccentRed, AppTheme.CardBorder);

        Label lblInfo = new()
        {
            Dock = DockStyle.Fill,
            Font = AppTheme.FontBody,
            ForeColor = AppTheme.TextPrimary,
            Text =
                $"Base Remota : {endpoint.Nombre}\r\n" +
                $"Folio       : {ticket.FolioFormateado} ({ticket.EstadoTexto})\r\n" +
                $"Patente     : {ticket.PatenteConAcoplado}\r\n" +
                $"Cliente     : {ticket.ClienteResumen}\r\n" +
                $"Pesos (kg)  : Bruto {ticket.PesoBrutoKg:N0} · Tara {ticket.PesoTaraKg:N0} · Neto {ticket.PesoNetoKg:N0}"
        };
        infoCard.Controls.Add(lblInfo);

        Label lblPrompt = new()
        {
            Dock = DockStyle.Top,
            Height = 32,
            Padding = new Padding(0, 8, 0, 0),
            Text = $"Para confirmar el DELETE definitivo en Firebird, escriba exactamente el Folio ({_folio}):",
            Font = AppTheme.FontSmallBold,
            ForeColor = AppTheme.TextPrimary
        };

        FlowLayoutPanel confirmRow = new() { Dock = DockStyle.Top, Height = 36, FlowDirection = FlowDirection.LeftToRight };
        confirmRow.Controls.Add(_txtConfirmFolio);

        Panel chkPanel = new() { Dock = DockStyle.Top, Height = 34, Padding = new Padding(0, 6, 0, 0) };
        _chkAdjustCounter.Dock = DockStyle.Fill;
        chkPanel.Controls.Add(_chkAdjustCounter);

        body.Controls.Add(chkPanel);
        body.Controls.Add(confirmRow);
        body.Controls.Add(lblPrompt);
        body.Controls.Add(infoCard);

        _btnDelete = AppTheme.CreateButton("Eliminar Definitivamente", IconKind.Trash, AppTheme.ButtonVariant.Danger, (_, _) =>
        {
            DialogResult = DialogResult.OK;
            Close();
        }, "Ejecutar DELETE en Firebird", _tip, 195, 34);
        _btnDelete.Enabled = false;

        Button btnCancel = AppTheme.CreateButton("Cancelar", IconKind.Close, AppTheme.ButtonVariant.Secondary, (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }, "Cancelar eliminación", _tip, 95, 34);

        Panel footer = AppTheme.CreateDialogFooter(btnCancel, _btnDelete);

        _txtConfirmFolio.TextChanged += (_, _) =>
        {
            string raw = _txtConfirmFolio.Text.Trim().TrimStart('0');
            string expected = _folio.ToString(CultureInfo.InvariantCulture);
            _btnDelete.Enabled = string.Equals(raw, expected, StringComparison.Ordinal);
        };

        Controls.Add(body);
        Controls.Add(top);
        Controls.Add(footer);
    }

    public bool AdjustCounterIfLast => _chkAdjustCounter.Checked;
}
