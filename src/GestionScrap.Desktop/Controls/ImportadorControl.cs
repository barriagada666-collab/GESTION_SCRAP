using System.Globalization;
using GestionScrap.Application.DTOs;
using GestionScrap.Application.Services;
using GestionScrap.Desktop.Forms.Dialogs;
using GestionScrap.Desktop.Theme;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;
using GestionScrap.Domain.Interfaces;
using GestionScrap.Infrastructure.Configuration;

namespace GestionScrap.Desktop.Controls;

/// <summary>
/// Módulo Importador unificado (Firebird WMDBSPC.GDB / PWAREHOUSE.FDB y Microsoft Access .mdb/.accdb)
/// con detección de diferencias vs SQLite, carga incremental o reinicio completo limpio desde cero,
/// más tablero de control Origen -> Destino.
/// </summary>
public sealed class ImportadorControl : ScrapTabControlBase
{
    private readonly ScrapApplicationService _app;
    private readonly IAuthService _auth;
    private readonly AppSettingsStore _settingsStore;
    private readonly AppSettings _settings;
    private readonly Func<Task>? _onDataChanged;

    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };

    // SubTab 1: Importador Firebird (Origen -> Destino)
    private readonly ComboBox _cmbPlanta = new() { Width = 135 };
    private readonly Label _lblFlowOrigin = new();
    private readonly Label _lblFlowDest = new();
    private readonly CheckBox _chkTodoHistorial = new();
    private readonly CheckBox _chkOmitirCeros = new();
    private readonly CheckBox _chkActualizarDiferenciasFb = new();
    private readonly CheckBox _chkSoloDiferenciasFb = new();
    private readonly DateTimePicker _dtpDesde = new();
    private readonly DateTimePicker _dtpHasta = new();
    private readonly Button _btnTestTcp;
    private readonly Button _btnConfig;
    private readonly Button _btnVistaPrevia;
    private readonly Button _btnImportarDirecto;
    private readonly Button _btnLimpiarEImportarFb;
    private readonly Button _btnExportarVista;
    private readonly Button _btnTicketFb;
    private readonly Label _lblResumenExtract = new();
    private readonly DoubleBufferedDataGridView _dgv = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = true };

    // SubTab 2: Importador Access MDB (mismas funciones de diferencias, incremental y desde cero)
    private readonly Label _lblMdbOrigin = new();
    private readonly Label _lblMdbDestino = new();
    private readonly TextBox _txtMdbPath = new();
    private readonly CheckBox _chkMdbOmitirCeros = new();
    private readonly CheckBox _chkMdbActualizarDif = new();
    private readonly CheckBox _chkMdbSoloDif = new();
    private readonly Button _btnBrowseMdb;
    private readonly Button _btnMigrateMdb;
    private readonly Button _btnLimpiarEImportarMdb;
    private readonly Button _btnVerDifMdb;
    private readonly Button _btnExportarMdb;
    private readonly Button _btnTicketMdb;
    private readonly Label _lblMdbResumenExtract = new();
    private readonly DoubleBufferedDataGridView _dgvMdb = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = true };
    private readonly TextBox _txtMdbLog = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };

    // SubTab 3: Control e Historial Detallado (Desde -> Hacia)
    private readonly Label _lblHistCountVal;
    private readonly Label _lblHistCountSub;
    private readonly Label _lblDbRowsVal;
    private readonly Label _lblDbRowsSub;
    private readonly Label _lblDbKilosVal;
    private readonly Label _lblDbKilosSub;
    private readonly Label _lblLastSyncVal;
    private readonly Label _lblLastSyncSub;
    private readonly TextBox _txtFiltroHist = new() { Width = 220 };
    private readonly Button _btnRefreshHist;
    private readonly Button _btnExportHist;
    private readonly Button _btnLimpiarSqlite;
    private readonly Button _btnTicketHist;
    private readonly DoubleBufferedDataGridView _dgvHistory = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = true };
    private readonly List<ContextMenuStrip> _menus = [];

    private FirebirdDiffPreviewDto? _currentFbPreview;
    private AccessDiffPreviewDto? _currentMdbPreview;
    private IReadOnlyList<ImportacionHistorial> _allHistory = [];

    public ImportadorControl(
        ScrapApplicationService app,
        IAuthService auth,
        AppSettingsStore settingsStore,
        AppSettings settings,
        Func<Task>? onDataChanged = null)
    {
        _app = app;
        _auth = auth;
        _settingsStore = settingsStore;
        _settings = settings;
        _onDataChanged = onDataChanged;

        Dock = DockStyle.Fill;
        BackColor = AppTheme.CanvasLight;
        Padding = new Padding(12);
        Size = new Size(1280, 760);
        _tabs.Font = AppTheme.FontBodyBold;

        // =========================================================================
        // 1. IMPORTACIÓN FIREBIRD (DIFERENCIAS · INCREMENTAL · DESDE CERO)
        // =========================================================================
        TabPage tpFirebird = new("Importar Firebird (WMDBSPC.GDB)") { BackColor = AppTheme.CanvasLight, Padding = new Padding(8) };
        Panel flowCardFb = BuildFlowBannerCard(_lblFlowOrigin, _lblFlowDest);

        UiHelpers.PopulatePlantaCombo(_cmbPlanta, includeTalcahuano: true);
        UiHelpers.SelectPlanta(_cmbPlanta, Planta.Santiago);
        _cmbPlanta.Margin = new Padding(0, 3, 6, 3);
        _cmbPlanta.SelectedIndexChanged += (_, _) =>
        {
            _currentFbPreview = null;
            UpdateEndpointBanner();
        };

        _dtpDesde.Value = new DateTime(2024, 1, 1);
        _dtpHasta.Value = DateTime.Today;
        AppTheme.ApplyDatePickerStyle(_dtpDesde);
        AppTheme.ApplyDatePickerStyle(_dtpHasta);
        _dtpDesde.Margin = new Padding(0, 3, 6, 3);
        _dtpHasta.Margin = new Padding(0, 3, 6, 3);
        _dtpDesde.ValueChanged += (_, _) => _currentFbPreview = null;
        _dtpHasta.ValueChanged += (_, _) => _currentFbPreview = null;

        ConfigureOptionCheckBox(_chkTodoHistorial, "Importar todo", true, isBold: true);
        _chkTodoHistorial.CheckedChanged += (_, _) =>
        {
            _dtpDesde.Enabled = !_chkTodoHistorial.Checked;
            _dtpHasta.Enabled = !_chkTodoHistorial.Checked;
            _currentFbPreview = null;
        };
        _dtpDesde.Enabled = false;
        _dtpHasta.Enabled = false;

        ConfigureOptionCheckBox(_chkOmitirCeros, "Omitir 0 Kg", false);
        _chkOmitirCeros.CheckedChanged += (_, _) => _currentFbPreview = null;

        ConfigureOptionCheckBox(_chkActualizarDiferenciasFb, "Actualizar diferencias (Incremental)", false);
        ConfigureOptionCheckBox(_chkSoloDiferenciasFb, "Solo nuevos y diferencias", false);
        _chkSoloDiferenciasFb.CheckedChanged += (_, _) => BindDiffGridRows(_dgv, _currentFbPreview?.Analysis, _chkSoloDiferenciasFb.Checked);

        _btnImportarDirecto = AppTheme.CreateButton("Importar Incremental", IconKind.Import, ButtonVariant.Success,
            async (_, _) => await ImportarFirebirdAsync(cleanFirst: false),
            "Sincronización incremental: agrega solo registros nuevos (y actualiza diferencias si está marcado)", Tip, 0, 32);
        _btnLimpiarEImportarFb = AppTheme.CreateButton("Limpiar e Importar", IconKind.Refresh, ButtonVariant.Danger,
            async (_, _) => await ImportarFirebirdAsync(cleanFirst: true),
            "Extrae desde Firebird, limpia SQLite según el alcance elegido e importa limpio desde cero", Tip, 0, 32);
        _btnVistaPrevia = AppTheme.CreateButton("Ver Diferencias", IconKind.Search, ButtonVariant.Primary,
            async (_, _) => await AnalizarDiferenciasFirebirdAsync(),
            "Compara Firebird contra SQLite para detectar registros nuevos, cambios y sobrantes sin modificar la BD", Tip, 0, 32);
        _btnTestTcp = AppTheme.CreateButton("Probar Conexión", IconKind.Check, ButtonVariant.Secondary,
            async (_, _) => await TestTcpAsync(),
            "Verifica conectividad TCP 3050, tablas y pesajes reales en origen", Tip, 0, 32);
        _btnConfig = AppTheme.CreateButton("Configurar Red", IconKind.Settings, ButtonVariant.Secondary,
            (_, _) => OpenConfigDialog(),
            "Configura servidores Firebird, rutas .GDB/.FDB y credenciales", Tip, 0, 32);
        _btnExportarVista = AppTheme.CreateButton("Exportar Vista", IconKind.Excel, ButtonVariant.Gold,
            (_, _) => ExportarVistaDiferencias(_dgv, "Diferencias Firebird vs SQLite", _lblFlowOrigin.Text, "Diferencias_Firebird"),
            "Exporta la vista de diferencias o solo las filas seleccionadas a Excel", Tip, 0, 32);
        _btnTicketFb = AppTheme.CreateButton("Ticket PDF", IconKind.TicketPdf, ButtonVariant.Gold,
            (_, _) => OpenSelectedTicketPdf(),
            "Ver Ticket PDF guardado en SQLite para el folio seleccionado o buscar por Folio (Ctrl+T)", Tip, 0, 32);

        FlowLayoutPanel fbRow1 = UiHelpers.CreateFilterRow(
            UiHelpers.CreateFilterLabel("Planta:", 0),
            _cmbPlanta,
            _chkTodoHistorial,
            UiHelpers.CreateFilterLabel("Desde:"),
            _dtpDesde,
            UiHelpers.CreateFilterLabel("Hasta:"),
            _dtpHasta,
            _chkOmitirCeros,
            _chkActualizarDiferenciasFb,
            _chkSoloDiferenciasFb);

        FlowLayoutPanel fbRow2 = UiHelpers.CreateFilterRow(
            _btnImportarDirecto, _btnLimpiarEImportarFb, _btnVistaPrevia, _btnTestTcp, _btnConfig, _btnExportarVista, _btnTicketFb);

        Panel topCardFb = UiHelpers.BuildAutoFilterCard(fbRow1, fbRow2);

        Panel gridCardFb = new() { Dock = DockStyle.Fill, BackColor = AppTheme.CardSurface, Padding = new Padding(10) };
        AppTheme.StyleCorporateCard(gridCardFb, AppTheme.AccentBlue, null, AppTheme.CardBorder);
        _lblResumenExtract.Text = "Use 'Ver Diferencias' para comparar contra SQLite, 'Importar Incremental' para sumar cambios, o 'Limpiar e Importar' para reiniciar desde cero.";
        _lblResumenExtract.Font = AppTheme.FontSection;
        _lblResumenExtract.ForeColor = AppTheme.SidebarDark;
        _lblResumenExtract.AutoEllipsis = true;
        _lblResumenExtract.Dock = DockStyle.Top;
        _lblResumenExtract.Height = 30;
        _lblResumenExtract.UseMnemonic = false;

        ConfigureDiffGridColumns(_dgv, includePlantaColumn: false);
        AttachDiffGridFormatting(_dgv);
        ContextMenuStrip fbMenu = new();
        fbMenu.Items.Add("Exportar selección a Excel (.xlsx)", null, (_, _) => ExportarVistaDiferencias(_dgv, "Diferencias Firebird vs SQLite", _lblFlowOrigin.Text, "Diferencias_Firebird"));
        UiHelpers.AttachTicketPdfHandlers(
            this,
            _dgv,
            fbMenu,
            _app,
            folioResolver: r => r.DataBoundItem is ImportDiffRowDto d && d.Folio > 0
                ? (d.Folio.ToString(CultureInfo.InvariantCulture), UiHelpers.GetSelectedPlanta(_cmbPlanta))
                : (null, UiHelpers.GetSelectedPlanta(_cmbPlanta)),
            menuLabel: "Ver Ticket de Pesaje en SQLite (PDF)...");
        _menus.Add(fbMenu);
        UiHelpers.AttachGridContextMenu(_dgv, fbMenu);

        gridCardFb.Controls.Add(_dgv);
        gridCardFb.Controls.Add(_lblResumenExtract);
        tpFirebird.Controls.Add(gridCardFb);
        tpFirebird.Controls.Add(topCardFb);
        tpFirebird.Controls.Add(flowCardFb);

        // =========================================================================
        // 2. IMPORTACIÓN ACCESS MDB (DIFERENCIAS · INCREMENTAL · DESDE CERO)
        // =========================================================================
        TabPage tpMdb = new("Importar Access (.mdb / .accdb)") { BackColor = AppTheme.CanvasLight, Padding = new Padding(8) };
        Panel flowCardMdb = BuildFlowBannerCard(_lblMdbOrigin, _lblMdbDestino);

        _txtMdbPath.Dock = DockStyle.Fill;
        _txtMdbPath.Margin = new Padding(0, 5, 10, 0);
        _txtMdbPath.Text = settings.LastMdbPath;
        _txtMdbPath.TextChanged += (_, _) =>
        {
            _currentMdbPreview = null;
            UpdateEndpointBanner();
        };
        AppTheme.ApplyInputStyle(_txtMdbPath);

        _btnBrowseMdb = AppTheme.CreateButton("Examinar .MDB", IconKind.Document, ButtonVariant.Secondary,
            (_, _) => BrowseMdb(), "Seleccionar archivo BD_SCRAP.mdb o .accdb", Tip, 0, 32);

        TableLayoutPanel mdbFileRow = new()
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 1,
            Padding = new Padding(0, 0, 0, 4)
        };
        mdbFileRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        mdbFileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        mdbFileRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        mdbFileRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Label lblMdbPathLbl = UiHelpers.CreateFilterLabel("Archivo Access:", 0);
        lblMdbPathLbl.Margin = new Padding(0, 8, 8, 4);
        mdbFileRow.Controls.Add(lblMdbPathLbl, 0, 0);
        mdbFileRow.Controls.Add(_txtMdbPath, 1, 0);
        mdbFileRow.Controls.Add(_btnBrowseMdb, 2, 0);

        ConfigureOptionCheckBox(_chkMdbOmitirCeros, "Omitir 0 Kg", false);
        _chkMdbOmitirCeros.CheckedChanged += (_, _) => _currentMdbPreview = null;
        ConfigureOptionCheckBox(_chkMdbActualizarDif, "Actualizar diferencias (Incremental)", false);
        ConfigureOptionCheckBox(_chkMdbSoloDif, "Solo nuevos y diferencias", false);
        _chkMdbSoloDif.CheckedChanged += (_, _) => BindDiffGridRows(_dgvMdb, _currentMdbPreview?.Analysis, _chkMdbSoloDif.Checked);

        _btnMigrateMdb = AppTheme.CreateButton("Importar Incremental", IconKind.Import, ButtonVariant.Success,
            async (_, _) => await ImportarMdbAsync(cleanFirst: false),
            "Migra desde Access agregando nuevos registros (y actualizando diferencias si está marcado)", Tip, 0, 32);
        _btnLimpiarEImportarMdb = AppTheme.CreateButton("Limpiar e Importar", IconKind.Refresh, ButtonVariant.Danger,
            async (_, _) => await ImportarMdbAsync(cleanFirst: true),
            "Extrae el archivo Access, limpia SQLite según el alcance seleccionado e importa todo desde cero", Tip, 0, 32);
        _btnVerDifMdb = AppTheme.CreateButton("Ver Diferencias", IconKind.Search, ButtonVariant.Primary,
            async (_, _) => await AnalizarDiferenciasMdbAsync(),
            "Compara el archivo Access contra SQLite sin modificar datos para detectar nuevos, cambios y sobrantes", Tip, 0, 32);
        _btnExportarMdb = AppTheme.CreateButton("Exportar Vista", IconKind.Excel, ButtonVariant.Gold,
            (_, _) => ExportarVistaDiferencias(_dgvMdb, "Diferencias Access MDB vs SQLite", _lblMdbOrigin.Text, "Diferencias_Access_MDB"),
            "Exporta la vista de diferencias de Access o solo las filas seleccionadas a Excel", Tip, 0, 32);
        _btnTicketMdb = AppTheme.CreateButton("Ticket PDF", IconKind.TicketPdf, ButtonVariant.Gold,
            (_, _) => OpenSelectedTicketPdf(),
            "Ver Ticket PDF guardado en SQLite para el folio seleccionado o buscar por Folio (Ctrl+T)", Tip, 0, 32);

        FlowLayoutPanel mdbOptsRow = UiHelpers.CreateFilterRow(_chkMdbOmitirCeros, _chkMdbActualizarDif, _chkMdbSoloDif);
        FlowLayoutPanel mdbActionsRow = UiHelpers.CreateFilterRow(_btnMigrateMdb, _btnLimpiarEImportarMdb, _btnVerDifMdb, _btnExportarMdb, _btnTicketMdb);

        Panel mdbActionsCard = UiHelpers.BuildAutoFilterCard(mdbOptsRow, mdbActionsRow);
        Panel mdbTopContainer = new()
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(0, 0, 0, 4)
        };
        mdbTopContainer.Controls.Add(mdbActionsCard);
        mdbTopContainer.Controls.Add(mdbFileRow);

        SplitContainer mdbSplit = new()
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterWidth = 6,
            BackColor = AppTheme.CanvasLight
        };
        UiHelpers.ConfigureSplitter(mdbSplit, 0.68, 150, 88);

        Panel mdbGridCard = new() { Dock = DockStyle.Fill, BackColor = AppTheme.CardSurface, Padding = new Padding(10) };
        AppTheme.StyleCorporateCard(mdbGridCard, AppTheme.AccentBlue, null, AppTheme.CardBorder);
        _lblMdbResumenExtract.Text = "Seleccione un archivo .mdb/.accdb y use 'Ver Diferencias', 'Importar Incremental' o 'Limpiar e Importar' desde cero.";
        _lblMdbResumenExtract.Font = AppTheme.FontSection;
        _lblMdbResumenExtract.ForeColor = AppTheme.SidebarDark;
        _lblMdbResumenExtract.AutoEllipsis = true;
        _lblMdbResumenExtract.Dock = DockStyle.Top;
        _lblMdbResumenExtract.Height = 30;
        _lblMdbResumenExtract.UseMnemonic = false;

        ConfigureDiffGridColumns(_dgvMdb, includePlantaColumn: true);
        AttachDiffGridFormatting(_dgvMdb);
        ContextMenuStrip mdbMenu = new();
        mdbMenu.Items.Add("Exportar selección a Excel (.xlsx)", null, (_, _) => ExportarVistaDiferencias(_dgvMdb, "Diferencias Access MDB vs SQLite", _lblMdbOrigin.Text, "Diferencias_Access_MDB"));
        UiHelpers.AttachTicketPdfHandlers(
            this,
            _dgvMdb,
            mdbMenu,
            _app,
            folioResolver: r => r.DataBoundItem is ImportDiffRowDto d && d.Folio > 0
                ? (d.Folio.ToString(CultureInfo.InvariantCulture), d.Planta)
                : (null, null),
            menuLabel: "Ver Ticket de Pesaje en SQLite (PDF)...");
        _menus.Add(mdbMenu);
        UiHelpers.AttachGridContextMenu(_dgvMdb, mdbMenu);

        mdbGridCard.Controls.Add(_dgvMdb);
        mdbGridCard.Controls.Add(_lblMdbResumenExtract);
        mdbSplit.Panel1.Controls.Add(mdbGridCard);

        Panel mdbLogCard = new() { Dock = DockStyle.Fill, BackColor = AppTheme.CardSurface, Padding = new Padding(8) };
        AppTheme.StyleCorporateCard(mdbLogCard, AppTheme.HeaderDark, null, AppTheme.CardBorder);
        Label lblMdbLogTitle = new()
        {
            Text = "Bitácora de Extracción y Migración Access",
            Font = AppTheme.FontSmallBold,
            ForeColor = AppTheme.TextSecondary,
            Dock = DockStyle.Top,
            Height = 20
        };
        _txtMdbLog.Dock = DockStyle.Fill;
        _txtMdbLog.Font = AppTheme.FontMono;
        _txtMdbLog.BackColor = AppTheme.HeaderDark;
        _txtMdbLog.ForeColor = Color.FromArgb(226, 232, 240);
        mdbLogCard.Controls.Add(_txtMdbLog);
        mdbLogCard.Controls.Add(lblMdbLogTitle);
        mdbSplit.Panel2.Controls.Add(mdbLogCard);

        tpMdb.Controls.Add(mdbSplit);
        tpMdb.Controls.Add(mdbTopContainer);
        tpMdb.Controls.Add(flowCardMdb);

        // =========================================================================
        // 3. CONTROL E HISTORIAL DE IMPORTACIONES (DESDE -> HACIA)
        // =========================================================================
        TabPage tpControl = new("Control e Historial (Desde -> Hacia)") { BackColor = AppTheme.CanvasLight, Padding = new Padding(8) };

        TableLayoutPanel histKpis = UiHelpers.CreateKpiPanel(4, 102, new Padding(0, 0, 0, 6));
        histKpis.Controls.Add(UiHelpers.CreateKpiCard("IMPORTACIONES REGISTRADAS", AppTheme.AccentBlue, out _lblHistCountVal, out _lblHistCountSub), 0, 0);
        histKpis.Controls.Add(UiHelpers.CreateKpiCard("PESAJES EN BASE DESTINO", AppTheme.AccentCyan, out _lblDbRowsVal, out _lblDbRowsSub), 1, 0);
        histKpis.Controls.Add(UiHelpers.CreateKpiCard("VOLUMEN ALMACENADO", AppTheme.AccentEmerald, out _lblDbKilosVal, out _lblDbKilosSub), 2, 0);
        histKpis.Controls.Add(UiHelpers.CreateKpiCard("ÚLTIMA SINCRONIZACIÓN", AppTheme.AccentGold, out _lblLastSyncVal, out _lblLastSyncSub), 3, 0);

        AppTheme.ApplyInputStyle(_txtFiltroHist);
        _txtFiltroHist.Margin = new Padding(0, 4, 8, 3);
        _txtFiltroHist.PlaceholderText = "Filtrar origen, planta o usuario...";
        _txtFiltroHist.TextChanged += (_, _) => ApplyHistoryFilter();

        _btnRefreshHist = AppTheme.CreateButton("Actualizar Control", IconKind.Refresh, ButtonVariant.Primary,
            async (_, _) => await RefreshHistoryAndStatsAsync(), "Recargar historial Origen -> Destino y estadísticas SQLite", Tip, 0, 32);
        _btnExportHist = AppTheme.CreateButton("Exportar Control", IconKind.Excel, ButtonVariant.Success,
            (_, _) => ExportarControlHistorial(), "Exporta historial completo o filas seleccionadas de importaciones", Tip, 0, 32);
        _btnLimpiarSqlite = AppTheme.CreateButton("Limpiar SQLite...", IconKind.Trash, ButtonVariant.Danger,
            async (_, _) => await OpenStandaloneCleanDialogAsync(),
            "Limpiar pesajes o reiniciar toda la base operacional SQLite desde cero (requiere permiso de mantenimiento)", Tip, 0, 32);
        _btnTicketHist = AppTheme.CreateButton("Ticket PDF", IconKind.TicketPdf, ButtonVariant.Gold,
            (_, _) => OpenSelectedTicketPdf(),
            "Buscar por Folio y visualizar Ticket de Pesaje en PDF (Ctrl+T)", Tip, 0, 32);

        FlowLayoutPanel histFlow = UiHelpers.CreateFilterRow(
            UiHelpers.CreateFilterLabel("Buscar:", 0),
            _txtFiltroHist,
            _btnRefreshHist,
            _btnExportHist,
            _btnLimpiarSqlite,
            _btnTicketHist);
        Panel histToolbar = UiHelpers.BuildAutoFilterCard(histFlow);

        Panel histGridCard = new() { Dock = DockStyle.Fill, BackColor = AppTheme.CardSurface, Padding = new Padding(8) };
        AppTheme.StyleCorporateCard(histGridCard, AppTheme.AccentBlue, null, AppTheme.CardBorder);
        _dgvHistory.Columns.AddRange(
        [
            UiHelpers.AddTextCol("Fecha / Hora", nameof(ImportacionHistorial.FechaHoraLocal), 95),
            UiHelpers.AddTextCol("Usuario", nameof(ImportacionHistorial.Usuario), 65),
            UiHelpers.AddTextCol("Tipo", nameof(ImportacionHistorial.TipoOrigen), 72),
            UiHelpers.AddTextCol("Desde (Origen Exacto)", nameof(ImportacionHistorial.OrigenDetalle), 175),
            UiHelpers.AddTextCol("Planta", nameof(ImportacionHistorial.PlantaDestino), 68),
            UiHelpers.AddTextCol("Hacia (Destino SQLite)", nameof(ImportacionHistorial.DestinoDetalle), 150),
            UiHelpers.AddTextCol("Rango", nameof(ImportacionHistorial.RangoFiltro), 88),
            UiHelpers.AddNumberCol("Leídos", nameof(ImportacionHistorial.LeidosOrigen), "N0", 52),
            UiHelpers.AddNumberCol("Nuevos", nameof(ImportacionHistorial.ImportadosNuevos), "N0", 52),
            UiHelpers.AddNumberCol("Dup.", nameof(ImportacionHistorial.DuplicadosOmitidos), "N0", 45),
            UiHelpers.AddNumberCol("Kilos Imp.", nameof(ImportacionHistorial.KilosImportados), "N0", 72),
            UiHelpers.AddTextCol("Estado", nameof(ImportacionHistorial.Estado), 72)
        ]);
        ContextMenuStrip histMenu = new();
        histMenu.Items.Add("Exportar Control a Excel (.xlsx)", null, (_, _) => ExportarControlHistorial());
        UiHelpers.AttachTicketPdfHandlers(this, _dgvHistory, histMenu, _app, enableDoubleClick: false, menuLabel: "Buscar Ticket por Folio (PDF)...");
        _menus.Add(histMenu);
        UiHelpers.AttachGridContextMenu(_dgvHistory, histMenu);
        histGridCard.Controls.Add(_dgvHistory);

        tpControl.Controls.Add(histGridCard);
        tpControl.Controls.Add(histToolbar);
        tpControl.Controls.Add(histKpis);

        _tabs.TabPages.AddRange([tpFirebird, tpMdb, tpControl]);
        Controls.Add(_tabs);

        UpdateEndpointBanner();
        RefreshPermissions();
    }

    private static Panel BuildFlowBannerCard(Label lblOrigin, Label lblDest)
    {
        Panel card = new()
        {
            Dock = DockStyle.Top,
            Height = 56,
            BackColor = AppTheme.HeaderDark,
            Padding = new Padding(12, 6, 12, 6),
            Margin = new Padding(0, 0, 0, 6)
        };
        TableLayoutPanel grid = new() { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48F));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42F));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52F));

        lblOrigin.Dock = DockStyle.Fill;
        lblOrigin.Font = AppTheme.FontMono;
        lblOrigin.ForeColor = AppTheme.AccentGold;
        lblOrigin.AutoEllipsis = true;
        lblOrigin.TextAlign = ContentAlignment.MiddleLeft;
        lblOrigin.UseMnemonic = false;

        Label lblArrow = new()
        {
            Text = "➔",
            Font = AppTheme.FontLoginTitle,
            ForeColor = Color.FromArgb(103, 232, 249),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter
        };

        lblDest.Dock = DockStyle.Fill;
        lblDest.Font = AppTheme.FontMono;
        lblDest.ForeColor = Color.FromArgb(167, 243, 208);
        lblDest.AutoEllipsis = true;
        lblDest.TextAlign = ContentAlignment.MiddleLeft;
        lblDest.UseMnemonic = false;

        grid.Controls.Add(lblOrigin, 0, 0);
        grid.Controls.Add(lblArrow, 1, 0);
        grid.Controls.Add(lblDest, 2, 0);
        card.Controls.Add(grid);
        return card;
    }

    private static void ConfigureOptionCheckBox(CheckBox chk, string text, bool initialChecked, bool isBold = false)
    {
        chk.Text = text;
        chk.Checked = initialChecked;
        chk.Font = isBold ? AppTheme.FontBodyBold : AppTheme.FontBody;
        chk.AutoSize = true;
        chk.UseMnemonic = false;
        chk.Margin = new Padding(6, 7, 8, 3);
    }

    private static void ConfigureDiffGridColumns(DoubleBufferedDataGridView grid, bool includePlantaColumn)
    {
        List<DataGridViewColumn> cols =
        [
            UiHelpers.AddTextCol("Estado", nameof(ImportDiffRowDto.Estado), 76)
        ];

        if (includePlantaColumn)
        {
            cols.Add(UiHelpers.AddTextCol("Planta", nameof(ImportDiffRowDto.PlantaNombre), 68));
        }

        cols.AddRange(
        [
            UiHelpers.AddNumberCol("Folio", nameof(ImportDiffRowDto.Folio), "N0", 54),
            UiHelpers.AddTextCol("Tipo", nameof(ImportDiffRowDto.TipoPesajeRaw), 40),
            UiHelpers.AddTextCol("Patente", nameof(ImportDiffRowDto.Patente), 65),
            UiHelpers.AddNumberCol("Bruto", nameof(ImportDiffRowDto.PesoBruto), "N0", 56),
            UiHelpers.AddNumberCol("Tara", nameof(ImportDiffRowDto.PesoTara), "N0", 56),
            UiHelpers.AddNumberCol("Neto Kg", nameof(ImportDiffRowDto.PesoNeto), "N0", 60),
            UiHelpers.AddTextCol("Cód", nameof(ImportDiffRowDto.CodProducto), 58),
            UiHelpers.AddTextCol("Producto", nameof(ImportDiffRowDto.NomProducto), 115),
            UiHelpers.AddTextCol("RUT", nameof(ImportDiffRowDto.RutCliente), 72),
            UiHelpers.AddTextCol("Proveedor / Cliente", nameof(ImportDiffRowDto.NomCliente), 120),
            UiHelpers.AddTextCol("Diferencia Detectada (SQLite vs Origen)", nameof(ImportDiffRowDto.DetalleDiferencia), 175),
            UiHelpers.AddDateCol("Ingreso", nameof(ImportDiffRowDto.FechaIngreso), 68)
        ]);

        grid.Columns.AddRange([.. cols]);
    }

    private static void AttachDiffGridFormatting(DoubleBufferedDataGridView grid)
    {
        grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= grid.Rows.Count || e.CellStyle is null)
            {
                return;
            }

            if (grid.Rows[e.RowIndex].DataBoundItem is not ImportDiffRowDto row)
            {
                return;
            }

            string colName = grid.Columns[e.ColumnIndex].DataPropertyName;
            if (colName == nameof(ImportDiffRowDto.Estado))
            {
                e.CellStyle.Font = AppTheme.FontSmallBold;
                (Color bg, Color fg) = row.DiffKind switch
                {
                    ImportDiffKind.Nuevo => (Color.FromArgb(220, 252, 231), Color.FromArgb(22, 101, 52)),
                    ImportDiffKind.Diferencia => (Color.FromArgb(254, 243, 199), Color.FromArgb(146, 64, 14)),
                    _ => (Color.FromArgb(241, 245, 249), AppTheme.TextSecondary)
                };
                e.CellStyle.BackColor = bg;
                e.CellStyle.ForeColor = fg;
            }
            else if (colName == nameof(ImportDiffRowDto.DetalleDiferencia) && row.DiffKind == ImportDiffKind.Diferencia)
            {
                e.CellStyle.Font = AppTheme.FontSmallBold;
                e.CellStyle.ForeColor = Color.FromArgb(180, 83, 9);
            }
        };
    }

    private static void BindDiffGridRows(DoubleBufferedDataGridView grid, ImportDiffAnalysisDto? analysis, bool onlyNewAndDiffs)
    {
        if (analysis is null)
        {
            grid.DataSource = null;
            return;
        }

        List<ImportDiffRowDto> list = onlyNewAndDiffs
            ? [.. analysis.Rows.Where(r => r.DiffKind != ImportDiffKind.Igual)]
            : [.. analysis.Rows];
        grid.DataSource = null;
        grid.DataSource = list;
    }

    private static string FormatDiffSummary(string prefix, ImportDiffAnalysisDto a) =>
        string.Create(
            UiHelpers.EsCl,
            $"{prefix}: {a.TotalOrigenPesajes:N0} en origen ({a.KilosOrigen:N0} Kg) | +{a.NuevosPesajes:N0} Nuevos · {a.DiferenciasPesajes:N0} Con diferencia · {a.IgualesPesajes:N0} Iguales · {a.SoloEnSqlitePesajes:N0} Solo en SQLite | Clientes +{a.ClientesNuevos:N0}/Δ{a.ClientesModificados:N0} · Prod +{a.ProductosNuevos:N0}/Δ{a.ProductosModificados:N0}");

    public override async Task ActivateAsync(CancellationToken ct = default)
    {
        UpdateEndpointBanner();
        await RefreshHistoryAndStatsAsync(ct);
    }

    public override void FocusSearch()
    {
        if (_tabs.SelectedIndex == 2)
        {
            _txtFiltroHist.Focus();
            _txtFiltroHist.SelectAll();
        }
        else if (_tabs.SelectedIndex == 1)
        {
            _txtMdbPath.Focus();
        }
        else
        {
            _cmbPlanta.Focus();
        }
    }

    private FirebirdPlantaEndpoint GetCurrentEndpoint()
    {
        Planta planta = UiHelpers.GetSelectedPlanta(_cmbPlanta);
        FirebirdPlantaEndpoint? ep = _settings.FirebirdEndpoints.FirstOrDefault(e => e.Planta == planta);
        if (ep is null)
        {
            ep = AppSettingsStore.CreateDefaultEndpoints().First(e => e.Planta == planta);
            _settings.FirebirdEndpoints.Add(ep);
        }

        return ep;
    }

    private void UpdateEndpointBanner()
    {
        FirebirdPlantaEndpoint ep = GetCurrentEndpoint();
        _lblFlowOrigin.Text = $"DESDE: Firebird ({ep.ServidorIp}:{ep.Puerto}) · {ep.RutaArchivo}";
        string dest = string.IsNullOrWhiteSpace(_settings.SqliteDatabasePath) ? "Base Local SQLite (WAL)" : _settings.SqliteDatabasePath;
        _lblFlowDest.Text = $"HACIA: SQLite [{ep.Planta.ToShortTitle()}] · {dest}";

        string mdbSrc = string.IsNullOrWhiteSpace(_txtMdbPath.Text) ? "(Seleccione archivo .mdb / .accdb)" : _txtMdbPath.Text.Trim();
        _lblMdbOrigin.Text = $"DESDE: Access · {mdbSrc}";
        _lblMdbDestino.Text = $"HACIA: SQLite (Multi-Planta) · {dest}";
    }

    public override void RefreshPermissions()
    {
        bool canImp = _auth.HasPermission(PermisoSistema.ImportarDatos);
        bool canExport = _auth.HasPermission(PermisoSistema.ExportarExcel);
        bool canMaint = _auth.HasPermission(PermisoSistema.MantenimientoBaseDatos);

        _btnTestTcp.Enabled = canImp;
        _btnVistaPrevia.Enabled = canImp;
        _btnImportarDirecto.Enabled = canImp;
        _btnLimpiarEImportarFb.Enabled = canImp && canMaint;
        _btnExportarVista.Enabled = canExport;

        _btnBrowseMdb.Enabled = canImp;
        _btnMigrateMdb.Enabled = canImp;
        _btnLimpiarEImportarMdb.Enabled = canImp && canMaint;
        _btnVerDifMdb.Enabled = canImp;
        _btnExportarMdb.Enabled = canExport;

        _btnRefreshHist.Enabled = canImp;
        _btnExportHist.Enabled = canImp && canExport;
        _btnLimpiarSqlite.Enabled = canMaint;
        _btnConfig.Enabled = canImp || canMaint;
    }

    private async Task TestTcpAsync()
    {
        await UiHelpers.RunSafeAsync(this, async () =>
        {
            FirebirdPlantaEndpoint ep = GetCurrentEndpoint();
            var res = await _app.TestFirebirdConnectionAsync(ep);
            MessageBox.Show(this,
                $"{res.Message}\nPing: {res.PingMs} ms\nTablas: {res.TablesCount}\nPesajes disponibles: {res.PesajesCount:N0} ({res.DateBounds})",
                $"Diagnóstico Firebird ({ep.Planta.ToShortTitle()})",
                MessageBoxButtons.OK,
                res.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            NotifyStatus(res.Message);
        }, NotifyStatus, "Probando conexión con servidor Firebird...");
    }

    private void OpenConfigDialog()
    {
        using ConfiguracionDbDialog dlg = new(_settingsStore, _settings, _app);
        dlg.ShowDialog(this);
        _currentFbPreview = null;
        UpdateEndpointBanner();
    }

    private async Task AnalizarDiferenciasFirebirdAsync()
    {
        await UiHelpers.RunSafeAsync(this, async () =>
        {
            FirebirdPlantaEndpoint ep = GetCurrentEndpoint();
            DateOnly? desde = _chkTodoHistorial.Checked ? null : DateOnly.FromDateTime(_dtpDesde.Value);
            DateOnly? hasta = _chkTodoHistorial.Checked ? null : DateOnly.FromDateTime(_dtpHasta.Value);

            _currentFbPreview = await _app.AnalyzeFirebirdDiffAsync(ep, desde, hasta, ep.UsarModoLocalSiFallaRed, _chkOmitirCeros.Checked);
            BindDiffGridRows(_dgv, _currentFbPreview.Analysis, _chkSoloDiferenciasFb.Checked);

            string summary = FormatDiffSummary(ep.Planta.ToShortTitle(), _currentFbPreview.Analysis);
            _lblResumenExtract.Text = summary;
            NotifyStatus(summary);
        }, NotifyStatus, "Comparando Firebird vs SQLite...");
    }

    private async Task ImportarFirebirdAsync(bool cleanFirst)
    {
        await UiHelpers.RunSafeAsync(this, async () =>
        {
            FirebirdPlantaEndpoint ep = GetCurrentEndpoint();
            DateOnly? desde = _chkTodoHistorial.Checked ? null : DateOnly.FromDateTime(_dtpDesde.Value);
            DateOnly? hasta = _chkTodoHistorial.Checked ? null : DateOnly.FromDateTime(_dtpHasta.Value);

            FirebirdDiffPreviewDto preview = _currentFbPreview
                ?? await _app.AnalyzeFirebirdDiffAsync(ep, desde, hasta, ep.UsarModoLocalSiFallaRed, _chkOmitirCeros.Checked);
            _currentFbPreview = preview;
            BindDiffGridRows(_dgv, preview.Analysis, _chkSoloDiferenciasFb.Checked);
            _lblResumenExtract.Text = FormatDiffSummary(ep.Planta.ToShortTitle(), preview.Analysis);

            SqliteCleanScope cleanScope = SqliteCleanScope.Ninguno;
            string? confirmPhrase = null;
            if (cleanFirst)
            {
                string banner = string.Create(
                    UiHelpers.EsCl,
                    $"Origen Firebird {ep.Planta.ToShortTitle()} validado con {preview.Package.Pesajes.Count:N0} pesajes ({preview.Analysis.KilosOrigen:N0} Kg), {preview.Package.Clientes.Count:N0} clientes y {preview.Package.Productos.Count:N0} productos listos para importar desde cero.");
                using LimpiarTablasDialog dlg = new(_app, ep.Planta, showPlantaOption: true, isPreImportClean: true, importSummaryBanner: banner);
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    NotifyStatus("Importación con limpieza previa cancelada por el usuario.");
                    return;
                }

                cleanScope = dlg.SelectedScope;
                confirmPhrase = dlg.ConfirmationText;
            }

            ImportExecutionResultDto res = await _app.ImportFirebirdWithOptionsAsync(
                ep.Planta,
                preview.Package,
                ep,
                desde,
                hasta,
                ep.UsarModoLocalSiFallaRed,
                _chkOmitirCeros.Checked,
                cleanScope,
                _chkActualizarDiferenciasFb.Checked,
                confirmPhrase);

            await RefreshHistoryAndStatsCoreAsync(CancellationToken.None);
            _currentFbPreview = await _app.AnalyzeFirebirdPackageDiffAsync(preview.Package, ep, desde, hasta, _chkOmitirCeros.Checked);
            BindDiffGridRows(_dgv, _currentFbPreview.Analysis, _chkSoloDiferenciasFb.Checked);
            _lblResumenExtract.Text = FormatDiffSummary(ep.Planta.ToShortTitle(), _currentFbPreview.Analysis);

            NotifyStatus($"Firebird {ep.Planta.ToShortTitle()}: +{res.ImportedPesajes:N0} nuevos, {res.UpdatedPesajes:N0} actualizados.");
            MessageBox.Show(this, res.SummaryMessage, "Importación Completada", MessageBoxButtons.OK, MessageBoxIcon.Information);

            if ((res.ImportedPesajes > 0 || res.UpdatedPesajes > 0 || res.ClientesSynced > 0 || res.CleanResult is not null) && _onDataChanged is not null)
            {
                await _onDataChanged();
            }
        }, NotifyStatus, cleanFirst ? "Limpiando SQLite e importando desde Firebird..." : "Sincronizando origen Firebird hacia SQLite...");
    }

    private void BrowseMdb()
    {
        using OpenFileDialog ofd = new()
        {
            Title = "Seleccionar archivo Microsoft Access",
            Filter = "Microsoft Access (*.mdb;*.accdb)|*.mdb;*.accdb|Todos (*.*)|*.*"
        };
        if (ofd.ShowDialog(this) == DialogResult.OK)
        {
            _txtMdbPath.Text = ofd.FileName;
        }
    }

    private async Task AnalizarDiferenciasMdbAsync()
    {
        string path = _txtMdbPath.Text.Trim();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            MessageBox.Show(this, "Seleccione un archivo .mdb / .accdb existente.", "Archivo Inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        await UiHelpers.RunSafeAsync(this, async () =>
        {
            _settings.LastMdbPath = path;
            _settingsStore.Save(_settings);

            _currentMdbPreview = await _app.AnalyzeAccessMdbDiffAsync(path, _chkMdbOmitirCeros.Checked);
            BindDiffGridRows(_dgvMdb, _currentMdbPreview.Analysis, _chkMdbSoloDif.Checked);

            string summary = FormatDiffSummary(Path.GetFileName(path), _currentMdbPreview.Analysis);
            _lblMdbResumenExtract.Text = summary;
            AppendMdbLogHeader(path, _currentMdbPreview.Package);
            _txtMdbLog.AppendText($"[{DateTime.Now:HH:mm:ss}] Análisis de diferencias: {summary}{Environment.NewLine}");
            NotifyStatus(summary);
        }, NotifyStatus, "Analizando diferencias entre Access MDB y SQLite...");
    }

    private async Task ImportarMdbAsync(bool cleanFirst)
    {
        string path = _txtMdbPath.Text.Trim();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            MessageBox.Show(this, "Seleccione un archivo .mdb / .accdb existente.", "Archivo Inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        await UiHelpers.RunSafeAsync(this, async () =>
        {
            _settings.LastMdbPath = path;
            _settingsStore.Save(_settings);

            AccessDiffPreviewDto preview = _currentMdbPreview ?? await _app.AnalyzeAccessMdbDiffAsync(path, _chkMdbOmitirCeros.Checked);
            _currentMdbPreview = preview;
            BindDiffGridRows(_dgvMdb, preview.Analysis, _chkMdbSoloDif.Checked);
            _lblMdbResumenExtract.Text = FormatDiffSummary(Path.GetFileName(path), preview.Analysis);
            AppendMdbLogHeader(path, preview.Package);

            SqliteCleanScope cleanScope = SqliteCleanScope.Ninguno;
            string? confirmPhrase = null;
            if (cleanFirst)
            {
                string banner = string.Create(
                    UiHelpers.EsCl,
                    $"Origen Access ({Path.GetFileName(path)}) validado con {preview.Analysis.TotalOrigenPesajes:N0} pesajes ({preview.Analysis.KilosOrigen:N0} Kg), {preview.Package.Clientes.Count:N0} clientes y {preview.Package.Productos.Count:N0} productos listos para importar desde cero.");
                using LimpiarTablasDialog dlg = new(_app, null, showPlantaOption: false, isPreImportClean: true, importSummaryBanner: banner);
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    NotifyStatus("Importación Access desde cero cancelada por el usuario.");
                    return;
                }

                cleanScope = dlg.SelectedScope;
                confirmPhrase = dlg.ConfirmationText;
            }

            ImportExecutionResultDto res = await _app.ImportAccessMdbWithOptionsAsync(
                path,
                preview.Package,
                _chkMdbOmitirCeros.Checked,
                cleanScope,
                _chkMdbActualizarDif.Checked,
                confirmPhrase);

            _txtMdbLog.AppendText(res.SummaryMessage.Replace("\r\n", "\n").Replace("\n", Environment.NewLine) + Environment.NewLine);
            await RefreshHistoryAndStatsCoreAsync(CancellationToken.None);

            _currentMdbPreview = await _app.AnalyzeAccessPackageDiffAsync(preview.Package, path, _chkMdbOmitirCeros.Checked);
            BindDiffGridRows(_dgvMdb, _currentMdbPreview.Analysis, _chkMdbSoloDif.Checked);
            _lblMdbResumenExtract.Text = FormatDiffSummary(Path.GetFileName(path), _currentMdbPreview.Analysis);

            MessageBox.Show(this, res.SummaryMessage, "Importación Access Completada", MessageBoxButtons.OK, MessageBoxIcon.Information);

            if ((res.ImportedPesajes > 0 || res.UpdatedPesajes > 0 || res.ClientesSynced > 0 || res.CleanResult is not null) && _onDataChanged is not null)
            {
                await _onDataChanged();
            }

            NotifyStatus($"Access MDB: +{res.ImportedPesajes:N0} nuevos, {res.UpdatedPesajes:N0} actualizados.");
        }, NotifyStatus, cleanFirst ? "Limpiando SQLite e importando desde Access..." : "Ejecutando importación incremental desde Access...");
    }

    private void AppendMdbLogHeader(string path, MdbExtractPackage pkg)
    {
        _txtMdbLog.Text = $"[{DateTime.Now:HH:mm:ss}] Origen Access: {path}{Environment.NewLine}" +
                          $"[{DateTime.Now:HH:mm:ss}] Destino SQLite: {_settings.SqliteDatabasePath}{Environment.NewLine}" +
                          $"[{DateTime.Now:HH:mm:ss}] {pkg.StatusMessage}{Environment.NewLine}";
        foreach (string w in pkg.Warnings)
        {
            _txtMdbLog.AppendText($"  [AVISO] {w}{Environment.NewLine}");
        }
    }

    private async Task OpenStandaloneCleanDialogAsync()
    {
        Planta selectedPlanta = UiHelpers.GetSelectedPlanta(_cmbPlanta);
        using LimpiarTablasDialog dlg = new(_app, selectedPlanta, showPlantaOption: true, isPreImportClean: false);
        if (dlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _currentFbPreview = null;
        _currentMdbPreview = null;
        _dgv.DataSource = null;
        _dgvMdb.DataSource = null;
        await RefreshHistoryAndStatsAsync();

        if (_onDataChanged is not null)
        {
            await _onDataChanged();
        }

        SqliteCleanResult? r = dlg.CleanResult;
        string msg = r is null
            ? $"Limpieza completada: {dlg.PurgedCount:N0} pesajes eliminados."
            : string.Create(UiHelpers.EsCl, $"Limpieza SQLite ({r.Scope.ToDisplayName()}) completada: {r.PesajesDeleted:N0} pesajes, {r.ClientesDeleted:N0} clientes y {r.ProductosDeleted:N0} productos eliminados.");
        NotifyStatus(msg);
        MessageBox.Show(this, msg, "Limpieza SQLite Completada", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ExportarVistaDiferencias(DoubleBufferedDataGridView grid, string reportTitle, string subtitleOrigin, string filePrefix)
    {
        if (grid.DataSource is not IEnumerable<ImportDiffRowDto> bound)
        {
            MessageBox.Show(this, "Consulte primero 'Ver Diferencias' antes de exportar.", "Sin Datos", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        List<ImportDiffRowDto> selected = [.. grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.DataBoundItem as ImportDiffRowDto).OfType<ImportDiffRowDto>()];
        List<ImportDiffRowDto> all = [.. bound];
        if (all.Count == 0)
        {
            MessageBox.Show(this, "No hay registros en la vista para exportar.", "Sin Datos", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        List<ImportDiffRowDto> target = selected.Count > 1 ? selected : all;
        string? path = UiHelpers.PromptSaveExcelPath(this, $"{filePrefix}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            string saved = _app.ExcelExporter.ExportReportePersonalizado(
                path,
                new ReportePersonalizadoPayload(
                    reportTitle,
                    subtitleOrigin,
                    [
                        ("Registros Exportados", target.Count.ToString("N0", UiHelpers.EsCl), selected.Count > 1 ? "Selección de filas" : "Vista completa"),
                        ("Nuevos", target.Count(x => x.DiffKind == ImportDiffKind.Nuevo).ToString("N0", UiHelpers.EsCl), string.Empty),
                        ("Con Diferencia", target.Count(x => x.DiffKind == ImportDiffKind.Diferencia).ToString("N0", UiHelpers.EsCl), string.Empty),
                        ("Kilos Netos", $"{target.Sum(x => (long)x.PesoNeto).ToString("N0", UiHelpers.EsCl)} Kg", string.Empty)
                    ],
                    [
                        new ExportTableSection(
                            "Diferencias",
                            "Comparativa Origen vs SQLite",
                            ["Estado", "Planta", "Folio", "Tipo", "Patente", "Bruto", "Tara", "Neto Kg", "Código", "Producto", "RUT", "Entidad", "Diferencia Detectada", "Ingreso"],
                            [.. target.Select(r => new object?[]
                            {
                                r.Estado, r.PlantaNombre, r.Folio, r.TipoPesajeRaw, r.Patente, r.PesoBruto, r.PesoTara,
                                r.PesoNeto, r.CodProducto, r.NomProducto, r.RutCliente, r.NomCliente, r.DetalleDiferencia, r.FechaIngreso
                            })])
                    ]));

            NotifyStatus($"Vista de diferencias exportada: {saved}");
            MessageBox.Show(this, $"Excel generado correctamente:\n{saved}", "Exportación Exitosa", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Error al Exportar", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task RefreshHistoryAndStatsAsync(CancellationToken ct = default)
    {
        await UiHelpers.RunSafeAsync(this, async () => await RefreshHistoryAndStatsCoreAsync(ct), NotifyStatus);
    }

    private async Task RefreshHistoryAndStatsCoreAsync(CancellationToken ct)
    {
        _allHistory = await _app.GetImportHistoryAsync(250, ct);
        DatabaseResumenStatsDto stats = await _app.GetDatabaseResumenStatsAsync(ct);

        _lblHistCountVal.Text = stats.TotalImportaciones.ToString("N0", UiHelpers.EsCl);
        _lblHistCountSub.Text = "Ejecuciones auditadas Origen -> Destino";

        _lblDbRowsVal.Text = string.Create(UiHelpers.EsCl, $"{stats.TotalPesajes:N0} pesajes");
        _lblDbRowsSub.Text = stats.FechaMinima.HasValue && stats.FechaMaxima.HasValue
            ? $"{stats.FechaMinima:dd/MM/yyyy} al {stats.FechaMaxima:dd/MM/yyyy}"
            : "Base sin pesajes aún";

        _lblDbKilosVal.Text = string.Create(UiHelpers.EsCl, $"{stats.TotalKilos:N0} Kg");
        _lblDbKilosSub.Text = string.Create(UiHelpers.EsCl, $"{stats.TotalClientes} clientes · {stats.TotalProductos} productos");

        _lblLastSyncVal.Text = stats.UltimaImportacionUtc.HasValue
            ? stats.UltimaImportacionUtc.Value.ToLocalTime().ToString("dd/MM HH:mm", UiHelpers.EsCl)
            : "Sin registros";
        _lblLastSyncSub.Text = stats.UltimoOrigen.Length > 34 ? stats.UltimoOrigen[..32] + "…" : stats.UltimoOrigen;

        ApplyHistoryFilter();
    }

    private void ApplyHistoryFilter()
    {
        string term = _txtFiltroHist.Text.Trim();
        List<ImportacionHistorial> filtered = string.IsNullOrEmpty(term)
            ? [.. _allHistory]
            : [.. _allHistory.Where(h =>
                h.OrigenDetalle.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                h.TipoOrigen.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                h.PlantaDestino.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                h.Usuario.Contains(term, StringComparison.OrdinalIgnoreCase))];

        _dgvHistory.DataSource = null;
        _dgvHistory.DataSource = filtered;
    }

    private void ExportarControlHistorial()
    {
        List<ImportacionHistorial> selected = [.. _dgvHistory.SelectedRows.Cast<DataGridViewRow>().Select(r => r.DataBoundItem as ImportacionHistorial).OfType<ImportacionHistorial>()];
        List<ImportacionHistorial> visible = [.. (_dgvHistory.DataSource as IEnumerable<ImportacionHistorial> ?? _allHistory)];
        List<ImportacionHistorial> toExport = selected.Count > 1 ? selected : visible;

        if (toExport.Count == 0)
        {
            MessageBox.Show(this, "No hay registros de importación para exportar.", "Sin Datos", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string? path = UiHelpers.PromptSaveExcelPath(this, $"Control_Importaciones_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            string saved = _app.ExcelExporter.ExportImportHistory(path, toExport);
            NotifyStatus($"Control de importaciones exportado: {saved}");
            MessageBox.Show(this, $"Control de importaciones exportado correctamente:\n{saved}", "Exportación Exitosa", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Error al Exportar", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public override void OpenSelectedTicketPdf()
    {
        if (_tabs.SelectedIndex == 0 && _dgv.CurrentRow?.DataBoundItem is ImportDiffRowDto fbRow && fbRow.Folio > 0)
        {
            UiHelpers.OpenTicketPdfPreview(this, _app, null, fbRow.Folio.ToString(CultureInfo.InvariantCulture), UiHelpers.GetSelectedPlanta(_cmbPlanta));
            return;
        }

        if (_tabs.SelectedIndex == 1 && _dgvMdb.CurrentRow?.DataBoundItem is ImportDiffRowDto mdbRow && mdbRow.Folio > 0)
        {
            UiHelpers.OpenTicketPdfPreview(this, _app, null, mdbRow.Folio.ToString(CultureInfo.InvariantCulture), mdbRow.Planta);
            return;
        }

        UiHelpers.OpenTicketPdfPreview(this, _app, null, null, _tabs.SelectedIndex == 0 ? UiHelpers.GetSelectedPlanta(_cmbPlanta) : null);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (ContextMenuStrip m in _menus) m.Dispose();
        }

        base.Dispose(disposing);
    }
}
