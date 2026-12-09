using FirebirdTickets.Core.Interfaces;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Core.Services;
using FirebirdTickets.Desktop.Theme;

namespace FirebirdTickets.Desktop.Dialogs;

/// <summary>Diálogo rápido para crear un Cliente o Producto faltante directamente en Firebird.</summary>
public sealed class QuickCatalogDialog : Form
{
    private readonly IFirebirdTicketRepository _repo;
    private readonly FirebirdEndpointConfig _endpoint;
    private readonly bool _isCliente;
    private readonly TextBox _txtCode = new() { Width = 200 };
    private readonly TextBox _txtName = new() { Width = 280 };
    private readonly TextBox _txtExtra1 = new() { Width = 280 };
    private readonly TextBox _txtExtra2 = new() { Width = 200 };
    private readonly TextBox _txtGiro = new() { Width = 280 };
    private readonly TextBox _txtTelefono = new() { Width = 200 };
    private readonly TextBox _txtFax = new() { Width = 200 };
    private readonly ToolTip _tip = new();

    public CatalogClienteItem? CreatedCliente { get; private set; }
    public CatalogProductoItem? CreatedProducto { get; private set; }

    public QuickCatalogDialog(IFirebirdTicketRepository repo, FirebirdEndpointConfig endpoint, bool isCliente)
    {
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        _endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        _isCliente = isCliente;

        Text = isCliente
            ? $"Nuevo Cliente Directo en Firebird ({endpoint.Plant.ToShortTitle()})"
            : $"Nuevo Producto / Material en Firebird ({endpoint.Plant.ToShortTitle()})";
        Icon = AppTheme.LoadAppIcon();
        Width = 490;
        Height = isCliente ? 405 : 265;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = AppTheme.CanvasLight;

        TableLayoutPanel tbl = new() { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 2 };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        if (isCliente)
        {
            AddRow(tbl, 0, "RUT (ej. 76123456-7):", _txtCode);
            AddRow(tbl, 1, "Razón Social:", _txtName);
            AddRow(tbl, 2, "Giro:", _txtGiro);
            AddRow(tbl, 3, "Dirección:", _txtExtra1);
            AddRow(tbl, 4, "Ciudad:", _txtExtra2);
            AddRow(tbl, 5, "Teléfono:", _txtTelefono);
            AddRow(tbl, 6, "Fax:", _txtFax);
        }
        else
        {
            AddRow(tbl, 0, "Código Producto:", _txtCode);
            AddRow(tbl, 1, "Descripción Material:", _txtName);
            _txtExtra1.Text = "KG";
            AddRow(tbl, 2, "Unidad Medida:", _txtExtra1);
        }

        Panel footer = new() { Dock = DockStyle.Bottom, Height = 52, BackColor = Color.White, Padding = new Padding(14, 9, 14, 9) };
        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        Button btnSave = AppTheme.CreateButton("Grabar en Firebird", IconKind.Save, AppTheme.ButtonVariant.Success, (_, _) => _ = SaveAsync(), "Insertar o actualizar registro de catálogo en Firebird", _tip, 150, 32);
        Button btnCancel = AppTheme.CreateButton("Cancelar", IconKind.Close, AppTheme.ButtonVariant.Secondary, (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }, "Cerrar sin guardar", _tip, 92, 32);

        flow.Controls.AddRange([btnCancel, btnSave]);
        footer.Controls.Add(flow);

        Controls.Add(tbl);
        Controls.Add(footer);
    }

    private static void AddRow(TableLayoutPanel tbl, int row, string label, Control ctl)
    {
        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        Label lbl = new() { Text = label, Font = AppTheme.FontSmallBold, AutoSize = true, Margin = new Padding(0, 8, 6, 4) };
        ctl.Margin = new Padding(0, 4, 0, 4);
        tbl.Controls.Add(lbl, 0, row);
        tbl.Controls.Add(ctl, 1, row);
    }

    private async Task SaveAsync()
    {
        string code = _txtCode.Text.Trim();
        string name = _txtName.Text.Trim();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "Complete Código/RUT y Nombre/Descripción.", "Validación", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        UseWaitCursor = true;
        try
        {
            if (_isCliente)
            {
                (bool valid, string body, string dv, string formatted, string err) = ChileanIdentifiers.ValidateRut(code);
                if (!valid)
                {
                    MessageBox.Show(this, err, "RUT Inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                CatalogClienteItem cli = new(
                    body,
                    dv,
                    formatted,
                    name.ToUpperInvariant(),
                    _txtExtra1.Text.Trim(),
                    _txtExtra2.Text.Trim(),
                    _txtGiro.Text.Trim(),
                    string.Empty,
                    _txtTelefono.Text.Trim(),
                    _txtFax.Text.Trim());
                CatalogClienteItem saved = await _repo.UpsertClienteAsync(_endpoint, cli, 0).ConfigureAwait(true);
                CreatedCliente = saved;
            }
            else
            {
                string unit = string.IsNullOrWhiteSpace(_txtExtra1.Text) ? "KG" : _txtExtra1.Text.Trim().ToUpperInvariant();
                CatalogProductoItem prod = new(code.ToUpperInvariant(), name.ToUpperInvariant(), unit);
                await _repo.UpsertQuickCatalogAsync(_endpoint, null, prod).ConfigureAwait(true);
                CreatedProducto = prod;
            }

            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"No fue posible guardar el catálogo en Firebird:\n{ex.Message}", "Error Firebird", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (!IsDisposed) UseWaitCursor = false;
        }
    }
}
