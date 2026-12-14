using System.Diagnostics;
using System.Drawing.Printing;
using System.Globalization;
using System.Reflection;
using FirebirdTickets.Core.Interfaces;
using FirebirdTickets.Core.Models;
using FirebirdTickets.Core.Pdf;
using FirebirdTickets.Core.Services;
using FirebirdTickets.Data.Configuration;
using FirebirdTickets.Desktop.Controls;
using FirebirdTickets.Desktop.Dialogs;
using FirebirdTickets.Desktop.Theme;

namespace FirebirdTickets.Desktop;

/// <summary>
/// Ventana principal de Tickets de Pesaje Firebird Directo:
/// consulta, creación desde cero o desde Folio modelo, edición, completado de tránsito,
/// anulación, eliminación física, prueba Dry-Run (ROLLBACK) y visor/exportador PDF 1:1.
/// </summary>
public sealed class MainForm : Form
{
    private readonly IFirebirdTicketRepository _repo;
    private readonly EndpointConfigStore _configStore;
    private readonly ToolTip _tip = new();
    private readonly ContextMenuStrip _gridMenu = new();

    private EndpointWorkspaceConfig _workspace = new();
    private List<FirebirdEndpointConfig> _endpoints = [];
    private FirebirdEndpointConfig _activeEndpoint;
    private PlantCatalogBundle _catalogs = new();
    private FolioSnapshot? _lastFolioSnapshot;
    private List<TicketPesajeRecord> _currentRows = [];
    private TicketPesajeRecord? _selectedGridTicket;

    private bool _suppressEvents;
    private TicketWriteMode _currentMode = TicketWriteMode.CreateCompleted;
    private long _editingOriginalFolio;
    private TicketStorageLocation _editingOriginalLocation = TicketStorageLocation.DbPesajes;
    private long? _clonedFromFolio;
    private string _silentTransportistaCodigo = string.Empty;
    private string _silentTransportistaNombre = string.Empty;
    private float _previewZoom = 0.85f;
    private bool _previewEditorDraft = true;

    // Controles Cabecera
    private readonly ComboBox _cmbEndpoint = new() { Width = 250, DropDownStyle = ComboBoxStyle.DropDownList, Font = AppTheme.FontSmallBold };
    private readonly TextBox _txtQuickFolio = new() { Width = 96, Font = AppTheme.FontMonoBold, PlaceholderText = "Ej: 2740" };

    // KPIs
    private readonly Label _lblKpiEstado = new();
    private readonly Label _lblKpiTotal = new();
    private readonly Label _lblKpiTransito = new();
    private readonly Label _lblKpiAnulados = new();
    private readonly Label _lblKpiNextFolio = new();
    private readonly Label _lblKpiHoyRecepcion = new();
    private readonly Label _lblKpiHoyMovInterno = new();
    private readonly Label _lblKpiHoyDespacho = new();
    private readonly Label _lblStatusBottom = new() { Dock = DockStyle.Fill, Font = AppTheme.FontSmall, ForeColor = AppTheme.TextSecondary, TextAlign = ContentAlignment.MiddleLeft };

    // Filtros Grilla
    private readonly TextBox _txtFilterSearch = new() { Width = 210, Font = AppTheme.FontBody, PlaceholderText = "Folio, patente, cliente, guía..." };
    private readonly ComboBox _cmbFilterStatus = new() { Width = 132, DropDownStyle = ComboBoxStyle.DropDownList, Font = AppTheme.FontSmall };
    private readonly CheckBox _chkDateRange = new() { Text = "Fechas:", AutoSize = true, Font = AppTheme.FontSmall, ForeColor = AppTheme.TextPrimary };
    private readonly DateTimePicker _dtpFilterDesde = new() { Width = 104, Format = DateTimePickerFormat.Short, Font = AppTheme.FontSmall, Value = DateTime.Today.AddDays(-30), Enabled = false };
    private readonly DateTimePicker _dtpFilterHasta = new() { Width = 104, Format = DateTimePickerFormat.Short, Font = AppTheme.FontSmall, Value = DateTime.Today, Enabled = false };
    private readonly ComboBox _cmbFilterLimit = new() { Width = 72, DropDownStyle = ComboBoxStyle.DropDownList, Font = AppTheme.FontSmall };
    private readonly DoubleBufferedGrid _dgvTickets = new() { Dock = DockStyle.Fill };

    // Botones Grilla
    private readonly Button _btnCompleteTransit;
    private readonly Button _btnAnnulToggle;
    private readonly Button _btnDeletePerm;

    // Editor & Preview Tabs
    private readonly TabControl _rightTabs = new() { Dock = DockStyle.Fill };
    private readonly Panel _editorBannerPanel = new() { Dock = DockStyle.Top, Height = 38, Padding = new Padding(12, 0, 12, 0) };
    private readonly Label _lblEditorMode = new() { Dock = DockStyle.Fill, Font = AppTheme.FontSmallBold, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft };

    private readonly NumericUpDown _numFolio = new() { Minimum = 1, Maximum = 99999999, Font = AppTheme.FontMonoBold, Width = 115, ThousandsSeparator = false };
    private readonly ComboBox _cmbWriteMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = AppTheme.FontSmallBold, Width = 205 };
    private readonly CheckBox _chkAdvanceCounter = new() { Text = "Avanzar DBFOLIOS/PARAMETROS (+1)", Checked = true, AutoSize = true, Font = AppTheme.FontSmall };
    private readonly CheckBox _chkSyncCatalogs = new() { Text = "Crear catálogos si faltan", Checked = true, AutoSize = true, Font = AppTheme.FontSmall };

    private readonly ComboBox _cmbPatente = new() { DropDownStyle = ComboBoxStyle.DropDown, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems, Font = AppTheme.FontBodyBold };
    private readonly TextBox _txtAcoplado = new() { Font = AppTheme.FontBody, CharacterCasing = CharacterCasing.Upper, MaxLength = 8 };
    private readonly ComboBox _cmbTipoPesaje = new() { DropDownStyle = ComboBoxStyle.DropDownList, Font = AppTheme.FontSmall };
    private readonly ComboBox _cmbOperador = new() { DropDownStyle = ComboBoxStyle.DropDown, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems, Font = AppTheme.FontSmall };

    private readonly ComboBox _cmbCliente = new() { DropDownStyle = ComboBoxStyle.DropDown, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems, Font = AppTheme.FontSmall };
    private readonly ComboBox _cmbProducto = new() { DropDownStyle = ComboBoxStyle.DropDown, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems, Font = AppTheme.FontSmall };
    private readonly ComboBox _cmbChofer = new() { DropDownStyle = ComboBoxStyle.DropDown, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems, Font = AppTheme.FontSmall };
    private readonly ComboBox _cmbOrigen = new() { DropDownStyle = ComboBoxStyle.DropDown, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems, Font = AppTheme.FontSmall };
    private readonly ComboBox _cmbDestino = new() { DropDownStyle = ComboBoxStyle.DropDown, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems, Font = AppTheme.FontSmall };

    private readonly NumericUpDown _numBruto = new() { Minimum = 0, Maximum = 999999, DecimalPlaces = 0, ThousandsSeparator = true, Font = AppTheme.FontMonoBold };
    private readonly NumericUpDown _numTara = new() { Minimum = 0, Maximum = 999999, DecimalPlaces = 0, ThousandsSeparator = true, Font = AppTheme.FontMonoBold };
    private readonly NumericUpDown _numNeto = new() { Minimum = 0, Maximum = 999999, DecimalPlaces = 0, ThousandsSeparator = true, Font = AppTheme.FontMonoBold };
    private readonly CheckBox _chkAutoNeto = new() { Text = "Neto Auto", Checked = true, AutoSize = true, Font = AppTheme.FontSmall };
    private readonly NumericUpDown _numFardos = new() { Minimum = 0, Maximum = 99999, DecimalPlaces = 0, Font = AppTheme.FontBody };
    private readonly TextBox _txtGuia = new() { Font = AppTheme.FontBody, MaxLength = 50 };

    private readonly DateTimePicker _dtpIngreso = new() { Format = DateTimePickerFormat.Short, Font = AppTheme.FontSmall };
    private readonly TextBox _txtHoraIng = new() { Font = AppTheme.FontBody, MaxLength = 5, Width = 62 };
    private readonly DateTimePicker _dtpSalida = new() { Format = DateTimePickerFormat.Short, Font = AppTheme.FontSmall };
    private readonly TextBox _txtHoraSal = new() { Font = AppTheme.FontBody, MaxLength = 5, Width = 62 };

    private readonly TextBox _txtObs1 = new() { Font = AppTheme.FontBody, MaxLength = 50 };
    private readonly TextBox _txtObs2 = new() { Font = AppTheme.FontBody, MaxLength = 50 };
    private readonly CheckBox _chkAnulado = new() { Text = "Anulado", AutoSize = true, Font = AppTheme.FontSmallBold, ForeColor = AppTheme.AccentRed };

    private readonly Button _btnSaveTicket;
    private readonly TicketCanvasPanel _previewCanvas = new() { Dock = DockStyle.Fill };
    private readonly TicketDisplayOptionsPanel _displayOptionsPanel = new();
    private readonly Label _lblPreviewSource = new() { Font = AppTheme.FontSmallBold, ForeColor = AppTheme.HeaderDark, AutoSize = true, Margin = new Padding(8, 8, 8, 4) };
    private readonly CancellationTokenSource _formCts = new();
    private bool _isUiBusy;

    public MainForm(IFirebirdTicketRepository repo, EndpointConfigStore configStore)
    {
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));

        _workspace = _configStore.LoadWorkspace();
        _endpoints = _workspace.Endpoints.Count > 0 ? _workspace.Endpoints : EndpointConfigStore.CreateDefaultEndpoints();
        _workspace.Endpoints = _endpoints;
        _activeEndpoint = ResolveDefaultEndpoint(_workspace, _endpoints);

        string ver = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "2.0.1";
        Text = $"Tickets de Pesaje Firebird (Directo) · v{ver} — Conexión Remota CRUD";
        Icon = AppTheme.LoadAppIcon();
        Width = 1440;
        Height = 880;
        MinimumSize = new Size(1120, 680);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = AppTheme.CanvasLight;
        KeyPreview = true;

        Panel topHeader = BuildTopHeader();
        Panel kpiStrip = BuildKpiStrip();
        Panel bottomBar = BuildBottomStatusBar();

        SplitContainer mainSplit = new()
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 7,
            BackColor = AppTheme.CanvasLight
        };

        // Left Pane: Grid + Filters + Toolbar
        (_btnCompleteTransit, _btnAnnulToggle, _btnDeletePerm) = BuildLeftGridPane(mainSplit.Panel1);

        // Right Pane: Editor Tab + Live Ticket Preview Tab
        _btnSaveTicket = BuildRightWorkspacePane(mainSplit.Panel2);

        Controls.Add(mainSplit);
        Controls.Add(kpiStrip);
        Controls.Add(topHeader);
        Controls.Add(bottomBar);

        InitializeStaticCombos();
        ConfigureGridAndContextMenu();
        WireEditorEvents();

        AppTheme.AttachSafeSplitter(this, mainSplit, 460, 510, 0.52);

        Shown += (_, _) => _ = ExecuteUiSafeAsync(LoadPlantDataAndTicketsAsync);
        KeyDown += HandleFormKeyDown;
    }

    private Panel BuildTopHeader()
    {
        Panel header = new() { Dock = DockStyle.Top, Height = 96, BackColor = AppTheme.HeaderDark };
        header.Paint += (_, e) =>
        {
            using SolidBrush gold = new(AppTheme.AccentGold);
            e.Graphics.FillRectangle(gold, 0, header.Height - 2, header.Width, 2);
        };

        Panel topRow = new() { Dock = DockStyle.Top, Height = 54, BackColor = AppTheme.HeaderDark, Padding = new Padding(12, 6, 12, 4) };
        PictureBox picLogo = new()
        {
            Size = new Size(40, 40),
            SizeMode = PictureBoxSizeMode.Zoom,
            Image = AppTheme.LoadAppLogo(),
            Dock = DockStyle.Left,
            Margin = new Padding(0, 0, 10, 0)
        };

        Panel titlePanel = new() { Dock = DockStyle.Fill, Padding = new Padding(10, 1, 8, 0) };
        Label lblTitle = new() { Text = "TICKETS DE PESAJE FIREBIRD DIRECTO", Font = AppTheme.FontHeader, ForeColor = Color.White, Dock = DockStyle.Top, Height = 23, AutoEllipsis = true, UseMnemonic = false };
        Label lblSub = new() { Text = "CRUD directo en BD Remota · Clonación por Folio Modelo · Visor PDF", Font = AppTheme.FontSmall, ForeColor = AppTheme.AccentGold, Dock = DockStyle.Top, Height = 17, AutoEllipsis = true, UseMnemonic = false };
        titlePanel.Controls.Add(lblSub);
        titlePanel.Controls.Add(lblTitle);

        Button btnClientesTop = AppTheme.CreateButton("Clientes CRUD", IconKind.Users, AppTheme.ButtonVariant.Primary, (_, _) => _ = ExecuteUiSafeAsync(OpenClientesCrudAsync), "Abrir maestro CRUD de Clientes directo en Firebird (Crear / Editar / Eliminar)", _tip, 124, 32);
        Button btnConfigBds = AppTheme.CreateButton("Config. BDs", IconKind.Settings, AppTheme.ButtonVariant.GhostDark, (_, _) => OpenEndpointsConfig(), "Configurar servidores Firebird remotos", _tip, 110, 32);
        _cmbEndpoint.Width = 225;
        _cmbEndpoint.Margin = new Padding(4, 5, 6, 2);
        Label lblPlanta = new() { Text = "Planta BD:", ForeColor = Color.FromArgb(203, 213, 225), Font = AppTheme.FontSmallBold, AutoSize = true, Margin = new Padding(4, 9, 4, 0), UseMnemonic = false };

        FlowLayoutPanel connFlow = new()
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 4, 0, 0),
            Margin = Padding.Empty
        };
        connFlow.Controls.AddRange([lblPlanta, _cmbEndpoint, btnConfigBds, btnClientesTop]);

        topRow.Controls.Add(titlePanel);
        topRow.Controls.Add(picLogo);
        topRow.Controls.Add(connFlow);

        Panel actionRow = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(14, 52, 82), Padding = new Padding(12, 4, 12, 6) };
        actionRow.Paint += (_, e) =>
        {
            using Pen sep = new(Color.FromArgb(30, 80, 115), 1f);
            e.Graphics.DrawLine(sep, 0, 0, actionRow.Width, 0);
        };

        Button btnNewBlank = AppTheme.CreateButton("Nuevo en Blanco", IconKind.Plus, AppTheme.ButtonVariant.Gold, (_, _) => StartNewBlankTicket(), "Crear ticket nuevo desde cero en Firebird (Ctrl+N)", _tip, 134, 30);
        Button btnLookupFolio = AppTheme.CreateButton("Buscar Folio", IconKind.Search, AppTheme.ButtonVariant.Primary, (_, _) => _ = ExecuteUiSafeAsync(() => LoadQuickFolioAsync(asModelClone: false)), "Cargar ticket exacto por Folio y editarlo / ver PDF", _tip, 116, 30);
        Button btnCloneFolio = AppTheme.CreateButton("Clonar Folio Modelo", IconKind.Clone, AppTheme.ButtonVariant.Success, (_, _) => _ = ExecuteUiSafeAsync(() => LoadQuickFolioAsync(asModelClone: true)), "Tomar este Folio como modelo para crear un nuevo ticket con siguiente correlativo", _tip, 156, 30);

        AppTheme.ApplyInputStyle(_txtQuickFolio);
        _txtQuickFolio.Margin = new Padding(4, 3, 6, 2);
        _txtQuickFolio.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                _ = ExecuteUiSafeAsync(() => LoadQuickFolioAsync(asModelClone: true));
            }
        };

        Label lblFolioQuick = new() { Text = "Folio:", ForeColor = Color.FromArgb(203, 213, 225), Font = AppTheme.FontSmallBold, AutoSize = true, Margin = new Padding(0, 7, 4, 0), UseMnemonic = false };
        FlowLayoutPanel actionFlow = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        actionFlow.Controls.AddRange([lblFolioQuick, _txtQuickFolio, btnLookupFolio, btnCloneFolio, btnNewBlank]);
        actionRow.Controls.Add(actionFlow);

        header.Controls.Add(actionRow);
        header.Controls.Add(topRow);
        return header;
    }

    private Panel BuildKpiStrip()
    {
        Panel strip = new() { Dock = DockStyle.Top, Height = 118, BackColor = AppTheme.CanvasLight, Padding = new Padding(10, 6, 10, 4) };
        TableLayoutPanel cards = new() { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2 };
        for (int i = 0; i < 4; i++)
        {
            cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        }
        cards.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
        cards.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

        cards.Controls.Add(CreateKpiCard("ESTADO SERVIDOR FIREBIRD", _lblKpiEstado, AppTheme.AccentBlue), 0, 0);
        cards.Controls.Add(CreateKpiCard("TICKETS EN VISTA", _lblKpiTotal, AppTheme.HeaderDark), 1, 0);
        cards.Controls.Add(CreateKpiCard("EN TRÁNSITO (DBTRANSITO)", _lblKpiTransito, AppTheme.AccentAmber), 2, 0);
        cards.Controls.Add(CreateKpiCard("PRÓXIMO FOLIO FIREBIRD", _lblKpiNextFolio, AppTheme.AccentEmerald), 3, 0);

        cards.Controls.Add(CreateKpiCard("N° TICKETS HOY · RECEPCIÓN", _lblKpiHoyRecepcion, AppTheme.AccentEmerald), 0, 1);
        cards.Controls.Add(CreateKpiCard("N° HOY · MOV. INTERNO", _lblKpiHoyMovInterno, AppTheme.AccentCyan), 1, 1);
        cards.Controls.Add(CreateKpiCard("N° HOY · DESPACHO", _lblKpiHoyDespacho, AppTheme.AccentGold), 2, 1);
        cards.Controls.Add(CreateKpiCard("ANULADOS EN VISTA", _lblKpiAnulados, AppTheme.AccentRed), 3, 1);

        strip.Controls.Add(cards);
        return strip;
    }

    private static Panel CreateKpiCard(string title, Label valueLabel, Color accent)
    {
        Panel card = new() { Name = "KpiCardPanel", Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(0, 0, 6, 4), Padding = new Padding(10, 4, 10, 4) };
        AppTheme.StyleCorporateCard(card, topAccentColor: null, leftAccentColor: accent, borderColor: AppTheme.CardBorder);

        Label lblTitle = new()
        {
            Text = title,
            Dock = DockStyle.Top,
            Height = 16,
            Font = new Font("Segoe UI", 7.3F, FontStyle.Bold),
            ForeColor = AppTheme.TextSecondary,
            UseMnemonic = false,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft
        };
        valueLabel.Dock = DockStyle.Fill;
        valueLabel.Font = new Font("Segoe UI", 10.2F, FontStyle.Bold);
        valueLabel.ForeColor = accent;
        valueLabel.Text = "—";
        valueLabel.UseMnemonic = false;
        valueLabel.AutoEllipsis = true;
        valueLabel.TextAlign = ContentAlignment.MiddleLeft;

        card.Controls.Add(valueLabel);
        card.Controls.Add(lblTitle);
        return card;
    }

    private Panel BuildBottomStatusBar()
    {
        Panel bar = new() { Dock = DockStyle.Bottom, Height = 28, BackColor = Color.White, Padding = new Padding(12, 0, 12, 0) };
        bar.Paint += (_, e) =>
        {
            using Pen p = new(AppTheme.CardBorder, 1f);
            e.Graphics.DrawLine(p, 0, 0, bar.Width, 0);
        };
        bar.Controls.Add(_lblStatusBottom);
        return bar;
    }

    private (Button CompleteTransit, Button AnnulToggle, Button DeletePerm) BuildLeftGridPane(Panel host)
    {
        host.Padding = new Padding(10, 2, 4, 8);

        AppTheme.ApplyInputStyle(_txtFilterSearch);
        _txtFilterSearch.Width = 190;
        _txtFilterSearch.Margin = new Padding(0, 4, 6, 2);
        _txtFilterSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                _ = ExecuteUiSafeAsync(RefreshTicketsGridAsync);
            }
        };

        _cmbFilterStatus.Margin = new Padding(0, 4, 6, 2);
        _chkDateRange.Margin = new Padding(2, 7, 2, 2);
        _chkDateRange.CheckedChanged += (_, _) =>
        {
            _dtpFilterDesde.Enabled = _chkDateRange.Checked;
            _dtpFilterHasta.Enabled = _chkDateRange.Checked;
        };
        _dtpFilterDesde.Margin = new Padding(0, 4, 4, 2);
        _dtpFilterHasta.Margin = new Padding(0, 4, 6, 2);
        _cmbFilterLimit.Margin = new Padding(0, 4, 6, 2);

        Button btnRefresh = AppTheme.CreateButton("Buscar / Refrescar", IconKind.Refresh, AppTheme.ButtonVariant.Primary, (_, _) => _ = ExecuteUiSafeAsync(RefreshTicketsGridAsync), "Consultar tickets en vivo desde Firebird (F5)", _tip, 145, 30);
        Panel filterBar = AppTheme.BuildAutoWrapToolbar(
            Color.White,
            AppTheme.CardBorder,
            AppTheme.AccentBlue,
            new Padding(8, 6, 8, 6),
            _txtFilterSearch, _cmbFilterStatus, _chkDateRange, _dtpFilterDesde, _dtpFilterHasta, _cmbFilterLimit, btnRefresh);
        filterBar.Margin = new Padding(0, 0, 0, 4);

        // CRUD Action Toolbar
        Button btnCloneSel = AppTheme.CreateButton("Clonar Modelo", IconKind.Clone, AppTheme.ButtonVariant.Success, (_, _) => CloneSelectedAsModel(), "Usar ticket seleccionado como modelo para crear un nuevo Folio", _tip, 118, 30);
        Button btnEditSel = AppTheme.CreateButton("Modificar", IconKind.Edit, AppTheme.ButtonVariant.Primary, (_, _) => EditSelectedTicket(completeTransit: false), "Editar datos o pesos del ticket seleccionado en Firebird", _tip, 90, 30);
        Button btnComplete = AppTheme.CreateButton("Completar 2ª", IconKind.Check, AppTheme.ButtonVariant.Gold, (_, _) => EditSelectedTicket(completeTransit: true), "Completar 2ª medición y mover de DBTRANSITO a DBPESAJES", _tip, 108, 30);
        Button btnAnnul = AppTheme.CreateButton("Anular", IconKind.Ban, AppTheme.ButtonVariant.Warning, (_, _) => _ = ExecuteUiSafeAsync(ToggleAnnulSelectedAsync), "Anular o reactivar ticket en Firebird", _tip, 84, 30);
        Button btnDelete = AppTheme.CreateButton("Eliminar", IconKind.Trash, AppTheme.ButtonVariant.Danger, (_, _) => _ = ExecuteUiSafeAsync(DeleteSelectedPermanentlyAsync), "Eliminar físicamente ticket en Firebird (confirmación por Folio)", _tip, 88, 30);
        Button btnPdf = AppTheme.CreateButton("Ticket PDF", IconKind.TicketPdf, AppTheme.ButtonVariant.Secondary, (_, _) => OpenSelectedPdfModal(), "Abrir visor PDF e impresión del ticket seleccionado", _tip, 98, 30);
        Button btnClientes = AppTheme.CreateButton("Clientes CRUD", IconKind.Users, AppTheme.ButtonVariant.Primary, (_, _) => _ = ExecuteUiSafeAsync(OpenClientesCrudAsync), "Abrir maestro CRUD de Clientes directo en Firebird (Crear / Editar / Eliminar)", _tip, 118, 30);

        Panel crudBar = AppTheme.BuildAutoWrapToolbar(
            Color.FromArgb(248, 250, 252),
            AppTheme.CardBorder,
            null,
            new Padding(8, 5, 8, 5),
            btnCloneSel, btnEditSel, btnComplete, btnAnnul, btnDelete, btnPdf, btnClientes);

        Panel gridWrap = new() { Dock = DockStyle.Fill, Padding = new Padding(4, 6, 4, 4) };
        AppTheme.StyleCorporateGridHost(gridWrap, _dgvTickets, AppTheme.AccentBlue, AppTheme.CardBorder);
        gridWrap.Controls.Add(_dgvTickets);

        host.Controls.Add(gridWrap);
        host.Controls.Add(crudBar);
        host.Controls.Add(filterBar);

        return (btnComplete, btnAnnul, btnDelete);
    }

    private Button BuildRightWorkspacePane(Panel host)
    {
        host.Padding = new Padding(4, 2, 10, 8);

        TabPage tabEditor = new("Editor / Clonación Firebird") { BackColor = Color.White };
        TabPage tabPreview = new("Vista Previa Ticket 1:1 (PDF)") { BackColor = AppTheme.CanvasLight };

        _editorBannerPanel.BackColor = AppTheme.AccentBlue;
        _editorBannerPanel.Controls.Add(_lblEditorMode);

        // Scrollable form body
        Panel scrollBody = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(12, 8, 14, 12), BackColor = Color.White };
        TableLayoutPanel tbl = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, MinimumSize = new Size(490, 0) };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 102));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

        // Row 0: Folio + Libre + Modo Escritura
        FlowLayoutPanel folioRow = new() { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
        Button btnNextFolio = AppTheme.CreateButton("Libre", IconKind.Refresh, AppTheme.ButtonVariant.Secondary, (_, _) => _ = ExecuteUiSafeAsync(AssignNextFreeFolioToEditorAsync), "Consultar último correlativo en Firebird y asignar siguiente Folio libre", _tip, 76, 28);
        _numFolio.Width = 92;
        _numFolio.Margin = new Padding(0, 2, 4, 2);
        folioRow.Controls.AddRange([_numFolio, btnNextFolio]);
        AddPairRow(tbl, 0, "N° Folio *:", folioRow, "Operación:", _cmbWriteMode);

        // Row 1: Flags Counter & Catalogs
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tbl.Controls.Add(_chkAdvanceCounter, 0, 1);
        tbl.SetColumnSpan(_chkAdvanceCounter, 2);
        tbl.Controls.Add(_chkSyncCatalogs, 2, 1);
        tbl.SetColumnSpan(_chkSyncCatalogs, 2);

        // Row 2: Patente + Acoplado
        AddPairRow(tbl, 2, "Patente *:", _cmbPatente, "Acoplado:", _txtAcoplado);

        // Row 3: Tipo Pesaje + Operador
        AddPairRow(tbl, 3, "Tipo Pesaje:", _cmbTipoPesaje, "Operador:", _cmbOperador);

        // Row 4: Cliente (Span + botón CRUD completo de Clientes)
        Button btnAddCli = AppTheme.CreateButton("CRUD", IconKind.Users, AppTheme.ButtonVariant.Secondary, (_, _) => _ = ExecuteUiSafeAsync(OpenClientesCrudAsync), "Abrir maestro CRUD de Clientes directo en Firebird (Crear / Editar / Eliminar)", _tip, 74, 28);
        AddFullSpanLookupRow(tbl, 4, "Cliente / RUT:", _cmbCliente, btnAddCli);

        // Row 5: Producto (Span + botón "+")
        Button btnAddProd = AppTheme.CreateButton("+", IconKind.Plus, AppTheme.ButtonVariant.Secondary, (_, _) => _ = ExecuteUiSafeAsync(() => OpenQuickCatalogAsync(isCliente: false)), "Crear Producto/Material nuevo directamente en Firebird", _tip, 36, 28);
        AddFullSpanLookupRow(tbl, 5, "Producto *:", _cmbProducto, btnAddProd);

        // Row 6: Chofer (Transportista removido por definición institucional)
        AddFullSpanTextRow(tbl, 6, "Chofer:", _cmbChofer);

        // Row 7: Origen + Destino
        AddPairRow(tbl, 7, "Origen:", _cmbOrigen, "Destino:", _cmbDestino);

        // Row 8: Bruto + Tara
        AddPairRow(tbl, 8, "Peso Bruto (kg):", _numBruto, "Peso Tara (kg):", _numTara);

        // Row 9: Neto + Auto + Swap
        FlowLayoutPanel netoFlow = new() { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
        _numNeto.Width = 100;
        _numNeto.Margin = new Padding(0, 2, 6, 2);
        _chkAutoNeto.Margin = new Padding(0, 6, 0, 2);
        netoFlow.Controls.AddRange([_numNeto, _chkAutoNeto]);

        Button btnSwap = AppTheme.CreateButton("Invertir Bruto/Tara", IconKind.Swap, AppTheme.ButtonVariant.Secondary, (_, _) => SwapBrutoTara(), "Intercambiar Bruto y Tara y recalcular Neto", _tip, 140, 28);
        AddPairRow(tbl, 9, "Peso Neto (kg):", netoFlow, "Acción Pesos:", btnSwap);

        // Row 10: Cantidad Fardos + Guía Despacho
        AddPairRow(tbl, 10, "Cant. Fardos:", _numFardos, "Guía Despacho:", _txtGuia);

        // Row 11: Fecha/Hora Entrada + Salida
        FlowLayoutPanel ingFlow = new() { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
        _dtpIngreso.Width = 94;
        _dtpIngreso.Margin = new Padding(0, 2, 4, 2);
        _txtHoraIng.Width = 54;
        _txtHoraIng.Margin = new Padding(0, 2, 0, 2);
        ingFlow.Controls.AddRange([_dtpIngreso, _txtHoraIng]);

        FlowLayoutPanel salFlow = new() { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty };
        _dtpSalida.Width = 90;
        _dtpSalida.Margin = new Padding(0, 2, 4, 2);
        _txtHoraSal.Width = 52;
        _txtHoraSal.Margin = new Padding(0, 2, 4, 2);
        Button btnNow = AppTheme.CreateButton("Ahora", IconKind.Clock, AppTheme.ButtonVariant.Secondary, (_, _) => StampNow(), "Actualizar fecha/hora actual", _tip, 74, 28);
        salFlow.Controls.AddRange([_dtpSalida, _txtHoraSal, btnNow]);

        AddPairRow(tbl, 11, "Entrada Planta:", ingFlow, "Salida Planta:", salFlow);

        // Row 12: Observación 1 (Span)
        AddFullSpanTextRow(tbl, 12, "Observación 1:", _txtObs1);

        // Row 13: Observación 2 + Anulado
        AddPairRow(tbl, 13, "Observación 2:", _txtObs2, "Estado Ticket:", _chkAnulado);

        scrollBody.Controls.Add(tbl);

        // Sticky Editor Action Bar
        Panel editorFooter = new() { Dock = DockStyle.Bottom, Height = 52, BackColor = Color.FromArgb(248, 250, 252), Padding = new Padding(10, 9, 10, 9) };
        editorFooter.Paint += (_, e) =>
        {
            using Pen p = new(AppTheme.CardBorder, 1f);
            e.Graphics.DrawLine(p, 0, 0, editorFooter.Width, 0);
        };

        FlowLayoutPanel eFlow = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        Button btnSave = AppTheme.CreateButton("Grabar en Firebird", IconKind.Save, AppTheme.ButtonVariant.Success, (_, _) => _ = ExecuteUiSafeAsync(ConfirmAndSaveEditorAsync), "Validar, probar Dry-Run y grabar ticket en Firebird remoto", _tip, 152, 34);
        Button btnDryRun = AppTheme.CreateButton("Probar Dry-Run", IconKind.Play, AppTheme.ButtonVariant.Primary, (_, _) => OpenDryRunOnlyModal(), "Ejecutar prueba SQL con ROLLBACK inmediato sin escribir filas en Firebird", _tip, 132, 34);
        Button btnToPreview = AppTheme.CreateButton("Ver Ticket 1:1", IconKind.TicketPdf, AppTheme.ButtonVariant.Gold, (_, _) => ShowDraftPreviewTab(), "Renderizar vista previa visual 1:1 del borrador actual", _tip, 124, 34);
        eFlow.Controls.AddRange([btnSave, btnDryRun, btnToPreview]);
        editorFooter.Controls.Add(eFlow);

        tabEditor.Controls.Add(scrollBody);
        tabEditor.Controls.Add(_editorBannerPanel);
        tabEditor.Controls.Add(editorFooter);

        // Tab 2: Live Ticket Preview
        Button btnSrcDraft = AppTheme.CreateButton("Borrador", IconKind.Edit, AppTheme.ButtonVariant.Secondary, (_, _) => { _previewEditorDraft = true; RefreshLivePreviewCanvas(); }, "Previsualizar el borrador actual del editor", _tip, 92, 30);
        Button btnSrcGrid = AppTheme.CreateButton("Seleccionado", IconKind.Search, AppTheme.ButtonVariant.Secondary, (_, _) => { _previewEditorDraft = false; RefreshLivePreviewCanvas(); }, "Previsualizar el ticket seleccionado en la grilla", _tip, 112, 30);
        Button btnZOut = AppTheme.CreateButton("Alejar", IconKind.ZoomOut, AppTheme.ButtonVariant.Secondary, (_, _) => AdjustPreviewZoom(-0.1f), "Alejar vista", _tip, 76, 30);
        Button btnFit = AppTheme.CreateButton("Ajustar", IconKind.FitWidth, AppTheme.ButtonVariant.Secondary, (_, _) => _previewCanvas.FitWidth(), "Ajustar al ancho", _tip, 84, 30);
        Button btnZIn = AppTheme.CreateButton("Acercar", IconKind.ZoomIn, AppTheme.ButtonVariant.Secondary, (_, _) => AdjustPreviewZoom(0.1f), "Acercar vista", _tip, 82, 30);
        Button btnExportPdf = AppTheme.CreateButton("Guardar PDF", IconKind.TicketPdf, AppTheme.ButtonVariant.Success, (_, _) => ExportCurrentPreviewPdf(openAfter: false), "Guardar PDF vectorial", _tip, 112, 30);
        Button btnOpenPdf = AppTheme.CreateButton("Abrir PDF", IconKind.OpenExternal, AppTheme.ButtonVariant.Primary, (_, _) => ExportCurrentPreviewPdf(openAfter: true), "Generar y abrir PDF", _tip, 98, 30);
        Button btnPrintPrev = AppTheme.CreateButton("Imprimir", IconKind.Printer, AppTheme.ButtonVariant.Gold, (_, _) => PrintCurrentPreview(), "Imprimir Ticket", _tip, 92, 30);
        Panel prevBar = AppTheme.BuildAutoWrapToolbar(
            Color.White,
            AppTheme.CardBorder,
            AppTheme.AccentBlue,
            new Padding(8, 6, 8, 6),
            btnSrcDraft, btnSrcGrid, btnZOut, btnFit, btnZIn, btnExportPdf, btnOpenPdf, btnPrintPrev, _lblPreviewSource);

        _displayOptionsPanel.LoadFromOptions(_workspace.TicketOptions);
        _displayOptionsPanel.OptionsChanged += (_, _) => OnUniversalDisplayOptionsChanged(_displayOptionsPanel.BuildOptions());

        tabPreview.Controls.Add(_previewCanvas);
        tabPreview.Controls.Add(_displayOptionsPanel);
        tabPreview.Controls.Add(prevBar);

        _rightTabs.TabPages.Add(tabEditor);
        _rightTabs.TabPages.Add(tabPreview);
        _rightTabs.SelectedIndexChanged += (_, _) =>
        {
            if (_rightTabs.SelectedIndex == 1)
            {
                RefreshLivePreviewCanvas();
            }
        };

        host.Controls.Add(_rightTabs);
        return btnSave;
    }

    private static void AddPairRow(TableLayoutPanel tbl, int row, string lbl1, Control c1, string lbl2, Control c2)
    {
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Label l1 = new() { Text = lbl1, Font = AppTheme.FontSmallBold, AutoSize = true, Margin = new Padding(0, 7, 4, 5), ForeColor = AppTheme.TextPrimary };
        Label l2 = new() { Text = lbl2, Font = AppTheme.FontSmallBold, AutoSize = true, Margin = new Padding(10, 7, 4, 5), ForeColor = AppTheme.TextPrimary };
        c1.Dock = c1 is FlowLayoutPanel fl1 ? (fl1.Dock == DockStyle.Fill ? DockStyle.Fill : DockStyle.None) : DockStyle.Fill;
        c2.Dock = c2 is FlowLayoutPanel fl2 ? (fl2.Dock == DockStyle.Fill ? DockStyle.Fill : DockStyle.None) : (c2 is CheckBox || c2 is Button ? DockStyle.None : DockStyle.Fill);
        c1.Margin = new Padding(0, 3, 4, 4);
        c2.Margin = new Padding(0, 3, 0, 4);

        tbl.Controls.Add(l1, 0, row);
        tbl.Controls.Add(c1, 1, row);
        tbl.Controls.Add(l2, 2, row);
        tbl.Controls.Add(c2, 3, row);
    }

    private static void AddFullSpanLookupRow(TableLayoutPanel tbl, int row, string label, Control combo, Button addBtn)
    {
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Label lbl = new() { Text = label, Font = AppTheme.FontSmallBold, AutoSize = true, Margin = new Padding(0, 7, 4, 5), ForeColor = AppTheme.TextPrimary };

        Panel wrap = new() { Dock = DockStyle.Fill, Height = 30, Margin = new Padding(0, 3, 0, 4) };
        addBtn.Dock = DockStyle.Right;
        combo.Dock = DockStyle.Fill;
        wrap.Controls.Add(combo);
        wrap.Controls.Add(addBtn);

        tbl.Controls.Add(lbl, 0, row);
        tbl.Controls.Add(wrap, 1, row);
        tbl.SetColumnSpan(wrap, 3);
    }

    private static void AddFullSpanTextRow(TableLayoutPanel tbl, int row, string label, Control input)
    {
        tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Label lbl = new() { Text = label, Font = AppTheme.FontSmallBold, AutoSize = true, Margin = new Padding(0, 7, 4, 5), ForeColor = AppTheme.TextPrimary };
        input.Dock = DockStyle.Fill;
        input.Margin = new Padding(0, 3, 0, 4);
        tbl.Controls.Add(lbl, 0, row);
        tbl.Controls.Add(input, 1, row);
        tbl.SetColumnSpan(input, 3);
    }

    private void InitializeStaticCombos()
    {
        _suppressEvents = true;
        PopulateEndpointCombo();

        _cmbFilterStatus.Items.AddRange([
            new ComboItem<TicketStatusFilter>(TicketStatusFilter.All, "Todos los Estados"),
            new ComboItem<TicketStatusFilter>(TicketStatusFilter.Completed, "Completados"),
            new ComboItem<TicketStatusFilter>(TicketStatusFilter.InTransit, "En Tránsito (1ª)"),
            new ComboItem<TicketStatusFilter>(TicketStatusFilter.Annulled, "Anulados")
        ]);
        _cmbFilterStatus.SelectedIndex = 0;

        _cmbFilterLimit.Items.AddRange([150, 300, 600, 1200]);
        _cmbFilterLimit.SelectedIndex = 0;

        _cmbWriteMode.Items.AddRange([
            new ComboItem<TicketWriteMode>(TicketWriteMode.CreateCompleted, "Crear Ticket Completo"),
            new ComboItem<TicketWriteMode>(TicketWriteMode.CreateInTransit, "Crear 1ª Medición (Tránsito)"),
            new ComboItem<TicketWriteMode>(TicketWriteMode.UpdateExisting, "Modificar Ticket Existente"),
            new ComboItem<TicketWriteMode>(TicketWriteMode.CompleteTransitToPesajes, "Completar 2ª -> DBPESAJES")
        ]);
        _cmbWriteMode.SelectedIndex = 0;
        _suppressEvents = false;
    }

    private void PopulateEndpointCombo()
    {
        _cmbEndpoint.Items.Clear();
        foreach (FirebirdEndpointConfig ep in _endpoints)
        {
            _cmbEndpoint.Items.Add(new ComboItem<FirebirdEndpointConfig>(ep, ep.EndpointSummary));
        }

        int selIdx = _endpoints.FindIndex(e => string.Equals(e.Id, _activeEndpoint.Id, StringComparison.Ordinal));
        _cmbEndpoint.SelectedIndex = Math.Max(0, selIdx);
    }

    private void ConfigureGridAndContextMenu()
    {
        AppTheme.StyleDataGridView(_dgvTickets);
        _dgvTickets.AutoGenerateColumns = false;
        _dgvTickets.Columns.AddRange([
            new DataGridViewTextBoxColumn { Name = "Folio", HeaderText = "Folio", DataPropertyName = "FolioFormateado", FillWeight = 11 },
            new DataGridViewTextBoxColumn { Name = "Estado", HeaderText = "Estado", DataPropertyName = "EstadoTexto", FillWeight = 14 },
            new DataGridViewTextBoxColumn { Name = "Fecha", HeaderText = "Ingreso", DataPropertyName = "FechaHoraIngresoTexto", FillWeight = 16 },
            new DataGridViewTextBoxColumn { Name = "Patente", HeaderText = "Patente", DataPropertyName = "PatenteConAcoplado", FillWeight = 11 },
            new DataGridViewTextBoxColumn { Name = "Cliente", HeaderText = "Cliente / Proveedor", DataPropertyName = "ClienteResumen", FillWeight = 23 },
            new DataGridViewTextBoxColumn { Name = "Producto", HeaderText = "Material / Producto", DataPropertyName = "ProductoResumen", FillWeight = 22 },
            new DataGridViewTextBoxColumn { Name = "Bruto", HeaderText = "Bruto kg", DataPropertyName = "PesoBrutoKg", FillWeight = 10, DefaultCellStyle = { Format = "N0", Alignment = DataGridViewContentAlignment.MiddleRight } },
            new DataGridViewTextBoxColumn { Name = "Tara", HeaderText = "Tara kg", DataPropertyName = "PesoTaraKg", FillWeight = 10, DefaultCellStyle = { Format = "N0", Alignment = DataGridViewContentAlignment.MiddleRight } },
            new DataGridViewTextBoxColumn { Name = "Neto", HeaderText = "Neto kg", DataPropertyName = "PesoNetoKg", FillWeight = 10, DefaultCellStyle = { Format = "N0", Alignment = DataGridViewContentAlignment.MiddleRight, Font = AppTheme.FontSmallBold } }
        ]);

        _dgvTickets.SelectionChanged += (_, _) => OnGridSelectionChanged();
        _dgvTickets.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) EditSelectedTicket(completeTransit: false);
        };
        _dgvTickets.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || _dgvTickets.Rows[e.RowIndex].DataBoundItem is not TicketPesajeRecord rec) return;
            if (rec.Anulado)
            {
                e.CellStyle!.ForeColor = AppTheme.AccentRed;
            }
            else if (rec.StorageLocation == TicketStorageLocation.DbTransito)
            {
                e.CellStyle!.BackColor = Color.FromArgb(254, 243, 199);
                e.CellStyle.ForeColor = Color.FromArgb(146, 64, 14);
            }
        };

        _gridMenu.Items.Add("Usar como Modelo -> Crear Nuevo Ticket", IconFactory.GetIcon(IconKind.Clone, AppTheme.AccentEmerald), (_, _) => CloneSelectedAsModel());
        _gridMenu.Items.Add("Modificar Ticket en Firebird", IconFactory.GetIcon(IconKind.Edit, AppTheme.AccentBlue), (_, _) => EditSelectedTicket(completeTransit: false));
        _gridMenu.Items.Add("Completar 2ª Medición (DBTRANSITO -> DBPESAJES)", IconFactory.GetIcon(IconKind.Check, AppTheme.AccentGold), (_, _) => EditSelectedTicket(completeTransit: true));
        _gridMenu.Items.Add(new ToolStripSeparator());
        _gridMenu.Items.Add("Abrir Visor / Exportar PDF...", IconFactory.GetIcon(IconKind.TicketPdf, AppTheme.AccentCyan), (_, _) => OpenSelectedPdfModal());
        _gridMenu.Items.Add("Anular / Reactivar Ticket", IconFactory.GetIcon(IconKind.Ban, AppTheme.AccentAmber), (_, _) => _ = ExecuteUiSafeAsync(ToggleAnnulSelectedAsync));
        _gridMenu.Items.Add("Eliminar Físicamente de Firebird...", IconFactory.GetIcon(IconKind.Trash, AppTheme.AccentRed), (_, _) => _ = ExecuteUiSafeAsync(DeleteSelectedPermanentlyAsync));

        _dgvTickets.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
            {
                DataGridView.HitTestInfo hit = _dgvTickets.HitTest(e.X, e.Y);
                if (hit.RowIndex >= 0)
                {
                    _dgvTickets.ClearSelection();
                    _dgvTickets.Rows[hit.RowIndex].Selected = true;
                    _gridMenu.Show(_dgvTickets, e.Location);
                }
            }
        };
    }

    private void WireEditorEvents()
    {
        _cmbEndpoint.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressEvents || _cmbEndpoint.SelectedItem is not ComboItem<FirebirdEndpointConfig> item) return;
            _activeEndpoint = item.Value;
            _ = ExecuteUiSafeAsync(LoadPlantDataAndTicketsAsync);
        };

        _cmbWriteMode.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressEvents || _cmbWriteMode.SelectedItem is not ComboItem<TicketWriteMode> modeItem) return;
            _currentMode = modeItem.Value;
            _chkAdvanceCounter.Enabled = _currentMode is TicketWriteMode.CreateCompleted or TicketWriteMode.CreateInTransit;
            if (_currentMode is TicketWriteMode.CreateCompleted or TicketWriteMode.CreateInTransit && _lastFolioSnapshot is { Reachable: true })
            {
                _numFolio.Value = Math.Clamp(_lastFolioSnapshot.NextAvailableFolio, 1, 99999999);
            }

            UpdateEditorBanner();
            RecalculateNetWeight();
        };

        _cmbPatente.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressEvents || _clonedFromFolio.HasValue) return;
            if (_cmbPatente.SelectedItem is ComboItem<CatalogCamionItem> truck)
            {
                if (!string.IsNullOrWhiteSpace(truck.Value.Acoplado)) _txtAcoplado.Text = truck.Value.Acoplado;
                if (truck.Value.TaraRegistrada > 0 && _numTara.Value == 0) _numTara.Value = truck.Value.TaraRegistrada;
                if (!string.IsNullOrWhiteSpace(truck.Value.CodigoChofer)) SelectComboByCode(_cmbChofer, truck.Value.CodigoChofer);
            }
        };

        _numFolio.ValueChanged += (_, _) =>
        {
            if (!_suppressEvents) UpdateEditorBanner();
        };
        _numBruto.ValueChanged += (_, _) => RecalculateNetWeight();
        _numTara.ValueChanged += (_, _) => RecalculateNetWeight();
        _chkAutoNeto.CheckedChanged += (_, _) => RecalculateNetWeight();

        foreach (ComboBox lookup in new[] { _cmbCliente, _cmbProducto, _cmbChofer, _cmbOrigen, _cmbDestino })
        {
            lookup.Leave += (_, _) => SnapComboByUniqueSubstring(lookup);
        }
    }

    private static void SnapComboByUniqueSubstring(ComboBox cmb)
    {
        if (cmb.SelectedIndex >= 0 || string.IsNullOrWhiteSpace(cmb.Text)) return;
        string needle = cmb.Text.Trim();
        int matchIdx = -1;
        for (int i = 0; i < cmb.Items.Count; i++)
        {
            string display = cmb.Items[i]?.ToString() ?? string.Empty;
            if (display.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                if (matchIdx >= 0)
                {
                    return; // Más de una coincidencia: respetar entrada libre del operador
                }

                matchIdx = i;
            }
        }

        if (matchIdx >= 0)
        {
            cmb.SelectedIndex = matchIdx;
        }
    }

    private void HandleFormKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F5)
        {
            e.Handled = true;
            _ = ExecuteUiSafeAsync(RefreshTicketsGridAsync);
        }
        else if (e.Control && e.KeyCode == Keys.N)
        {
            e.Handled = true;
            StartNewBlankTicket();
        }
        else if (e.Control && e.KeyCode == Keys.F)
        {
            e.Handled = true;
            _txtFilterSearch.Focus();
            _txtFilterSearch.SelectAll();
        }
    }

    private async Task ExecuteUiSafeAsync(Func<Task> action)
    {
        if (IsDisposed || _isUiBusy || _formCts.IsCancellationRequested)
        {
            return;
        }

        _isUiBusy = true;
        _btnSaveTicket.Enabled = false;
        UseWaitCursor = true;
        try
        {
            await action().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
            {
                _lblStatusBottom.Text = "Operación cancelada o tiempo de espera agotado.";
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _lblStatusBottom.Text = $"Error: {ex.Message}";
                MessageBox.Show(this, ex.Message, "Operación Firebird", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            _isUiBusy = false;
            if (!IsDisposed)
            {
                _btnSaveTicket.Enabled = true;
                UseWaitCursor = false;
            }
        }
    }

    private CancellationTokenSource CreateOperationCts(int timeoutSeconds = 25)
    {
        CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(_formCts.Token);
        linked.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        return linked;
    }

    private async Task LoadPlantDataAndTicketsAsync()
    {
        using CancellationTokenSource opCts = CreateOperationCts();
        _lblStatusBottom.Text = $"Conectando directamente a {_activeEndpoint.Nombre} ({_activeEndpoint.ServidorIp}:{_activeEndpoint.Puerto})...";
        _lastFolioSnapshot = await _repo.GetFolioSnapshotAsync(_activeEndpoint, opCts.Token).ConfigureAwait(true);

        if (!_lastFolioSnapshot.Reachable)
        {
            _lblKpiEstado.Text = "SIN CONEXIÓN TCP";
            _lblKpiEstado.ForeColor = AppTheme.AccentRed;
            _lblKpiTotal.Text = "0";
            _lblKpiTransito.Text = "0";
            _lblKpiAnulados.Text = "0";
            _lblKpiHoyRecepcion.Text = "0";
            _lblKpiHoyMovInterno.Text = "0";
            _lblKpiHoyDespacho.Text = "0";
            _lblKpiNextFolio.Text = "-";
            _lblStatusBottom.Text = _lastFolioSnapshot.Message;
            _dgvTickets.DataSource = null;
            return;
        }

        _lblKpiEstado.Text = $"ONLINE · {_lastFolioSnapshot.SchemaName}";
        _lblKpiEstado.ForeColor = AppTheme.AccentEmerald;
        _lblKpiNextFolio.Text = _lastFolioSnapshot.NextAvailableFolio.ToString("D6", CultureInfo.InvariantCulture);

        _catalogs = await _repo.LoadCatalogBundleAsync(_activeEndpoint, opCts.Token).ConfigureAwait(true);
        BindCatalogCombos();

        await RefreshTicketsGridCoreAsync(refreshSnapshot: false, opCts.Token).ConfigureAwait(true);
        StartNewBlankTicket();
    }

    private Task RefreshTicketsGridAsync()
    {
        return RefreshTicketsGridCoreAsync(refreshSnapshot: true, CancellationToken.None);
    }

    private async Task RefreshTicketsGridCoreAsync(bool refreshSnapshot, CancellationToken externalCt)
    {
        using CancellationTokenSource opCts = externalCt.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(_formCts.Token, externalCt)
            : CreateOperationCts();

        TicketFilterCriteria criteria = new()
        {
            SearchText = _txtFilterSearch.Text.Trim(),
            Status = _cmbFilterStatus.SelectedItem is ComboItem<TicketStatusFilter> st ? st.Value : TicketStatusFilter.All,
            UseDateRange = _chkDateRange.Checked,
            FechaDesde = DateOnly.FromDateTime(_dtpFilterDesde.Value),
            FechaHasta = DateOnly.FromDateTime(_dtpFilterHasta.Value),
            MaxRows = _cmbFilterLimit.SelectedItem is int lim ? lim : 150
        };

        if (refreshSnapshot)
        {
            _lastFolioSnapshot = await _repo.GetFolioSnapshotAsync(_activeEndpoint, opCts.Token).ConfigureAwait(true);
        }

        DailyTicketKpiSummary daily = await _repo.GetDailyKpiSummaryAsync(_activeEndpoint, DateOnly.FromDateTime(DateTime.Today), opCts.Token).ConfigureAwait(true);
        IReadOnlyList<TicketPesajeRecord> list = await _repo.SearchTicketsAsync(_activeEndpoint, criteria, opCts.Token).ConfigureAwait(true);
        _currentRows = [.. list];

        _dgvTickets.DataSource = null;
        _dgvTickets.DataSource = _currentRows;

        int inTransit = _currentRows.Count(x => x.StorageLocation == TicketStorageLocation.DbTransito);
        int annulled = _currentRows.Count(x => x.Anulado);
        _lblKpiTotal.Text = $"{_currentRows.Count:N0} registros (Hoy: {daily.TotalHoyCount:N0})";
        _lblKpiTransito.Text = $"{Math.Max(daily.EnTransitoActivosCount, inTransit):N0} activos";
        _lblKpiAnulados.Text = $"{annulled:N0} vista ({daily.AnuladosHoyCount:N0} hoy)";
        _lblKpiHoyRecepcion.Text = $"{daily.HoyRecepcionCount:N0} ticket(s)";
        _lblKpiHoyMovInterno.Text = $"{daily.HoyMovimientoInternoCount:N0} ticket(s)";
        _lblKpiHoyDespacho.Text = $"{daily.HoyDespachoCount:N0} ticket(s)";
        if (_lastFolioSnapshot is { Reachable: true })
        {
            _lblKpiEstado.Text = $"ONLINE · {_lastFolioSnapshot.SchemaName}";
            _lblKpiEstado.ForeColor = AppTheme.AccentEmerald;
            _lblKpiNextFolio.Text = $"{_lastFolioSnapshot.NextAvailableFolio:D6} (Máx {_lastFolioSnapshot.MaxPesajeFolio})";
            _lblStatusBottom.Text = _lastFolioSnapshot.Message;
        }

        OnGridSelectionChanged();
    }

    private void BindCatalogCombos()
    {
        _suppressEvents = true;

        _cmbPatente.Items.Clear();
        foreach (CatalogCamionItem c in _catalogs.Camiones)
        {
            _cmbPatente.Items.Add(new ComboItem<CatalogCamionItem>(c, c.Patente));
        }

        _cmbTipoPesaje.Items.Clear();
        foreach (CatalogTipoPesajeItem tp in _catalogs.TiposPesaje)
        {
            _cmbTipoPesaje.Items.Add(new ComboItem<CatalogTipoPesajeItem>(tp, tp.DisplayLabel));
        }
        if (_cmbTipoPesaje.Items.Count > 0) _cmbTipoPesaje.SelectedIndex = 0;

        _cmbOperador.Items.Clear();
        foreach (CatalogUsuarioItem u in _catalogs.Usuarios)
        {
            _cmbOperador.Items.Add(new ComboItem<CatalogUsuarioItem>(u, u.DisplayLabel));
        }

        _cmbCliente.Items.Clear();
        foreach (CatalogClienteItem cl in _catalogs.Clientes)
        {
            _cmbCliente.Items.Add(new ComboItem<CatalogClienteItem>(cl, cl.DisplayLabel));
        }

        _cmbProducto.Items.Clear();
        foreach (CatalogProductoItem pr in _catalogs.Productos)
        {
            _cmbProducto.Items.Add(new ComboItem<CatalogProductoItem>(pr, pr.DisplayLabel));
        }

        _cmbChofer.Items.Clear();
        foreach (CatalogChoferItem ch in _catalogs.Choferes)
        {
            _cmbChofer.Items.Add(new ComboItem<CatalogChoferItem>(ch, ch.DisplayLabel));
        }

        _cmbOrigen.Items.Clear();
        foreach (CatalogLugarItem o in _catalogs.Origenes)
        {
            _cmbOrigen.Items.Add(new ComboItem<CatalogLugarItem>(o, o.DisplayLabel));
        }

        _cmbDestino.Items.Clear();
        foreach (CatalogLugarItem d in _catalogs.Destinos)
        {
            _cmbDestino.Items.Add(new ComboItem<CatalogLugarItem>(d, d.DisplayLabel));
        }

        _suppressEvents = false;
    }

    private void OnGridSelectionChanged()
    {
        _selectedGridTicket = _dgvTickets.SelectedRows.Count > 0
            ? _dgvTickets.SelectedRows[0].DataBoundItem as TicketPesajeRecord
            : null;

        bool hasSel = _selectedGridTicket is not null;
        _btnCompleteTransit.Enabled = hasSel && _selectedGridTicket!.StorageLocation == TicketStorageLocation.DbTransito;
        _btnAnnulToggle.Enabled = hasSel;
        _btnAnnulToggle.Text = hasSel && _selectedGridTicket!.Anulado ? "  Reactivar" : "  Anular";
        AppTheme.EnsureButtonFitsText(_btnAnnulToggle, 92, 30);
        _btnDeletePerm.Enabled = hasSel;

        if (!_previewEditorDraft && _rightTabs.SelectedIndex == 1 && _selectedGridTicket is not null)
        {
            RefreshLivePreviewCanvas();
        }
    }

    private async Task LoadQuickFolioAsync(bool asModelClone)
    {
        string raw = _txtQuickFolio.Text.Trim().TrimStart('0');
        if (!long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long folio) || folio <= 0)
        {
            MessageBox.Show(this, "Ingrese un número de Folio válido para buscar en Firebird (ej: 2740).", "Buscar Folio", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        TicketPesajeRecord? rec = await _repo.GetTicketByFolioAsync(_activeEndpoint, folio).ConfigureAwait(true);
        if (rec is null)
        {
            MessageBox.Show(this, $"No se encontró el Folio {folio} en {_activeEndpoint.Nombre}.", "Folio no encontrado", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (asModelClone)
        {
            _lastFolioSnapshot = await _repo.GetFolioSnapshotAsync(_activeEndpoint).ConfigureAwait(true);
            long nextFree = _lastFolioSnapshot.Reachable ? _lastFolioSnapshot.NextAvailableFolio : rec.Folio + 1;
            LoadDraftIntoEditor(TicketTemplateCloner.BuildDraftFromModel(rec, nextFree));
            _rightTabs.SelectedIndex = 0;
            _lblStatusBottom.Text = $"Modelo cargado desde Folio {rec.FolioFormateado} -> Nuevo Folio sugerido {nextFree:D6}.";
        }
        else
        {
            LoadDraftIntoEditor(TicketTemplateCloner.BuildDraftForEdit(rec));
            _selectedGridTicket = rec;
            _previewEditorDraft = true;
            _rightTabs.SelectedIndex = 1;
            RefreshLivePreviewCanvas();
            _lblStatusBottom.Text = $"Visualizando y editando Folio {rec.FolioFormateado} directo de Firebird.";
        }
    }

    private void StartNewBlankTicket()
    {
        long nextFree = _lastFolioSnapshot is { Reachable: true } ? _lastFolioSnapshot.NextAvailableFolio : 1;
        TicketDraftInput blank = TicketTemplateCloner.BuildBlankDraft(nextFree, _catalogs, inTransit: false);
        LoadDraftIntoEditor(blank);
        _rightTabs.SelectedIndex = 0;
    }

    private void CloneSelectedAsModel()
    {
        if (_selectedGridTicket is null)
        {
            MessageBox.Show(this, "Seleccione un Ticket de la grilla o escriba un Folio en el cuadro superior.", "Clonar Modelo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        long nextFree = _lastFolioSnapshot is { Reachable: true } ? _lastFolioSnapshot.NextAvailableFolio : _selectedGridTicket.Folio + 1;
        TicketDraftInput cloned = TicketTemplateCloner.BuildDraftFromModel(_selectedGridTicket, nextFree);
        LoadDraftIntoEditor(cloned);
        _rightTabs.SelectedIndex = 0;
        _lblStatusBottom.Text = $"Ticket Folio {_selectedGridTicket.FolioFormateado} cargado como MODELO -> Nuevo Folio {nextFree:D6}.";
    }

    private void EditSelectedTicket(bool completeTransit)
    {
        if (_selectedGridTicket is null) return;
        TicketDraftInput draft = TicketTemplateCloner.BuildDraftForEdit(_selectedGridTicket, completeTransit);
        LoadDraftIntoEditor(draft);
        _rightTabs.SelectedIndex = 0;
    }

    private void LoadDraftIntoEditor(TicketDraftInput d)
    {
        _suppressEvents = true;

        _currentMode = d.WriteMode;
        _editingOriginalFolio = d.OriginalFolio;
        _editingOriginalLocation = d.OriginalLocation;
        _clonedFromFolio = d.ModelSourceFolio;

        _numFolio.Value = Math.Clamp(d.Folio, 1, 99999999);
        _numFolio.Enabled = d.WriteMode is TicketWriteMode.CreateCompleted or TicketWriteMode.CreateInTransit;
        SelectWriteModeCombo(d.WriteMode);

        _chkAdvanceCounter.Checked = d.AdvanceFolioCounterOnCreate;
        _chkAdvanceCounter.Enabled = d.WriteMode is TicketWriteMode.CreateCompleted or TicketWriteMode.CreateInTransit;
        _chkSyncCatalogs.Checked = d.SyncCatalogsIfMissing;

        _cmbPatente.Text = d.Patente;
        _txtAcoplado.Text = d.Acoplado;
        SelectComboByCode(_cmbTipoPesaje, d.TipoPesajeCodigo.ToString(CultureInfo.InvariantCulture));
        SelectComboOrText(_cmbOperador, d.UsuarioOperadorId > 0 ? d.UsuarioOperadorId.ToString(CultureInfo.InvariantCulture) : d.OperadorNombre, d.OperadorNombre);
        SelectComboOrText(_cmbCliente, d.RutCliente, string.IsNullOrWhiteSpace(d.NombreCliente) ? d.RutCliente : $"{d.RutCliente} - {d.NombreCliente}");
        SelectComboOrText(_cmbProducto, d.CodigoProducto, string.IsNullOrWhiteSpace(d.NombreProducto) ? d.CodigoProducto : $"{d.CodigoProducto} - {d.NombreProducto}");
        _silentTransportistaCodigo = d.CodigoTransportista;
        _silentTransportistaNombre = d.NombreTransportista;
        SelectComboOrText(_cmbChofer, d.CodigoChofer, string.IsNullOrWhiteSpace(d.NombreChofer) ? d.CodigoChofer : $"{d.CodigoChofer} - {d.NombreChofer}");
        SelectComboOrText(_cmbOrigen, d.CodigoOrigen, string.IsNullOrWhiteSpace(d.DescripcionOrigen) ? d.CodigoOrigen : $"{d.CodigoOrigen} - {d.DescripcionOrigen}");
        SelectComboOrText(_cmbDestino, d.CodigoDestino, string.IsNullOrWhiteSpace(d.DescripcionDestino) ? d.CodigoDestino : $"{d.CodigoDestino} - {d.DescripcionDestino}");

        _numBruto.Value = Math.Clamp(d.PesoBrutoKg, 0, 999999);
        _numTara.Value = Math.Clamp(d.PesoTaraKg, 0, 999999);
        _numNeto.Value = Math.Clamp(d.PesoNetoKg, 0, 999999);
        _numFardos.Value = Math.Clamp(d.CantidadFardos, 0, 99999);
        _txtGuia.Text = d.GuiaDespacho;

        _dtpIngreso.Value = d.FechaIngreso.ToDateTime(TimeOnly.MinValue);
        _txtHoraIng.Text = d.HoraIngreso.ToString("HH:mm", CultureInfo.InvariantCulture);
        _dtpSalida.Value = d.FechaSalida.ToDateTime(TimeOnly.MinValue);
        _txtHoraSal.Text = d.HoraSalida.ToString("HH:mm", CultureInfo.InvariantCulture);

        _txtObs1.Text = d.Observacion1;
        _txtObs2.Text = d.Observacion2;
        _chkAnulado.Checked = d.Anulado;

        _suppressEvents = false;
        UpdateEditorBanner();
        RecalculateNetWeight();
        _previewEditorDraft = true;
        RefreshLivePreviewCanvas();
    }

    private TicketDraftInput ReadDraftFromEditor()
    {
        TicketWriteMode mode = _cmbWriteMode.SelectedItem is ComboItem<TicketWriteMode> wm ? wm.Value : _currentMode;
        int tipoCod = _cmbTipoPesaje.SelectedItem is ComboItem<CatalogTipoPesajeItem> tp ? tp.Value.Codigo : 1;

        (string cliRut, string cliNom) = ResolveClienteFields();
        (string prdCod, string prdNom) = ResolveProductoFields();
        (string chCod, string chNom) = ResolveChoferFields();
        (string oriCod, string oriDesc) = ResolveLugarFields(_cmbOrigen);
        (string desCod, string desDesc) = ResolveLugarFields(_cmbDestino);
        (short usrId, string usrNom) = ResolveUsuarioFields();

        TimeOnly hIng = TimeOnly.TryParse(_txtHoraIng.Text.Trim(), CultureInfo.InvariantCulture, out TimeOnly parsedIn) ? parsedIn : new TimeOnly(8, 0);
        TimeOnly hSal = TimeOnly.TryParse(_txtHoraSal.Text.Trim(), CultureInfo.InvariantCulture, out TimeOnly parsedOut) ? parsedOut : hIng;

        return new TicketDraftInput
        {
            Folio = (long)_numFolio.Value,
            OriginalFolio = _editingOriginalFolio,
            OriginalLocation = _editingOriginalLocation,
            WriteMode = mode,
            AdvanceFolioCounterOnCreate = _chkAdvanceCounter.Checked,
            ModelSourceFolio = _clonedFromFolio,
            Patente = ChileanIdentifiers.NormalizePlate(_cmbPatente.Text),
            Acoplado = ChileanIdentifiers.NormalizePlate(_txtAcoplado.Text),
            TipoPesajeCodigo = tipoCod,
            RutCliente = cliRut,
            NombreCliente = cliNom,
            CodigoProducto = prdCod,
            NombreProducto = prdNom,
            CodigoTransportista = _silentTransportistaCodigo,
            NombreTransportista = _silentTransportistaNombre,
            CodigoChofer = chCod,
            NombreChofer = chNom,
            CodigoOrigen = oriCod,
            DescripcionOrigen = oriDesc,
            CodigoDestino = desCod,
            DescripcionDestino = desDesc,
            GuiaDespacho = _txtGuia.Text.Trim(),
            CantidadFardos = (int)_numFardos.Value,
            NetoInformadoKg = 0,
            PesoBrutoKg = (int)_numBruto.Value,
            PesoTaraKg = (int)_numTara.Value,
            PesoNetoKg = (int)_numNeto.Value,
            FechaIngreso = DateOnly.FromDateTime(_dtpIngreso.Value),
            HoraIngreso = hIng,
            FechaSalida = DateOnly.FromDateTime(_dtpSalida.Value),
            HoraSalida = hSal,
            UsuarioOperadorId = usrId,
            OperadorNombre = usrNom,
            Observacion1 = _txtObs1.Text.Trim(),
            Observacion2 = _txtObs2.Text.Trim(),
            Anulado = _chkAnulado.Checked,
            SyncCatalogsIfMissing = _chkSyncCatalogs.Checked
        };
    }

    private void UpdateEditorBanner()
    {
        long fl = (long)_numFolio.Value;
        (_editorBannerPanel.BackColor, _lblEditorMode.Text, _btnSaveTicket.Text) = _currentMode switch
        {
            TicketWriteMode.CreateCompleted when _clonedFromFolio.HasValue => (
                AppTheme.AccentEmerald,
                $"CREANDO NUEVO TICKET DESDE MODELO FOLIO {_clonedFromFolio.Value:D6}  ->  Nuevo Folio {fl:D6}",
                "  Crear Ticket en Firebird"),
            TicketWriteMode.CreateInTransit when _clonedFromFolio.HasValue => (
                AppTheme.AccentAmber,
                $"CREANDO 1ª MEDICIÓN DESDE MODELO {_clonedFromFolio.Value:D6}  ->  DBTRANSITO Folio {fl:D6}",
                "  Grabar en DBTRANSITO"),
            TicketWriteMode.CreateInTransit => (
                AppTheme.AccentAmber,
                $"NUEVA 1ª MEDICIÓN EN TRÁNSITO (DBTRANSITO)  ->  Folio {fl:D6}",
                "  Grabar en DBTRANSITO"),
            TicketWriteMode.CompleteTransitToPesajes => (
                AppTheme.AccentCyan,
                $"COMPLETANDO 2ª MEDICIÓN FOLIO {fl:D6} (DBTRANSITO -> DBPESAJES)",
                "  Completar y Guardar"),
            TicketWriteMode.UpdateExisting => (
                AppTheme.AccentBlue,
                $"MODIFICANDO TICKET EXISTENTE FOLIO {fl:D6} ({_editingOriginalLocation})",
                "  Actualizar en Firebird"),
            _ => (
                AppTheme.HeaderDark,
                $"CREANDO NUEVO TICKET COMPLETO EN FIREBIRD  ->  Folio {fl:D6}",
                "  Grabar Ticket Nuevo")
        };

        AppTheme.EnsureButtonFitsText(_btnSaveTicket, 152, 34);
    }

    private void RecalculateNetWeight()
    {
        if (!_chkAutoNeto.Checked) return;
        int calc = _currentMode == TicketWriteMode.CreateInTransit
            ? 0
            : Math.Abs((int)_numBruto.Value - (int)_numTara.Value);
        _numNeto.Value = Math.Clamp(calc, 0, 999999);
    }

    private void SwapBrutoTara()
    {
        decimal tmp = _numBruto.Value;
        _numBruto.Value = _numTara.Value;
        _numTara.Value = tmp;
        RecalculateNetWeight();
    }

    private void StampNow()
    {
        DateTime now = DateTime.Now;
        _dtpSalida.Value = now;
        _txtHoraSal.Text = now.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    private async Task AssignNextFreeFolioToEditorAsync()
    {
        _lastFolioSnapshot = await _repo.GetFolioSnapshotAsync(_activeEndpoint).ConfigureAwait(true);
        if (_lastFolioSnapshot.Reachable)
        {
            _numFolio.Value = Math.Clamp(_lastFolioSnapshot.NextAvailableFolio, 1, 99999999);
            _lblKpiNextFolio.Text = _lastFolioSnapshot.NextAvailableFolio.ToString("D6", CultureInfo.InvariantCulture);
            UpdateEditorBanner();
            RefreshLivePreviewCanvas();
        }
    }

    private void ShowDraftPreviewTab()
    {
        _previewEditorDraft = true;
        _rightTabs.SelectedIndex = 1;
        RefreshLivePreviewCanvas();
        _previewCanvas.FitWidth();
    }

    private void OpenDryRunOnlyModal()
    {
        TicketDraftInput draft = ReadDraftFromEditor();
        using DryRunConfirmDialog dlg = new(
            _repo,
            _activeEndpoint,
            draft,
            _catalogs.BasculaHeader,
            testOnly: true,
            _workspace.TicketOptions,
            OnUniversalDisplayOptionsChanged);
        dlg.ShowDialog(this);
    }

    private async Task ConfirmAndSaveEditorAsync()
    {
        TicketDraftInput draft = ReadDraftFromEditor();
        List<string> errors = TicketTemplateCloner.ValidateDraft(draft);
        if (errors.Count > 0)
        {
            MessageBox.Show(this, string.Join("\n• ", ["Corrija los siguientes campos:", .. errors]), "Validación de Ticket", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using DryRunConfirmDialog confirmDlg = new(
            _repo,
            _activeEndpoint,
            draft,
            _catalogs.BasculaHeader,
            testOnly: false,
            _workspace.TicketOptions,
            OnUniversalDisplayOptionsChanged);
        if (confirmDlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        using CancellationTokenSource opCts = CreateOperationCts();
        TicketOperationResult opRes = await _repo.SaveTicketAsync(_activeEndpoint, draft, opCts.Token).ConfigureAwait(true);
        _lblStatusBottom.Text = opRes.SummaryMessage;

        _catalogs = await _repo.LoadCatalogBundleAsync(_activeEndpoint, opCts.Token).ConfigureAwait(true);
        BindCatalogCombos();
        await RefreshTicketsGridCoreAsync(refreshSnapshot: true, opCts.Token).ConfigureAwait(true);

        SelectRowByFolio(opRes.FolioAfectado);
        if (opRes.SavedTicket is not null)
        {
            _selectedGridTicket = opRes.SavedTicket;
            LoadDraftIntoEditor(TicketTemplateCloner.BuildDraftForEdit(opRes.SavedTicket));
            _previewEditorDraft = true;
            RefreshLivePreviewCanvas();
        }

        using TicketOperationResultDialog resultDlg = new(_activeEndpoint, opRes, draft.WriteMode, draft.ModelSourceFolio);
        resultDlg.ShowDialog(this);
        if (resultDlg.OpenPdfRequested)
        {
            OpenSelectedPdfModal();
        }
    }

    private async Task ToggleAnnulSelectedAsync()
    {
        if (_selectedGridTicket is null) return;
        bool newAnnulled = !_selectedGridTicket.Anulado;
        string motivo = newAnnulled ? "Anulado desde Tickets Firebird Directo" : "Reactivado en Firebird";
        string promptVerb = newAnnulled ? "anular" : "reactivar";

        if (MessageBox.Show(
                this,
                $"¿Confirma {promptVerb} el Ticket Folio {_selectedGridTicket.FolioFormateado} ({_selectedGridTicket.PatenteConAcoplado}) en {_activeEndpoint.Nombre}?",
                "Confirmar Cambio de Estado",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        (short opId, _) = ResolveUsuarioFields();
        if (opId == 0 && _catalogs.Usuarios.Count > 0)
        {
            opId = _catalogs.Usuarios[0].CodigoId;
        }
        TicketOperationResult res = await _repo.SetAnnulledAsync(
            _activeEndpoint,
            _selectedGridTicket.Folio,
            _selectedGridTicket.StorageLocation,
            newAnnulled,
            motivo,
            opId).ConfigureAwait(true);

        await RefreshTicketsGridAsync().ConfigureAwait(true);
        SelectRowByFolio(_selectedGridTicket.Folio);
        _lblStatusBottom.Text = res.SummaryMessage;
    }

    private async Task DeleteSelectedPermanentlyAsync()
    {
        if (_selectedGridTicket is null) return;
        using ConfirmDeleteTicketDialog dlg = new(_activeEndpoint, _selectedGridTicket);
        if (dlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        TicketOperationResult res = await _repo.DeleteTicketPermanentlyAsync(
            _activeEndpoint,
            _selectedGridTicket.Folio,
            dlg.AdjustCounterIfLast).ConfigureAwait(true);

        await RefreshTicketsGridAsync().ConfigureAwait(true);
        StartNewBlankTicket();
        _lblStatusBottom.Text = res.SummaryMessage;
        MessageBox.Show(this, res.SummaryMessage, "Eliminación Firebird Completada", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void OpenSelectedPdfModal()
    {
        TicketPesajeRecord? target = _selectedGridTicket;
        if (target is null)
        {
            target = TicketTemplateCloner.ToPreviewRecord(ReadDraftFromEditor(), _activeEndpoint.Plant, _activeEndpoint.SchemaKind, _catalogs.BasculaHeader);
        }

        using TicketPdfModalDialog dlg = new(
            TicketPdfDocumentModel.FromRecord(target, "FirebirdDirecto", _workspace.TicketOptions),
            _workspace.TicketOptions,
            OnUniversalDisplayOptionsChanged);
        dlg.ShowDialog(this);
    }

    private async Task OpenClientesCrudAsync()
    {
        (short opId, _) = ResolveUsuarioFields();
        string initialSearch = ChileanIdentifiers.ExtractRutBody(_cmbCliente.Text);
        using ClientesCrudDialog dlg = new(_repo, _activeEndpoint, opId, initialSearch);
        dlg.ShowDialog(this);

        _catalogs = await _repo.LoadCatalogBundleAsync(_activeEndpoint).ConfigureAwait(true);
        BindCatalogCombos();

        if (dlg.SelectedOrSavedCliente is not null)
        {
            SelectComboOrText(_cmbCliente, dlg.SelectedOrSavedCliente.RutSinDv, dlg.SelectedOrSavedCliente.DisplayLabel);
            RefreshLivePreviewCanvas();
        }
    }

    private async Task OpenQuickCatalogAsync(bool isCliente)
    {
        using QuickCatalogDialog dlg = new(_repo, _activeEndpoint, isCliente);
        if (dlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _catalogs = await _repo.LoadCatalogBundleAsync(_activeEndpoint).ConfigureAwait(true);
        BindCatalogCombos();

        if (isCliente && dlg.CreatedCliente is not null)
        {
            SelectComboOrText(_cmbCliente, dlg.CreatedCliente.RutSinDv, dlg.CreatedCliente.DisplayLabel);
        }
        else if (!isCliente && dlg.CreatedProducto is not null)
        {
            SelectComboOrText(_cmbProducto, dlg.CreatedProducto.Codigo, dlg.CreatedProducto.DisplayLabel);
        }
    }

    private void OpenEndpointsConfig()
    {
        using EndpointsConfigDialog dlg = new(_repo, _endpoints, _workspace.DefaultEndpointId);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        _endpoints = [.. dlg.Endpoints];
        _workspace.Endpoints = _endpoints;
        _workspace.DefaultEndpointId = dlg.DefaultEndpointId;
        _configStore.SaveWorkspace(_workspace);
        _activeEndpoint = ResolveDefaultEndpoint(_workspace, _endpoints);

        _suppressEvents = true;
        PopulateEndpointCombo();
        _suppressEvents = false;
        _ = ExecuteUiSafeAsync(LoadPlantDataAndTicketsAsync);
    }

    private void OnUniversalDisplayOptionsChanged(TicketDisplayOptions nextOptions)
    {
        _workspace.TicketOptions = nextOptions.Clone();
        _configStore.SaveWorkspace(_workspace);
        _displayOptionsPanel.LoadFromOptions(_workspace.TicketOptions);
        RefreshLivePreviewCanvas();
    }

    private static FirebirdEndpointConfig ResolveDefaultEndpoint(EndpointWorkspaceConfig ws, List<FirebirdEndpointConfig> list)
    {
        return list.FirstOrDefault(e => string.Equals(e.Id, ws.DefaultEndpointId, StringComparison.OrdinalIgnoreCase))
            ?? list.FirstOrDefault(e => e.EsPorDefecto)
            ?? list.FirstOrDefault(e => string.Equals(e.Id, CorporateConstants.DefaultEndpointId, StringComparison.OrdinalIgnoreCase))
            ?? list[0];
    }

    private TicketPdfDocumentModel BuildCurrentPreviewModel()
    {
        TicketPesajeRecord rec = _previewEditorDraft || _selectedGridTicket is null
            ? TicketTemplateCloner.ToPreviewRecord(ReadDraftFromEditor(), _activeEndpoint.Plant, _activeEndpoint.SchemaKind, _catalogs.BasculaHeader)
            : _selectedGridTicket;

        return TicketPdfDocumentModel.FromRecord(rec, "FirebirdDirecto", _workspace.TicketOptions);
    }

    private void RefreshLivePreviewCanvas()
    {
        TicketPdfDocumentModel model = BuildCurrentPreviewModel();
        _previewCanvas.SetTicket(model);
        _lblPreviewSource.Text = _previewEditorDraft
            ? $"Borrador Editor · Folio {model.FolioTexto}"
            : $"Ticket Guardado · Folio {model.FolioTexto}";
    }

    private void AdjustPreviewZoom(float delta)
    {
        _previewZoom = Math.Clamp(_previewZoom + delta, 0.4f, 2.0f);
        _previewCanvas.SetZoom(_previewZoom);
    }

    private void ExportCurrentPreviewPdf(bool openAfter)
    {
        TicketPdfDocumentModel model = BuildCurrentPreviewModel();
        if (openAfter)
        {
            string tempPdf = Path.Combine(Path.GetTempPath(), $"Ticket_Folio_{model.FolioTexto}_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");
            NativeTicketPdfExporter.ExportPdfFile(tempPdf, model);
            Process.Start(new ProcessStartInfo(tempPdf) { UseShellExecute = true });
            return;
        }

        using SaveFileDialog sfd = new()
        {
            Filter = "Documento PDF (*.pdf)|*.pdf",
            FileName = $"Ticket_Folio_{model.FolioTexto}_{ChileanIdentifiers.NormalizePlate(model.PatenteAcoplado)}.pdf",
            Title = "Exportar Ticket de Pesaje en PDF"
        };
        if (sfd.ShowDialog(this) != DialogResult.OK) return;

        NativeTicketPdfExporter.ExportPdfFile(sfd.FileName, model);
        MessageBox.Show(this, $"Ticket PDF guardado en:\n{sfd.FileName}", "Exportación PDF Exitosa", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void PrintCurrentPreview()
    {
        TicketPdfDocumentModel model = BuildCurrentPreviewModel();
        using PrintDocument doc = new();
        doc.DocumentName = $"Ticket Folio {model.FolioTexto}";
        doc.PrintPage += (_, ev) =>
        {
            if (ev.Graphics is not null)
            {
                RectangleF bounds = ev.MarginBounds.Width > 0 ? ev.MarginBounds : ev.PageBounds;
                TicketVisualRenderer.Render(ev.Graphics, bounds, model);
            }
            ev.HasMorePages = false;
        };

        using PrintDialog pd = new() { Document = doc, UseEXDialog = true };
        if (pd.ShowDialog(this) == DialogResult.OK)
        {
            doc.Print();
        }
    }

    private void SelectRowByFolio(long folio)
    {
        for (int i = 0; i < _dgvTickets.Rows.Count; i++)
        {
            if (_dgvTickets.Rows[i].DataBoundItem is TicketPesajeRecord r && r.Folio == folio)
            {
                _dgvTickets.ClearSelection();
                _dgvTickets.Rows[i].Selected = true;
                _dgvTickets.FirstDisplayedScrollingRowIndex = i;
                return;
            }
        }
    }

    private void SelectWriteModeCombo(TicketWriteMode mode)
    {
        for (int i = 0; i < _cmbWriteMode.Items.Count; i++)
        {
            if (_cmbWriteMode.Items[i] is ComboItem<TicketWriteMode> it && it.Value == mode)
            {
                _cmbWriteMode.SelectedIndex = i;
                return;
            }
        }
    }

    private static void SelectComboByCode(ComboBox cmb, string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return;
        for (int i = 0; i < cmb.Items.Count; i++)
        {
            string? itemCode = cmb.Items[i] switch
            {
                ComboItem<CatalogTransportistaItem> tr => tr.Value.Codigo,
                ComboItem<CatalogChoferItem> ch => ch.Value.Codigo,
                ComboItem<CatalogTipoPesajeItem> tp => tp.Value.Codigo.ToString(CultureInfo.InvariantCulture),
                ComboItem<CatalogUsuarioItem> us => us.Value.CodigoId.ToString(CultureInfo.InvariantCulture),
                _ => null
            };
            if (string.Equals(itemCode, code.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                cmb.SelectedIndex = i;
                return;
            }
        }
    }

    private static void SelectComboOrText(ComboBox cmb, string code, string fallbackText)
    {
        string cleanCode = (code ?? string.Empty).Trim();
        for (int i = 0; i < cmb.Items.Count; i++)
        {
            string? match = cmb.Items[i] switch
            {
                ComboItem<CatalogClienteItem> cl => cl.Value.RutSinDv,
                ComboItem<CatalogProductoItem> pr => pr.Value.Codigo,
                ComboItem<CatalogTransportistaItem> tr => tr.Value.Codigo,
                ComboItem<CatalogChoferItem> ch => ch.Value.Codigo,
                ComboItem<CatalogLugarItem> lg => lg.Value.Codigo,
                ComboItem<CatalogUsuarioItem> us => us.Value.CodigoId > 0 ? us.Value.CodigoId.ToString(CultureInfo.InvariantCulture) : us.Value.CodigoTexto,
                _ => null
            };

            if (!string.IsNullOrEmpty(cleanCode) && string.Equals(match, cleanCode, StringComparison.OrdinalIgnoreCase))
            {
                cmb.SelectedIndex = i;
                return;
            }
        }

        cmb.SelectedIndex = -1;
        cmb.Text = string.IsNullOrWhiteSpace(fallbackText) ? cleanCode : fallbackText;
    }

    private (string Rut, string Nombre) ResolveClienteFields()
    {
        if (_cmbCliente.SelectedItem is ComboItem<CatalogClienteItem> sel)
        {
            return (sel.Value.RutSinDv, sel.Value.Nombre);
        }

        return SplitCodeAndName(_cmbCliente.Text);
    }

    private (string Codigo, string Nombre) ResolveProductoFields()
    {
        if (_cmbProducto.SelectedItem is ComboItem<CatalogProductoItem> sel)
        {
            return (sel.Value.Codigo, sel.Value.Descripcion);
        }

        return SplitCodeAndName(_cmbProducto.Text);
    }

    private (string Codigo, string Nombre) ResolveChoferFields()
    {
        if (_cmbChofer.SelectedItem is ComboItem<CatalogChoferItem> sel)
        {
            return (sel.Value.Codigo, sel.Value.Nombre);
        }

        return SplitCodeAndName(_cmbChofer.Text);
    }

    private static (string Codigo, string Descripcion) ResolveLugarFields(ComboBox cmb)
    {
        if (cmb.SelectedItem is ComboItem<CatalogLugarItem> sel)
        {
            return (sel.Value.Codigo, sel.Value.Descripcion);
        }

        return SplitCodeAndName(cmb.Text);
    }

    private (short Id, string Nombre) ResolveUsuarioFields()
    {
        if (_cmbOperador.SelectedItem is ComboItem<CatalogUsuarioItem> sel)
        {
            return (sel.Value.CodigoId, sel.Value.Nombre);
        }

        (string cod, string nom) = SplitCodeAndName(_cmbOperador.Text);
        _ = short.TryParse(cod, NumberStyles.Integer, CultureInfo.InvariantCulture, out short parsed);
        return (parsed, string.IsNullOrWhiteSpace(nom) ? cod : nom);
    }

    private static (string Code, string Name) SplitCodeAndName(string raw)
    {
        string text = (raw ?? string.Empty).Trim();
        int idx = text.IndexOf(" - ", StringComparison.Ordinal);
        if (idx > 0)
        {
            return (text[..idx].Trim(), text[(idx + 3)..].Trim());
        }

        return (text, string.Empty);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { _formCts.Cancel(); } catch { /* Best effort */ }
            _formCts.Dispose();
            _tip.Dispose();
            _gridMenu.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class ComboItem<T>(T value, string text)
    {
        public T Value { get; } = value;
        public string Text { get; } = text;
        public override string ToString() => Text;
    }
}
