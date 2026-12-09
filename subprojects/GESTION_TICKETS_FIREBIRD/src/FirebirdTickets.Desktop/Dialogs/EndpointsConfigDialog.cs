using FirebirdTickets.Core.Interfaces;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Data.Configuration;
using FirebirdTickets.Desktop.Theme;

namespace FirebirdTickets.Desktop.Dialogs;

/// <summary>Configuración y diagnóstico en vivo de conexiones remotas/locales Firebird.</summary>
public sealed class EndpointsConfigDialog : Form
{
    private readonly IFirebirdTicketRepository _repo;
    private readonly List<FirebirdEndpointConfig> _workingList;
    private readonly ListBox _lstEndpoints = new() { Dock = DockStyle.Fill, Font = AppTheme.FontBody };
    private readonly TextBox _txtNombre = new() { Dock = DockStyle.Top };
    private readonly ComboBox _cmbPlant = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _cmbSchema = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _txtIp = new() { Dock = DockStyle.Top };
    private readonly NumericUpDown _numPort = new() { Dock = DockStyle.Top, Minimum = 1, Maximum = 65535, Value = 3050 };
    private readonly TextBox _txtPath = new() { Dock = DockStyle.Top };
    private readonly TextBox _txtUser = new() { Dock = DockStyle.Top };
    private readonly TextBox _txtPass = new() { Dock = DockStyle.Top, UseSystemPasswordChar = true };
    private readonly Label _lblTestOutput = new() { Dock = DockStyle.Top, Height = 58, Font = AppTheme.FontSmall, ForeColor = AppTheme.TextPrimary };
    private readonly ToolTip _tip = new();
    private string _defaultEndpointId;
    private bool _loading;

    public EndpointsConfigDialog(
        IFirebirdTicketRepository repo,
        IReadOnlyList<FirebirdEndpointConfig> endpoints,
        string? defaultEndpointId = null)
    {
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        ArgumentNullException.ThrowIfNull(endpoints);

        _workingList =
        [
            .. endpoints.Select(e => new FirebirdEndpointConfig
            {
                Id = e.Id,
                Plant = e.Plant,
                SchemaKind = e.SchemaKind,
                Nombre = e.Nombre,
                ServidorIp = e.ServidorIp,
                Puerto = e.Puerto,
                RutaArchivo = e.RutaArchivo,
                Usuario = e.Usuario,
                Password = e.Password,
                EsPorDefecto = e.EsPorDefecto
            })
        ];

        FirebirdEndpointConfig? initialDefault = _workingList.FirstOrDefault(e => string.Equals(e.Id, defaultEndpointId, StringComparison.OrdinalIgnoreCase))
            ?? _workingList.FirstOrDefault(e => e.EsPorDefecto)
            ?? _workingList.FirstOrDefault(e => string.Equals(e.Id, CorporateConstants.DefaultEndpointId, StringComparison.OrdinalIgnoreCase))
            ?? _workingList.FirstOrDefault();
        _defaultEndpointId = initialDefault?.Id ?? CorporateConstants.DefaultEndpointId;
        SyncDefaultFlags();

        Text = "Configurar Conexiones Firebird Remotas";
        Icon = AppTheme.LoadAppIcon();
        Width = 860;
        Height = 590;
        MinimumSize = new Size(760, 520);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = AppTheme.CanvasLight;

        foreach (TextBox tb in new[] { _txtNombre, _txtIp, _txtPath, _txtUser, _txtPass })
        {
            AppTheme.ApplyInputStyle(tb);
        }

        Panel header = new() { Dock = DockStyle.Top, Height = 48, BackColor = AppTheme.HeaderDark, Padding = new Padding(14, 0, 14, 2) };
        header.Paint += (_, e) =>
        {
            using SolidBrush gold = new(AppTheme.AccentGold);
            e.Graphics.FillRectangle(gold, 0, header.Height - 2, header.Width, 2);
        };
        header.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = "CONEXIONES REMOTAS FIREBIRD (PROTEGIDAS CON CIFRADO DPAPI)",
            Font = AppTheme.FontSection,
            ForeColor = Color.White,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        });

        _cmbPlant.DataSource = Enum.GetValues<PlantKind>();
        _cmbSchema.DataSource = Enum.GetValues<FirebirdSchemaKind>();

        SplitContainer split = new() { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = 7, Padding = new Padding(10), BackColor = AppTheme.CanvasLight };
        Panel left = new() { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 3, 0), BackColor = AppTheme.CanvasLight };
        Panel listCard = new() { Dock = DockStyle.Fill, Padding = new Padding(6, 7, 6, 6), BackColor = Color.White };
        AppTheme.StyleCorporateCard(listCard, AppTheme.AccentBlue, null, AppTheme.CardBorder);
        _lstEndpoints.BorderStyle = BorderStyle.None;
        listCard.Controls.Add(_lstEndpoints);

        Button btnAdd = AppTheme.CreateButton("Agregar", IconKind.Plus, AppTheme.ButtonVariant.Primary, (_, _) => AddNewEndpoint(), "Agregar un servidor o archivo Firebird personalizado", _tip, 98, 30);
        Button btnDefaults = AppTheme.CreateButton("Restaurar", IconKind.Refresh, AppTheme.ButtonVariant.Secondary, (_, _) => RestoreDefaults(), "Restaurar plantas predeterminadas Cambiaso", _tip, 102, 30);
        Panel leftBtns = new() { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(0, 6, 0, 0) };
        FlowLayoutPanel leftFlow = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        leftFlow.Controls.AddRange([btnAdd, btnDefaults]);
        leftBtns.Controls.Add(leftFlow);
        left.Controls.Add(listCard);
        left.Controls.Add(leftBtns);
        split.Panel1.Controls.Add(left);

        Panel right = new() { Dock = DockStyle.Fill, Padding = new Padding(14), BackColor = Color.White, AutoScroll = true };
        AppTheme.StyleCorporateCard(right, AppTheme.AccentBlue, null, AppTheme.CardBorder);
        TableLayoutPanel tbl = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddField(tbl, 0, "Nombre Mostrado:", _txtNombre);
        AddField(tbl, 1, "Planta:", _cmbPlant);
        AddField(tbl, 2, "Esquema Tablas:", _cmbSchema);
        AddField(tbl, 3, "Servidor / IP:", _txtIp);
        AddField(tbl, 4, "Puerto TCP:", _numPort);
        AddField(tbl, 5, "Ruta Archivo .GDB/.FDB:", _txtPath);
        AddField(tbl, 6, "Usuario Firebird:", _txtUser);
        AddField(tbl, 7, "Contraseña:", _txtPass);

        Button btnTest = AppTheme.CreateButton("Probar Conexión Firebird", IconKind.Play, AppTheme.ButtonVariant.Gold, (_, _) => _ = TestSelectedAsync(), "Verificar conectividad TCP, tablas y correlativo en vivo", _tip, 194, 32);
        Button btnSetDefault = AppTheme.CreateButton("Fijar Predeterminada", IconKind.Check, AppTheme.ButtonVariant.Secondary, (_, _) => SetSelectedAsDefault(), "Establecer esta conexión como planta predeterminada al iniciar", _tip, 166, 32);
        Panel testBar = AppTheme.BuildAutoWrapToolbar(Color.FromArgb(248, 250, 252), AppTheme.CardBorder, null, new Padding(8, 6, 8, 6), btnTest, btnSetDefault);

        right.Controls.Add(_lblTestOutput);
        right.Controls.Add(testBar);
        right.Controls.Add(tbl);
        split.Panel2.Controls.Add(right);

        Button btnSave = AppTheme.CreateButton("Guardar y Usar", IconKind.Save, AppTheme.ButtonVariant.Success, (_, _) =>
        {
            CommitCurrentFields();
            DialogResult = DialogResult.OK;
            Close();
        }, "Guardar endpoints cifrados con DPAPI", _tip, 144, 34);
        Button btnCancel = AppTheme.CreateButton("Cancelar", IconKind.Close, AppTheme.ButtonVariant.Secondary, (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }, "Descartar cambios", _tip, 96, 34);
        Panel footer = AppTheme.CreateDialogFooter(btnCancel, btnSave);

        Controls.Add(split);
        Controls.Add(header);
        Controls.Add(footer);

        _lstEndpoints.SelectedIndexChanged += (_, _) =>
        {
            if (_loading) return;
            CommitPreviousIndex();
            LoadSelectedFields();
        };

        WireDirtyCommit();
        int initialIdx = Math.Max(0, _workingList.FindIndex(e => string.Equals(e.Id, _defaultEndpointId, StringComparison.OrdinalIgnoreCase)));
        RefreshList(initialIdx);
        Load += (_, _) =>
        {
            PerformLayout();
            if (split.Width > 540)
            {
                split.Panel1MinSize = 240;
                split.Panel2MinSize = 380;
                split.SplitterDistance = 265;
            }
        };
    }

    public IReadOnlyList<FirebirdEndpointConfig> Endpoints => _workingList;
    public string DefaultEndpointId => _defaultEndpointId;

    private int _prevIndex = -1;

    private void WireDirtyCommit()
    {
        _txtNombre.Leave += (_, _) => CommitCurrentFields();
        _txtIp.Leave += (_, _) => CommitCurrentFields();
        _txtPath.Leave += (_, _) => CommitCurrentFields();
        _txtUser.Leave += (_, _) => CommitCurrentFields();
        _txtPass.Leave += (_, _) => CommitCurrentFields();
        _numPort.ValueChanged += (_, _) => CommitCurrentFields();
        _cmbPlant.SelectedIndexChanged += (_, _) => CommitCurrentFields();
        _cmbSchema.SelectedIndexChanged += (_, _) => CommitCurrentFields();
    }

    private static void AddField(TableLayoutPanel tbl, int row, string label, Control input)
    {
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Label lbl = new() { Text = label, Font = AppTheme.FontSmallBold, AutoSize = true, Margin = new Padding(0, 8, 8, 6) };
        input.Margin = new Padding(0, 4, 0, 6);
        tbl.Controls.Add(lbl, 0, row);
        tbl.Controls.Add(input, 1, row);
    }

    private void RefreshList(int selectIndex)
    {
        _loading = true;
        _lstEndpoints.Items.Clear();
        foreach (FirebirdEndpointConfig ep in _workingList)
        {
            string prefix = string.Equals(ep.Id, _defaultEndpointId, StringComparison.OrdinalIgnoreCase) ? "[PREDET.] " : string.Empty;
            _lstEndpoints.Items.Add(prefix + ep.EndpointSummary);
        }

        _loading = false;
        if (_workingList.Count > 0)
        {
            int idx = Math.Clamp(selectIndex, 0, _workingList.Count - 1);
            _prevIndex = idx;
            _lstEndpoints.SelectedIndex = idx;
            LoadSelectedFields();
        }
    }

    private void CommitPreviousIndex()
    {
        if (_loading || _prevIndex < 0 || _prevIndex >= _workingList.Count) return;
        ApplyFieldsTo(_workingList[_prevIndex]);
        _prevIndex = _lstEndpoints.SelectedIndex;
    }

    private void CommitCurrentFields()
    {
        if (_loading || _lstEndpoints.SelectedIndex < 0 || _lstEndpoints.SelectedIndex >= _workingList.Count) return;
        ApplyFieldsTo(_workingList[_lstEndpoints.SelectedIndex]);
        _loading = true;
        int idx = _lstEndpoints.SelectedIndex;
        FirebirdEndpointConfig ep = _workingList[idx];
        string prefix = string.Equals(ep.Id, _defaultEndpointId, StringComparison.OrdinalIgnoreCase) ? "[PREDET.] " : string.Empty;
        _lstEndpoints.Items[idx] = prefix + ep.EndpointSummary;
        _lstEndpoints.SelectedIndex = idx;
        _loading = false;
    }

    private void SetSelectedAsDefault()
    {
        CommitCurrentFields();
        int idx = _lstEndpoints.SelectedIndex;
        if (idx < 0 || idx >= _workingList.Count) return;
        _defaultEndpointId = _workingList[idx].Id;
        SyncDefaultFlags();
        RefreshList(idx);
    }

    private void SyncDefaultFlags()
    {
        foreach (FirebirdEndpointConfig ep in _workingList)
        {
            ep.EsPorDefecto = string.Equals(ep.Id, _defaultEndpointId, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void ApplyFieldsTo(FirebirdEndpointConfig ep)
    {
        ep.Nombre = _txtNombre.Text.Trim();
        ep.Plant = _cmbPlant.SelectedItem is PlantKind p ? p : PlantKind.Personalizada;
        ep.SchemaKind = _cmbSchema.SelectedItem is FirebirdSchemaKind s ? s : FirebirdSchemaKind.Wmdbspc;
        ep.ServidorIp = _txtIp.Text.Trim();
        ep.Puerto = (int)_numPort.Value;
        ep.RutaArchivo = _txtPath.Text.Trim();
        ep.Usuario = string.IsNullOrWhiteSpace(_txtUser.Text) ? "SYSDBA" : _txtUser.Text.Trim();
        ep.Password = _txtPass.Text;
    }

    private void LoadSelectedFields()
    {
        int idx = _lstEndpoints.SelectedIndex;
        if (idx < 0 || idx >= _workingList.Count) return;
        FirebirdEndpointConfig ep = _workingList[idx];
        _prevIndex = idx;
        _loading = true;
        _txtNombre.Text = ep.Nombre;
        _cmbPlant.SelectedItem = ep.Plant;
        _cmbSchema.SelectedItem = ep.SchemaKind;
        _txtIp.Text = ep.ServidorIp;
        _numPort.Value = Math.Clamp(ep.Puerto, 1, 65535);
        _txtPath.Text = ep.RutaArchivo;
        _txtUser.Text = ep.Usuario;
        _txtPass.Text = ep.Password;
        _lblTestOutput.Text = "Presione 'Probar Conexión Firebird' para validar latencia y esquema.";
        _lblTestOutput.ForeColor = AppTheme.TextSecondary;
        _loading = false;
    }

    private void AddNewEndpoint()
    {
        CommitCurrentFields();
        _workingList.Add(new FirebirdEndpointConfig
        {
            Id = Guid.NewGuid().ToString("N"),
            Plant = PlantKind.Personalizada,
            SchemaKind = FirebirdSchemaKind.Wmdbspc,
            Nombre = "Base Firebird Adicional",
            ServidorIp = "192.168.2.56",
            Puerto = 3050,
            RutaArchivo = @"C:\bdwm\placilla2\WMDBSPC.GDB",
            Usuario = "SYSDBA",
            Password = "masterkey"
        });
        RefreshList(_workingList.Count - 1);
    }

    private void RestoreDefaults()
    {
        _workingList.Clear();
        _workingList.AddRange(EndpointConfigStore.CreateDefaultEndpoints());
        _defaultEndpointId = CorporateConstants.DefaultEndpointId;
        SyncDefaultFlags();
        RefreshList(0);
    }

    private async Task TestSelectedAsync()
    {
        CommitCurrentFields();
        int idx = _lstEndpoints.SelectedIndex;
        if (idx < 0 || idx >= _workingList.Count) return;

        FirebirdEndpointConfig ep = _workingList[idx];
        _lblTestOutput.Text = $"Probando conexión a {ep.ServidorIp}:{ep.Puerto}...";
        _lblTestOutput.ForeColor = AppTheme.AccentBlue;
        UseWaitCursor = true;

        try
        {
            ConnectionProbeResult probe = await _repo.TestConnectionAsync(ep).ConfigureAwait(true);
            if (!IsDisposed)
            {
                _lblTestOutput.Text = probe.Message;
                _lblTestOutput.ForeColor = probe.Success ? AppTheme.AccentEmerald : AppTheme.AccentRed;
            }
        }
        finally
        {
            if (!IsDisposed) UseWaitCursor = false;
        }
    }
}
