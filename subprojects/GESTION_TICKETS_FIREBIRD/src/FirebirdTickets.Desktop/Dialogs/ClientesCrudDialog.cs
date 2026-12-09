using FirebirdTickets.Core.Interfaces;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Core.Services;
using FirebirdTickets.Desktop.Theme;

namespace FirebirdTickets.Desktop.Dialogs;

/// <summary>
/// Diálogo CRUD completo de Clientes directamente sobre Firebird (`DBCLIENTES` en WMDBSPC / `CLI_PROV` en PWAREHOUSE),
/// replicando los campos tributarios e institucionales históricos (RUT, DV, Nombre, Giro, Dirección, Ciudad, Teléfono, Fax, Casilla e Ingr./Modif. por).
/// </summary>
public sealed class ClientesCrudDialog : Form
{
    private readonly IFirebirdTicketRepository _repo;
    private readonly FirebirdEndpointConfig _endpoint;
    private readonly short _operatorId;
    private readonly ToolTip _tip = new();

    private readonly TextBox _txtBuscar = new() { Width = 230, Font = AppTheme.FontBody, PlaceholderText = "Buscar RUT, Nombre, Giro o Ciudad..." };
    private readonly DoubleBufferedGrid _dgvClientes = new() { Dock = DockStyle.Fill };

    private readonly TextBox _txtRutBody = new() { Width = 140, Font = AppTheme.FontMonoBold, MaxLength = 10 };
    private readonly TextBox _txtDigito = new() { Width = 36, Font = AppTheme.FontMonoBold, MaxLength = 1, CharacterCasing = CharacterCasing.Upper, TextAlign = HorizontalAlignment.Center };
    private readonly TextBox _txtNombre = new() { Dock = DockStyle.Fill, Font = AppTheme.FontBodyBold, MaxLength = 40, CharacterCasing = CharacterCasing.Upper };
    private readonly TextBox _txtGiro = new() { Dock = DockStyle.Fill, Font = AppTheme.FontBody, MaxLength = 30, CharacterCasing = CharacterCasing.Upper };
    private readonly TextBox _txtDireccion = new() { Dock = DockStyle.Fill, Font = AppTheme.FontBody, MaxLength = 40, CharacterCasing = CharacterCasing.Upper };
    private readonly TextBox _txtComuna = new() { Dock = DockStyle.Fill, Font = AppTheme.FontBody, MaxLength = 40, CharacterCasing = CharacterCasing.Upper };
    private readonly TextBox _txtCiudad = new() { Dock = DockStyle.Fill, Font = AppTheme.FontBody, MaxLength = 20, CharacterCasing = CharacterCasing.Upper };
    private readonly TextBox _txtTelefono = new() { Width = 150, Font = AppTheme.FontBody, MaxLength = 20 };
    private readonly TextBox _txtFax = new() { Width = 150, Font = AppTheme.FontBody, MaxLength = 20 };
    private readonly TextBox _txtCasilla = new() { Dock = DockStyle.Fill, Font = AppTheme.FontBody, MaxLength = 20 };
    private readonly Label _lblIngrPor = new() { AutoSize = true, Font = AppTheme.FontSmallBold, ForeColor = AppTheme.TextSecondary, Text = "Ingr. por: -" };
    private readonly Label _lblModifPor = new() { AutoSize = true, Font = AppTheme.FontSmallBold, ForeColor = AppTheme.TextSecondary, Text = "Modif. por: -" };
    private readonly Label _lblStatus = new() { Dock = DockStyle.Fill, Font = AppTheme.FontSmall, ForeColor = AppTheme.TextSecondary, TextAlign = ContentAlignment.MiddleLeft };

    private readonly Button _btnGuardar;
    private readonly Button _btnEliminar;
    private readonly Button _btnUsarEnTicket;

    private List<CatalogClienteItem> _allClientes = [];
    private CatalogClienteItem? _selectedCliente;
    private bool _isCreateNew = true;
    private bool _suppressSelection;

    public CatalogClienteItem? SelectedOrSavedCliente { get; private set; }

    public ClientesCrudDialog(
        IFirebirdTicketRepository repo,
        FirebirdEndpointConfig endpoint,
        short operatorId = 0,
        string? initialRutOrSearch = null)
    {
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        _endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        _operatorId = operatorId;

        Text = $"CRUD Clientes Directo Firebird · {endpoint.Plant.ToShortTitle()}";
        Icon = AppTheme.LoadAppIcon();
        Width = 1040;
        Height = 610;
        MinimumSize = new Size(920, 540);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = AppTheme.CanvasLight;

        Panel header = new() { Dock = DockStyle.Top, Height = 50, BackColor = AppTheme.HeaderDark, Padding = new Padding(14, 8, 14, 8) };
        Label lblHead = new()
        {
            Text = $"MAESTRO DE CLIENTES FIREBIRD ({(endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse ? "CLI_PROV" : "DBCLIENTES")}) — {endpoint.Nombre}",
            Font = AppTheme.FontSection,
            ForeColor = Color.White,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };
        header.Controls.Add(lblHead);

        SplitContainer split = new()
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 7,
            Padding = new Padding(10),
            BackColor = AppTheme.CanvasLight
        };

        // Left pane: Search + Grid
        Panel leftPane = split.Panel1;
        FlowLayoutPanel searchBar = new() { Dock = DockStyle.Top, Height = 40, BackColor = Color.White, Padding = new Padding(6, 5, 6, 4), WrapContents = false };
        _txtBuscar.Margin = new Padding(0, 2, 6, 0);
        if (!string.IsNullOrWhiteSpace(initialRutOrSearch))
        {
            _txtBuscar.Text = initialRutOrSearch.Trim();
        }
        _txtBuscar.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                ApplySearchFilter();
            }
        };
        _txtBuscar.TextChanged += (_, _) => ApplySearchFilter();

        Button btnRefrescar = AppTheme.CreateButton("Refrescar", IconKind.Refresh, AppTheme.ButtonVariant.Primary, (_, _) => _ = ExecuteUiSafeAsync(LoadClientesAsync), "Recargar lista de clientes desde Firebird", _tip, 102, 30);
        Button btnNuevo = AppTheme.CreateButton("Nuevo", IconKind.Plus, AppTheme.ButtonVariant.Success, (_, _) => PrepareNewCliente(), "Limpiar ficha para crear un nuevo Cliente en Firebird", _tip, 84, 30);
        searchBar.Controls.AddRange([_txtBuscar, btnRefrescar, btnNuevo]);

        ConfigureGrid();
        Panel gridCard = new() { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(4) };
        gridCard.Controls.Add(_dgvClientes);

        leftPane.Controls.Add(gridCard);
        leftPane.Controls.Add(searchBar);

        // Right pane: Legacy-aligned Client Detail Form (media_1796830792826_0006b90e.png)
        Panel rightPane = split.Panel2;
        Panel formCard = new() { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(16, 14, 16, 10) };

        TableLayoutPanel tbl = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        FlowLayoutPanel rutRow = new() { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _txtRutBody.Margin = new Padding(0, 2, 4, 0);
        _txtDigito.Margin = new Padding(0, 2, 8, 0);
        Button btnCalcDv = AppTheme.CreateButton("Calc DV", IconKind.Check, AppTheme.ButtonVariant.Secondary, (_, _) => AutoComputeDv(), "Calcular dígito verificador chileno automáticamente", _tip, 86, 28);
        _txtRutBody.TextChanged += (_, _) =>
        {
            if (_isCreateNew)
            {
                string digits = new([.. _txtRutBody.Text.Where(char.IsDigit)]);
                if (digits.Length >= 5)
                {
                    _txtDigito.Text = ChileanIdentifiers.ComputeRutDv(digits);
                }
            }
        };
        rutRow.Controls.AddRange([_txtRutBody, _txtDigito, btnCalcDv]);
        AddFormRow(tbl, 0, "Rut *:", rutRow);
        AddFormRow(tbl, 1, "Nombre *:", _txtNombre);
        AddFormRow(tbl, 2, "Giro:", _txtGiro);
        AddFormRow(tbl, 3, "Dirección:", _txtDireccion);
        AddFormRow(tbl, 4, "Ciudad:", _txtCiudad);
        AddFormRow(tbl, 5, "Comuna:", _txtComuna);

        FlowLayoutPanel telFaxRow = new() { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _txtTelefono.Margin = new Padding(0, 2, 14, 0);
        Label lblFaxInline = new() { Text = "Fax:", Font = AppTheme.FontSmallBold, ForeColor = AppTheme.TextPrimary, AutoSize = true, Margin = new Padding(0, 6, 6, 0) };
        _txtFax.Margin = new Padding(0, 2, 0, 0);
        telFaxRow.Controls.AddRange([_txtTelefono, lblFaxInline, _txtFax]);
        AddFormRow(tbl, 6, "Teléfono:", telFaxRow);

        AddFormRow(tbl, 7, "Casilla:", _txtCasilla);

        Panel auditBox = new()
        {
            Dock = DockStyle.Top,
            Height = 44,
            BackColor = AppTheme.CanvasLight,
            Padding = new Padding(10, 10, 10, 6),
            Margin = new Padding(0, 12, 0, 0)
        };
        auditBox.Controls.Add(_lblModifPor);
        _lblModifPor.Dock = DockStyle.Right;
        auditBox.Controls.Add(_lblIngrPor);
        _lblIngrPor.Dock = DockStyle.Left;

        if (endpoint.SchemaKind == FirebirdSchemaKind.Pwarehouse)
        {
            Label lblPwNote = new()
            {
                Text = "Nota PWAREHOUSE (Talcahuano): en BD CLI_PROV se almacenan RUT y Nombre.",
                Font = AppTheme.FontSmall,
                ForeColor = AppTheme.AccentAmber,
                Dock = DockStyle.Bottom,
                Height = 24
            };
            formCard.Controls.Add(lblPwNote);
        }

        formCard.Controls.Add(auditBox);
        formCard.Controls.Add(tbl);
        rightPane.Controls.Add(formCard);

        // Footer bar
        Panel footer = new() { Dock = DockStyle.Bottom, Height = 54, BackColor = Color.White, Padding = new Padding(12, 10, 12, 10) };
        Panel statusWrap = new() { Dock = DockStyle.Fill };
        statusWrap.Controls.Add(_lblStatus);

        FlowLayoutPanel actions = new() { Dock = DockStyle.Right, AutoSize = true, WrapContents = false };
        Button btnCerrar = AppTheme.CreateButton("Cerrar", IconKind.Close, AppTheme.ButtonVariant.Secondary, (_, _) =>
        {
            DialogResult = SelectedOrSavedCliente is not null ? DialogResult.OK : DialogResult.Cancel;
            Close();
        }, "Cerrar ventana", _tip, 92, 32);
        _btnEliminar = AppTheme.CreateButton("Eliminar", IconKind.Trash, AppTheme.ButtonVariant.Danger, (_, _) => _ = ExecuteUiSafeAsync(DeleteSelectedAsync), "Eliminar cliente de Firebird (solo si no tiene tickets)", _tip, 96, 32);
        _btnGuardar = AppTheme.CreateButton("Guardar Cliente", IconKind.Save, AppTheme.ButtonVariant.Success, (_, _) => _ = ExecuteUiSafeAsync(SaveCurrentAsync), "Crear o actualizar ficha del cliente en Firebird", _tip, 138, 32);
        _btnUsarEnTicket = AppTheme.CreateButton("Usar en Ticket", IconKind.Check, AppTheme.ButtonVariant.Primary, (_, _) => UseCurrentAndClose(), "Seleccionar este cliente en el editor de ticket", _tip, 130, 32);

        actions.Controls.AddRange([_btnEliminar, _btnGuardar, _btnUsarEnTicket, btnCerrar]);
        footer.Controls.Add(statusWrap);
        footer.Controls.Add(actions);

        Controls.Add(split);
        Controls.Add(header);
        Controls.Add(footer);

        Load += (_, _) =>
        {
            PerformLayout();
            if (split.Width > 760)
            {
                split.Panel1MinSize = 360;
                split.Panel2MinSize = 420;
                split.SplitterDistance = (int)(split.Width * 0.48);
            }
        };
        Shown += (_, _) => _ = ExecuteUiSafeAsync(LoadClientesAsync);
    }

    private void ConfigureGrid()
    {
        AppTheme.StyleDataGridView(_dgvClientes);
        _dgvClientes.AutoGenerateColumns = false;
        _dgvClientes.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "RUT", DataPropertyName = nameof(CatalogClienteItem.RutCompleto), FillWeight = 24, MinimumWidth = 92 });
        _dgvClientes.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Nombre", DataPropertyName = nameof(CatalogClienteItem.Nombre), FillWeight = 36, MinimumWidth = 140 });
        _dgvClientes.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ciudad", DataPropertyName = nameof(CatalogClienteItem.Ciudad), FillWeight = 20, MinimumWidth = 80 });
        _dgvClientes.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Giro", DataPropertyName = nameof(CatalogClienteItem.Giro), FillWeight = 20, MinimumWidth = 85 });

        _dgvClientes.SelectionChanged += (_, _) =>
        {
            if (_suppressSelection) return;
            if (_dgvClientes.CurrentRow?.DataBoundItem is CatalogClienteItem item)
            {
                LoadIntoForm(item);
            }
        };
    }

    private static void AddFormRow(TableLayoutPanel tbl, int row, string label, Control ctl)
    {
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Label lbl = new()
        {
            Text = label,
            Font = AppTheme.FontSmallBold,
            ForeColor = AppTheme.TextPrimary,
            AutoSize = true,
            Margin = new Padding(0, 7, 8, 4)
        };
        if (ctl is TextBox)
        {
            ctl.Margin = new Padding(0, 3, 0, 5);
        }
        else
        {
            ctl.Margin = new Padding(0, 2, 0, 5);
        }

        tbl.Controls.Add(lbl, 0, row);
        tbl.Controls.Add(ctl, 1, row);
    }

    private async Task LoadClientesAsync()
    {
        _lblStatus.Text = "Cargando clientes directamente desde Firebird...";
        IReadOnlyList<CatalogClienteItem> loaded = await _repo.GetClientesAsync(_endpoint).ConfigureAwait(true);
        _allClientes = [.. loaded];
        ApplySearchFilter();
        _lblStatus.Text = $"Clientes cargados en {_endpoint.Nombre}: {_allClientes.Count:N0} registro(s).";
    }

    private void ApplySearchFilter()
    {
        string q = _txtBuscar.Text.Trim();
        List<CatalogClienteItem> filtered = string.IsNullOrEmpty(q)
            ? _allClientes
            : [.. _allClientes.Where(c =>
                c.RutSinDv.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                c.RutCompleto.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                c.Nombre.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                c.Giro.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                c.Ciudad.Contains(q, StringComparison.OrdinalIgnoreCase))];

        _suppressSelection = true;
        try
        {
            _dgvClientes.DataSource = null;
            _dgvClientes.DataSource = filtered;
        }
        finally
        {
            _suppressSelection = false;
        }

        if (filtered.Count > 0)
        {
            LoadIntoForm(filtered[0]);
        }
        else
        {
            PrepareNewCliente();
            if (!string.IsNullOrEmpty(q) && q.Any(char.IsDigit))
            {
                string body = ChileanIdentifiers.ExtractRutBody(q);
                if (body.Length >= 5 && body.All(char.IsDigit))
                {
                    _txtRutBody.Text = body;
                    _txtDigito.Text = ChileanIdentifiers.ComputeRutDv(body);
                }
            }
        }
    }

    private void PrepareNewCliente()
    {
        _isCreateNew = true;
        _selectedCliente = null;
        _txtRutBody.ReadOnly = false;
        _txtRutBody.Clear();
        _txtDigito.Clear();
        _txtNombre.Clear();
        _txtGiro.Clear();
        _txtDireccion.Clear();
        _txtComuna.Clear();
        _txtCiudad.Clear();
        _txtTelefono.Clear();
        _txtFax.Clear();
        _txtCasilla.Clear();
        _lblIngrPor.Text = "Ingr. por: (Nuevo)";
        _lblModifPor.Text = "Modif. por: -";
        _btnGuardar.Text = "  Crear Cliente";
        AppTheme.EnsureButtonFitsText(_btnGuardar, 138, 32);
        _btnEliminar.Enabled = false;
        _btnUsarEnTicket.Enabled = false;
        _txtRutBody.Focus();
    }

    private void LoadIntoForm(CatalogClienteItem item)
    {
        _isCreateNew = false;
        _selectedCliente = item;
        _txtRutBody.ReadOnly = true;
        _txtRutBody.Text = item.RutSinDv;
        _txtDigito.Text = item.Digito;
        _txtNombre.Text = item.Nombre;
        _txtGiro.Text = item.Giro;
        _txtDireccion.Text = item.Direccion;
        _txtComuna.Text = item.Comuna;
        _txtCiudad.Text = item.Ciudad;
        _txtTelefono.Text = item.Telefono;
        _txtFax.Text = item.Fax;
        _txtCasilla.Text = item.Casilla;

        string ingText = !string.IsNullOrWhiteSpace(item.IngresadoPorNombre)
            ? item.IngresadoPorNombre
            : item.UsuaIng > 0 ? $"Usuario #{item.UsuaIng}" : "-";
        string modText = !string.IsNullOrWhiteSpace(item.ModificadoPorNombre)
            ? item.ModificadoPorNombre
            : item.UsuaMod > 0 ? $"Usuario #{item.UsuaMod}" : "-";
        _lblIngrPor.Text = $"Ingr. por: {ingText}";
        _lblModifPor.Text = $"Modif. por: {modText}";

        _btnGuardar.Text = "  Actualizar Cliente";
        AppTheme.EnsureButtonFitsText(_btnGuardar, 138, 32);
        _btnEliminar.Enabled = true;
        _btnUsarEnTicket.Enabled = true;
    }

    private void AutoComputeDv()
    {
        string body = ChileanIdentifiers.ExtractRutBody(_txtRutBody.Text);
        if (!string.IsNullOrEmpty(body) && body.All(char.IsDigit))
        {
            _txtRutBody.Text = body;
            _txtDigito.Text = ChileanIdentifiers.ComputeRutDv(body);
        }
    }

    private async Task SaveCurrentAsync()
    {
        (bool valid, string body, string dv, string formatted, string err) = ChileanIdentifiers.ValidateRut(_txtRutBody.Text, _txtDigito.Text);
        if (!valid)
        {
            MessageBox.Show(this, err, "RUT Inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtRutBody.Focus();
            return;
        }

        string nombre = _txtNombre.Text.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(nombre))
        {
            MessageBox.Show(this, "El Nombre / Razón Social es obligatorio.", "Validación Cliente", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtNombre.Focus();
            return;
        }

        CatalogClienteItem item = new(
            body,
            dv,
            formatted,
            nombre,
            _txtDireccion.Text.Trim(),
            _txtCiudad.Text.Trim(),
            _txtGiro.Text.Trim(),
            _txtComuna.Text.Trim(),
            _txtTelefono.Text.Trim(),
            _txtFax.Text.Trim(),
            _txtCasilla.Text.Trim(),
            _selectedCliente?.UsuaIng ?? 0,
            _selectedCliente?.UsuaMod ?? 0);

        CatalogClienteItem saved = await _repo.UpsertClienteAsync(_endpoint, item, _operatorId, createOnly: _isCreateNew).ConfigureAwait(true);
        SelectedOrSavedCliente = saved;
        await LoadClientesAsync().ConfigureAwait(true);
        SelectRowByRut(saved.RutSinDv);
        _lblStatus.Text = $"Cliente {saved.RutCompleto} guardado directamente en Firebird.";
        MessageBox.Show(this, $"Cliente {saved.RutCompleto} — {saved.Nombre} guardado en Firebird.", "CRUD Clientes", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private async Task DeleteSelectedAsync()
    {
        if (_selectedCliente is null) return;
        if (MessageBox.Show(
                this,
                $"¿Eliminar al cliente '{_selectedCliente.Nombre}' ({_selectedCliente.RutCompleto}) de Firebird?\n\nNota: Si tiene pesajes o tránsitos asociados el sistema bloqueará la eliminación para preservar la integridad.",
                "Confirmar Eliminación en Firebird",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        string rutDel = _selectedCliente.RutCompleto;
        await _repo.DeleteClienteAsync(_endpoint, _selectedCliente.RutSinDv).ConfigureAwait(true);
        if (SelectedOrSavedCliente is not null && SelectedOrSavedCliente.RutSinDv == _selectedCliente.RutSinDv)
        {
            SelectedOrSavedCliente = null;
        }

        await LoadClientesAsync().ConfigureAwait(true);
        _lblStatus.Text = $"Cliente {rutDel} eliminado de Firebird.";
    }

    private void UseCurrentAndClose()
    {
        if (_selectedCliente is not null)
        {
            SelectedOrSavedCliente = _selectedCliente;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    private void SelectRowByRut(string rutBody)
    {
        for (int i = 0; i < _dgvClientes.Rows.Count; i++)
        {
            if (_dgvClientes.Rows[i].DataBoundItem is CatalogClienteItem c &&
                string.Equals(c.RutSinDv, rutBody, StringComparison.OrdinalIgnoreCase))
            {
                _dgvClientes.ClearSelection();
                _dgvClientes.Rows[i].Selected = true;
                _dgvClientes.CurrentCell = _dgvClientes.Rows[i].Cells[0];
                LoadIntoForm(c);
                return;
            }
        }
    }

    private async Task ExecuteUiSafeAsync(Func<Task> action)
    {
        UseWaitCursor = true;
        try
        {
            await action().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Operación Clientes Firebird", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (!IsDisposed) UseWaitCursor = false;
        }
    }
}
