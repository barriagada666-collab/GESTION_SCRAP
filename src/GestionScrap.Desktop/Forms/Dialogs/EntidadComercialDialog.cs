using GestionScrap.Desktop.Controls;
using GestionScrap.Desktop.Theme;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.ValueObjects;

namespace GestionScrap.Desktop.Forms.Dialogs;

/// <summary>
/// Diálogo CRM unificado para crear o editar Clientes, Proveedores o Ambos por RUT sin duplicación.
/// </summary>
public sealed class EntidadComercialDialog : Form
{
    private readonly TextBox _txtRut = new() { Dock = DockStyle.Fill };
    private readonly TextBox _txtRazonSocial = new() { Dock = DockStyle.Fill };
    private readonly TextBox _txtNombreComercial = new() { Dock = DockStyle.Fill };
    private readonly CheckBox _chkCliente = new() { Text = "Es Cliente", AutoSize = true, Checked = true, Font = AppTheme.FontBodyBold };
    private readonly CheckBox _chkProveedor = new() { Text = "Es Proveedor", AutoSize = true, Checked = true, Font = AppTheme.FontBodyBold };
    private readonly CheckBox _chkActivo = new() { Text = "Entidad Activa", AutoSize = true, Checked = true, Font = AppTheme.FontBodyBold };
    private readonly TextBox _txtGiro = new() { Dock = DockStyle.Fill };
    private readonly TextBox _txtDireccion = new() { Dock = DockStyle.Fill };
    private readonly TextBox _txtComuna = new() { Dock = DockStyle.Fill };
    private readonly TextBox _txtCiudad = new() { Dock = DockStyle.Fill };
    private readonly TextBox _txtContacto = new() { Dock = DockStyle.Fill };
    private readonly TextBox _txtTelefono = new() { Dock = DockStyle.Fill };
    private readonly TextBox _txtFax = new() { Dock = DockStyle.Fill };
    private readonly TextBox _txtCasilla = new() { Dock = DockStyle.Fill };
    private readonly TextBox _txtEmail = new() { Dock = DockStyle.Fill };
    private readonly TextBox _txtCondicion = new() { Dock = DockStyle.Fill };
    private readonly ComboBox _cmbPlanta = new() { Dock = DockStyle.Fill };
    private readonly CheckBox _chkSyncFirebird = new() { Text = "Sincronizar con BD Firebird (DBCLIENTES / CLI_PROV)", AutoSize = true, Checked = false, Font = AppTheme.FontSmallBold };
    private readonly TextBox _txtObservaciones = new() { Dock = DockStyle.Fill, Multiline = true, Height = 58, ScrollBars = ScrollBars.Vertical };

    private readonly bool _isEdit;

    public Cliente? ResultEntity { get; private set; }
    public bool SincronizarConFirebird => _chkSyncFirebird.Visible && _chkSyncFirebird.Checked;

    public EntidadComercialDialog(Cliente? existing = null, bool showFirebirdSyncOption = false)
    {
        _isEdit = existing is not null;

        Text = _isEdit ? $"Editar Entidad CRM · {existing!.RutFormateado}" : "Nueva Entidad Comercial CRM (Cliente / Proveedor)";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(730, showFirebirdSyncOption ? 672 : 636);
        BackColor = AppTheme.CanvasLight;
        Icon = AppTheme.LoadAppIcon();

        Panel header = new()
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = AppTheme.HeaderDark,
            Padding = new Padding(16, 0, 16, 2)
        };
        header.Paint += (_, e) =>
        {
            using SolidBrush gold = new(AppTheme.AccentGold);
            e.Graphics.FillRectangle(gold, 0, header.Height - 2, header.Width, 2);
        };
        header.Controls.Add(new Label
        {
            Text = _isEdit
                ? $"EDITAR FICHA CLIENTE / PROVEEDOR · {existing!.RutFormateado}"
                : "CREAR NUEVO CLIENTE / PROVEEDOR (CRM ÚNICO POR RUT)",
            Font = AppTheme.FontSection,
            ForeColor = Color.White,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        });

        foreach (TextBox tb in new[] { _txtRut, _txtRazonSocial, _txtNombreComercial, _txtGiro, _txtDireccion, _txtComuna, _txtCiudad, _txtContacto, _txtTelefono, _txtFax, _txtCasilla, _txtEmail, _txtCondicion, _txtObservaciones })
        {
            AppTheme.ApplyInputStyle(tb);
        }

        _txtRut.PlaceholderText = "Ej: 76218764-7";
        _txtCondicion.PlaceholderText = "Ej: Pago 30 días / Retiro planta";
        _chkSyncFirebird.Visible = showFirebirdSyncOption;
        _chkSyncFirebird.Checked = showFirebirdSyncOption;
        UiHelpers.PopulatePlantaFilterCombo(_cmbPlanta);

        if (existing is not null)
        {
            _txtRut.Text = existing.RutFormateado;
            _txtRut.ReadOnly = true;
            _txtRazonSocial.Text = existing.RazonSocial;
            _txtNombreComercial.Text = existing.NombreComercial;
            _chkCliente.Checked = existing.EsCliente;
            _chkProveedor.Checked = existing.EsProveedor;
            _chkActivo.Checked = existing.Activo;
            _txtGiro.Text = existing.Giro;
            _txtDireccion.Text = existing.Direccion;
            _txtComuna.Text = existing.Comuna;
            _txtCiudad.Text = existing.Ciudad;
            _txtContacto.Text = existing.ContactoNombre;
            _txtTelefono.Text = existing.Telefono;
            _txtFax.Text = existing.Fax;
            _txtCasilla.Text = existing.Casilla;
            _txtEmail.Text = existing.Email;
            _txtCondicion.Text = existing.CondicionComercial;
            _txtObservaciones.Text = existing.Observaciones;

            UiHelpers.SelectNullablePlanta(_cmbPlanta, existing.PlantaAsociada);
        }

        Panel formHost = new() { Dock = DockStyle.Fill, Padding = new Padding(12), BackColor = AppTheme.CanvasLight };
        Panel formCard = new() { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(12, 10, 12, 8) };
        AppTheme.StyleCorporateCard(formCard, AppTheme.AccentBlue, null, AppTheme.CardBorder);

        TableLayoutPanel form = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 11,
            Padding = new Padding(4, 4, 4, 4),
            AutoScroll = true
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        FlowLayoutPanel roleRow = new() { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _chkCliente.Margin = new Padding(0, 4, 14, 0);
        _chkProveedor.Margin = new Padding(0, 4, 14, 0);
        _chkActivo.Margin = new Padding(0, 4, 0, 0);
        roleRow.Controls.AddRange([_chkCliente, _chkProveedor, _chkActivo]);

        Control rutInput = _txtRut;
        if (!_isEdit)
        {
            Panel rutWrap = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
            Button btnFmtRut = AppTheme.CreateButton("Calc. DV", IconKind.Check, ButtonVariant.Secondary, (_, _) => FormatRutWithDv(),
                "Calcular dígito verificador y formatear RUT chileno", null, 88, 28, AppTheme.FontButtonCompact);
            btnFmtRut.Dock = DockStyle.Right;
            _txtRut.Dock = DockStyle.Fill;
            _txtRut.Margin = Padding.Empty;
            rutWrap.Controls.Add(_txtRut);
            rutWrap.Controls.Add(btnFmtRut);
            rutInput = rutWrap;
        }

        AddRow(form, 0, "RUT *:", rutInput, "Planta Asoc.:", _cmbPlanta);
        AddSpanRow(form, 1, "Roles / Estado:", roleRow);
        AddSpanRow(form, 2, "Razón Social *:", _txtRazonSocial);
        AddRow(form, 3, "Nombre Com.:", _txtNombreComercial, "Giro:", _txtGiro);
        AddSpanRow(form, 4, "Dirección:", _txtDireccion);
        AddRow(form, 5, "Comuna:", _txtComuna, "Ciudad:", _txtCiudad);
        AddRow(form, 6, "Teléfono:", _txtTelefono, "Fax:", _txtFax);
        AddRow(form, 7, "Contacto:", _txtContacto, "Casilla:", _txtCasilla);
        AddRow(form, 8, "Email:", _txtEmail, "Cond. Com.:", _txtCondicion);
        AddSpanRow(form, 9, "Observaciones:", _txtObservaciones, 60);
        if (showFirebirdSyncOption)
        {
            AddSpanRow(form, 10, "Firebird Sync:", _chkSyncFirebird, 32);
        }

        formCard.Controls.Add(form);
        formHost.Controls.Add(formCard);

        Button btnCancel = AppTheme.CreateButton("Cancelar", IconKind.Close, ButtonVariant.Secondary, null, null, null, 0, 34);
        btnCancel.DialogResult = DialogResult.Cancel;
        Button btnSave = AppTheme.CreateButton("Guardar Entidad", IconKind.Save, ButtonVariant.Success, (_, _) => OnSave(), null, null, 0, 34);
        Panel footer = AppTheme.CreateDialogFooter(btnCancel, btnSave);

        AcceptButton = btnSave;
        CancelButton = btnCancel;
        Controls.Add(formHost);
        Controls.Add(header);
        Controls.Add(footer);
    }

    private void FormatRutWithDv()
    {
        string raw = _txtRut.Text.Trim();
        int dash = raw.IndexOf('-');
        string digits = new([.. (dash > 0 ? raw[..dash] : raw).Where(char.IsDigit)]);
        if (digits.Length < 5)
        {
            MessageBox.Show(this, "Ingrese al menos 5 dígitos numéricos del RUT para calcular el dígito verificador.", "Calcular DV", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _txtRut.Focus();
            return;
        }

        string dv = RutChileno.ComputeDv(digits);
        _txtRut.Text = $"{digits}-{dv}";
    }

    private static Label MkLabel(string text) => new()
    {
        Text = text,
        Font = AppTheme.FontBodyBold,
        ForeColor = AppTheme.TextPrimary,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft
    };

    private static void AddRow(TableLayoutPanel t, int row, string l1, Control c1, string l2, Control c2)
    {
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        t.Controls.Add(MkLabel(l1), 0, row);
        c1.Margin = new Padding(0, 4, 12, 4);
        t.Controls.Add(c1, 1, row);
        t.Controls.Add(MkLabel(l2), 2, row);
        c2.Margin = new Padding(0, 4, 0, 4);
        t.Controls.Add(c2, 3, row);
    }

    private static void AddSpanRow(TableLayoutPanel t, int row, string label, Control c, int height = 36)
    {
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        t.Controls.Add(MkLabel(label), 0, row);
        c.Margin = new Padding(0, 4, 0, 4);
        t.Controls.Add(c, 1, row);
        t.SetColumnSpan(c, 3);
    }

    private void OnSave()
    {
        if (!_chkCliente.Checked && !_chkProveedor.Checked)
        {
            MessageBox.Show(this, "Debe marcar al menos un rol: Cliente, Proveedor o Ambos.", "Validación CRM", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        (bool valid, string body, string dv, _, string msg) = RutChileno.ValidateAndFormat(_txtRut.Text);
        if (!valid)
        {
            MessageBox.Show(this, msg, "RUT Inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtRut.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(_txtRazonSocial.Text))
        {
            MessageBox.Show(this, "La Razón Social es obligatoria.", "Validación CRM", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtRazonSocial.Focus();
            return;
        }

        ResultEntity = new Cliente
        {
            Rut = body,
            Digito = dv,
            RutNormalizado = body,
            Nombre = string.IsNullOrWhiteSpace(_txtNombreComercial.Text) ? _txtRazonSocial.Text.Trim() : _txtNombreComercial.Text.Trim(),
            RazonSocial = _txtRazonSocial.Text.Trim(),
            NombreComercial = _txtNombreComercial.Text.Trim(),
            Giro = _txtGiro.Text.Trim(),
            Direccion = _txtDireccion.Text.Trim(),
            Comuna = _txtComuna.Text.Trim(),
            Ciudad = _txtCiudad.Text.Trim(),
            ContactoNombre = _txtContacto.Text.Trim(),
            Telefono = _txtTelefono.Text.Trim(),
            Fax = _txtFax.Text.Trim(),
            Casilla = _txtCasilla.Text.Trim(),
            Email = _txtEmail.Text.Trim(),
            CondicionComercial = _txtCondicion.Text.Trim(),
            Observaciones = _txtObservaciones.Text.Trim(),
            EsCliente = _chkCliente.Checked,
            EsProveedor = _chkProveedor.Checked,
            Activo = _chkActivo.Checked,
            PlantaAsociada = UiHelpers.GetSelectedNullablePlanta(_cmbPlanta)
        };

        DialogResult = DialogResult.OK;
        Close();
    }
}
