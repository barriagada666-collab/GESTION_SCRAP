using GestionScrap.Application.DTOs;
using GestionScrap.Application.Services;
using GestionScrap.Desktop.Forms.Dialogs;
using GestionScrap.Desktop.Theme;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;
using GestionScrap.Domain.Interfaces;

namespace GestionScrap.Desktop.Controls;

/// <summary>
/// Módulo 1: Informe Resumen Ejecutivo, Filtros Avanzados, Segmentación Dinámica, Comparativos YoY/MoM,
/// Fichas de Estadísticas y Exportación Completa o por Selección.
/// </summary>
public sealed class InformeResumenControl : ScrapTabControlBase
{
    private readonly ScrapApplicationService _app;
    private readonly IAuthService _auth;
    private readonly Action<int> _navigateToTab;

    private readonly ComboBox _cmbPlanta = new() { Width = 140 };
    private readonly ComboBox _cmbAvancePlanta = new() { Width = 152 };
    private readonly ComboBox _cmbTipo = new() { Width = 140 };
    private readonly ComboBox _cmbGrupo = new() { Width = 165, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _cmbSegmento = new() { Width = 145, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly DateTimePicker _dtpDesde = new();
    private readonly DateTimePicker _dtpHasta = new();
    private readonly TextBox _txtProveedor = new() { Width = 150 };
    private readonly TextBox _txtProducto = new() { Width = 135 };
    private readonly CheckBox _chkExcluirCeros = new() { Text = "Excluir totales en 0", AutoSize = true };
    private readonly CheckBox _chkSinTraslados = new() { Text = "Sin traslados", AutoSize = true };

    private readonly Button _btnConsultar;
    private readonly Button _btnTodoHistorial;
    private readonly Button _btnExportar;
    private readonly Button _btnExportarSeleccion;
    private readonly Button _btnLimpiarFiltros;
    private readonly Button _btnTicketPdf;
    private readonly Button _btnImportarAhora;
    private readonly Button _btnVerTodosMovs;
    private readonly Button _btnAvanceMesAnterior;
    private readonly Button _btnAvanceAyer;
    private readonly Button _btnExportarAvance;
    private readonly Button _btnExportarAvancePdf;
    private readonly Button _btnAuditoriaAvance;
    private readonly Button _btnHubInformes;
    private readonly Button _btnHubProveedores;
    private readonly Button _btnHubGrupos;

    private readonly Panel _emptyBanner = new();
    private readonly Label _lblKpiKilosVal;
    private readonly Label _lblKpiKilosSub;
    private readonly Label _lblKpiAvanceVal;
    private readonly Label _lblKpiAvanceSub;
    private readonly Label _lblKpiProvTopVal;
    private readonly Label _lblKpiProvTopSub;
    private readonly Label _lblKpiMatTopVal;
    private readonly Label _lblKpiMatTopSub;
    private readonly Label _lblKpiAnioCompVal;
    private readonly Label _lblKpiAnioCompSub;
    private readonly Label _lblHoyRecVal;
    private readonly Label _lblHoyMovIntVal;
    private readonly Label _lblHoyDespVal;
    private readonly Label _lblHoyTotVal;
    private readonly Label _lblFichaStats = new();

    private readonly TabControl _reportTabs = new() { Dock = DockStyle.Fill };

    // SubTab 1: Resumen & Gráficos
    private readonly DashboardChartControl _chartTendencia = new() { Dock = DockStyle.Fill };
    private readonly DashboardChartControl _chartTopProv = new() { Dock = DockStyle.Fill };
    private readonly DashboardChartControl _chartGrupos = new() { Dock = DockStyle.Fill };
    private readonly DoubleBufferedDataGridView _dgvPlantas = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = true };
    private readonly DoubleBufferedDataGridView _dgvUltimos = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = true };

    // SubTab 2: Comparativo Mes a Mes (MoM) & Año a Año (YoY)
    private readonly DashboardChartControl _chartYoY = new() { Dock = DockStyle.Fill };
    private readonly DoubleBufferedDataGridView _dgvAnual = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = true };
    private readonly DoubleBufferedDataGridView _dgvMensual = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = true };

    // SubTab 3: Segmentación Dinámica y Explorador
    private readonly Label _lblSegStatus = new();
    private readonly DoubleBufferedDataGridView _dgvSegmentacion = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = true };
    private readonly DoubleBufferedDataGridView _dgvMovimientos = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = true };

    // SubTab Principal: Avance e Informe de Recepción de Scrap (Excel 4 Hojas)
    private readonly TabPage _tpAvance = new("Avance Recepción Scrap");
    private readonly Label _lblAvanceSummary = new();
    private readonly DashboardChartControl _chartAvanceMateriales = new() { Dock = DockStyle.Top, Height = 156 };
    private readonly DoubleBufferedDataGridView _dgvAvanceProveedores = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = true };
    private readonly DoubleBufferedDataGridView _dgvAvanceMateriales = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = true };
    private readonly DoubleBufferedDataGridView _dgvAvanceVicky = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = true };
    private readonly DoubleBufferedDataGridView _dgvAvanceGiaier = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, MultiSelect = true };

    private readonly List<ContextMenuStrip> _menus = [];
    private InformeResumenDto? _lastDto;
    private AvanceRecepcionScrapDto? _lastAvanceDto;
    private PesajeIntegrityAuditDto? _lastAuditDto;
    private IReadOnlyList<MaterialGroupNode> _nodes = [];
    private Dictionary<string, string> _productGroupMap = new(StringComparer.OrdinalIgnoreCase);
    private bool _suppressFilterEvents;

    private sealed record GrupoOpt(long? NodeId, string Label) { public override string ToString() => Label; }
    private sealed record SegmentoOpt(SegmentacionDimension Dimension, string Label) { public override string ToString() => Label; }

    public override void FocusSearch() => _txtProveedor.Focus();

    public InformeResumenControl(ScrapApplicationService app, IAuthService auth, Action<int> navigateToTab)
    {
        _app = app;
        _auth = auth;
        _navigateToTab = navigateToTab;

        Dock = DockStyle.Fill;
        BackColor = AppTheme.CanvasLight;
        Padding = new Padding(12);
        Size = new Size(1280, 760);

        _cmbPlanta.Width = 136;
        _cmbPlanta.Margin = new Padding(0, 3, 6, 3);
        _cmbTipo.Width = 138;
        _cmbTipo.Margin = new Padding(0, 3, 6, 3);
        _cmbGrupo.Width = 158;
        _cmbGrupo.Margin = new Padding(0, 3, 6, 3);
        _cmbSegmento.Width = 142;
        _cmbSegmento.Margin = new Padding(0, 3, 6, 3);
        _txtProveedor.Width = 150;
        _txtProveedor.Margin = new Padding(0, 3, 6, 3);
        _txtProducto.Width = 128;
        _txtProducto.Margin = new Padding(0, 3, 6, 3);

        UiHelpers.PopulatePlantaFilterCombo(_cmbPlanta);
        UiHelpers.PopulatePlantaFilterCombo(_cmbAvancePlanta);
        _cmbAvancePlanta.Margin = new Padding(0, 3, 8, 3);
        _cmbPlanta.SelectedIndexChanged += async (_, _) => await SyncPlantaAndReloadAsync(fromAvance: false);
        _cmbAvancePlanta.SelectedIndexChanged += async (_, _) => await SyncPlantaAndReloadAsync(fromAvance: true);
        UiHelpers.PopulateTipoFilterCombo(_cmbTipo, defaultRecepcion: false);

        _cmbGrupo.Font = AppTheme.FontBody;
        _cmbGrupo.Items.Add(new GrupoOpt(null, "Todos los Grupos"));
        _cmbGrupo.SelectedIndex = 0;

        _cmbSegmento.Font = AppTheme.FontBody;
        _cmbSegmento.Items.AddRange(
        [
            new SegmentoOpt(SegmentacionDimension.GrupoMaterial, "Grupo Material"),
            new SegmentoOpt(SegmentacionDimension.Planta, "Planta"),
            new SegmentoOpt(SegmentacionDimension.TipoPesaje, "Tipo Movimiento"),
            new SegmentoOpt(SegmentacionDimension.Proveedor, "Proveedor / Entidad"),
            new SegmentoOpt(SegmentacionDimension.Cliente, "Cliente"),
            new SegmentoOpt(SegmentacionDimension.Producto, "Producto"),
            new SegmentoOpt(SegmentacionDimension.Patente, "Patente"),
            new SegmentoOpt(SegmentacionDimension.Origen, "Origen"),
            new SegmentoOpt(SegmentacionDimension.EstadoPesaje, "Estado Pesaje"),
            new SegmentoOpt(SegmentacionDimension.Mes, "Mes"),
            new SegmentoOpt(SegmentacionDimension.Anio, "Año")
        ]);
        _cmbSegmento.SelectedIndex = 0;

        (DateOnly defDesde, DateOnly defHasta) = BusinessRules.ResolveDefaultAvanceRange(DateOnly.FromDateTime(DateTime.Today));
        _dtpDesde.Value = defDesde.ToDateTime(TimeOnly.MinValue);
        _dtpHasta.Value = defHasta.ToDateTime(TimeOnly.MinValue);
        AppTheme.ApplyDatePickerStyle(_dtpDesde);
        AppTheme.ApplyDatePickerStyle(_dtpHasta);
        _dtpDesde.Margin = new Padding(0, 3, 6, 3);
        _dtpHasta.Margin = new Padding(0, 3, 6, 3);

        AppTheme.ApplyInputStyle(_txtProveedor);
        _txtProveedor.PlaceholderText = "Proveedor / RUT / Patente";
        _txtProveedor.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await ActivateAsync();
            }
        };
        AppTheme.ApplyInputStyle(_txtProducto);
        _txtProducto.PlaceholderText = "Cód / Producto";
        _txtProducto.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await ActivateAsync();
            }
        };

        _chkExcluirCeros.Font = AppTheme.FontBodyBold;
        _chkExcluirCeros.Margin = new Padding(8, 7, 8, 3);
        _chkExcluirCeros.CheckedChanged += async (_, _) =>
        {
            if (!_suppressFilterEvents)
            {
                await ActivateAsync();
            }
        };

        _chkSinTraslados.Font = AppTheme.FontBody;
        _chkSinTraslados.Margin = new Padding(6, 7, 6, 3);
        _chkSinTraslados.CheckedChanged += async (_, _) =>
        {
            if (!_suppressFilterEvents)
            {
                await ActivateAsync();
            }
        };

        _btnConsultar = AppTheme.CreateButton("Analizar", IconKind.Search, ButtonVariant.Primary,
            async (_, _) => await ActivateAsync(), "Ejecuta análisis, KPIs, comparativos y segmentación", Tip, 0, 32);
        _btnTodoHistorial = AppTheme.CreateButton("Histórico", IconKind.Refresh, ButtonVariant.Secondary,
            async (_, _) =>
            {
                _dtpDesde.Value = new DateTime(2011, 1, 1);
                _dtpHasta.Value = DateTime.Today;
                await ActivateAsync();
            }, "Amplía el rango de consulta desde 2011 hasta hoy", Tip, 0, 32);
        _btnLimpiarFiltros = AppTheme.CreateButton("Limpiar", IconKind.Close, ButtonVariant.Secondary,
            async (_, _) => await ClearFiltersAsync(), "Restablece todos los filtros", Tip, 0, 32);
        _btnExportar = AppTheme.CreateButton("Exportar Resumen", IconKind.Excel, ButtonVariant.Success,
            (_, _) => ExportarResumenDirecto(), "Exporta informe resumen completo a Excel (.xlsx)", Tip, 0, 32);
        _btnExportarSeleccion = AppTheme.CreateButton("Exportar Selección...", IconKind.Save, ButtonVariant.Gold,
            (_, _) => ExportarPersonalizado(), "Exportar solo las filas seleccionadas o armar un informe personalizado", Tip, 0, 32);
        _btnTicketPdf = AppTheme.CreateButton("Ticket PDF", IconKind.TicketPdf, ButtonVariant.Gold,
            (_, _) => OpenSelectedTicketPdf(), "Buscar pesaje por Folio o visualizar el Ticket en PDF (Ctrl+T)", Tip, 0, 32);

        FlowLayoutPanel r1 = UiHelpers.CreateFilterRow(
            UiHelpers.CreateFilterLabel("Planta:", 0),
            _cmbPlanta,
            UiHelpers.CreateFilterLabel("Mov:"),
            _cmbTipo,
            UiHelpers.CreateFilterLabel("Grupo:"),
            _cmbGrupo,
            UiHelpers.CreateFilterLabel("Desde:"),
            _dtpDesde,
            UiHelpers.CreateFilterLabel("Hasta:"),
            _dtpHasta);

        FlowLayoutPanel r2 = UiHelpers.CreateFilterRow(
            UiHelpers.CreateFilterLabel("Segmentar:", 0),
            _cmbSegmento,
            UiHelpers.CreateFilterLabel("Prov:"),
            _txtProveedor,
            UiHelpers.CreateFilterLabel("Prod:"),
            _txtProducto,
            _chkExcluirCeros,
            _chkSinTraslados);

        FlowLayoutPanel r3 = UiHelpers.CreateFilterRow(
            _btnConsultar, _btnTodoHistorial, _btnLimpiarFiltros, _btnExportar, _btnExportarSeleccion, _btnTicketPdf);

        Panel filterCard = UiHelpers.BuildAutoFilterCard(r1, r2, r3);

        _emptyBanner.Dock = DockStyle.Top;
        _emptyBanner.Height = 50;
        _emptyBanner.BackColor = Color.FromArgb(254, 249, 195);
        _emptyBanner.Padding = new Padding(12, 6, 12, 6);
        _emptyBanner.Visible = false;
        Label lblBannerMsg = new()
        {
            Text = "Aún no hay pesajes registrados en SQLite. Importe los datos reales desde WMDBSPC.GDB:",
            Font = AppTheme.FontBodyBold,
            ForeColor = AppTheme.HeaderDark,
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _btnImportarAhora = AppTheme.CreateButton("Ir a Importador Firebird", IconKind.Import, ButtonVariant.Gold,
            (_, _) => _navigateToTab(Forms.AppModuleIndex.ImportadorBd), "Abrir módulo Importador WMDBSPC.GDB", Tip, 0, 34);
        _btnImportarAhora.Margin = new Padding(0, 2, 0, 0);
        FlowLayoutPanel bannerRight = new() { Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false };
        bannerRight.Controls.Add(_btnImportarAhora);
        _emptyBanner.Controls.Add(lblBannerMsg);
        _emptyBanner.Controls.Add(bannerRight);

        TableLayoutPanel kpis = UiHelpers.CreateKpiPanel(5, 102);
        kpis.Controls.Add(UiHelpers.CreateKpiCard("KG PESO NETO / AÑO ANT.", AppTheme.AccentCyan, out _lblKpiKilosVal, out _lblKpiKilosSub), 0, 0);
        kpis.Controls.Add(UiHelpers.CreateKpiCard("AVANCE SCRAP (TIPO 1)", AppTheme.AccentGold, out _lblKpiAvanceVal, out _lblKpiAvanceSub), 1, 0);
        kpis.Controls.Add(UiHelpers.CreateKpiCard("PROVEEDOR MÁS KILOS", AppTheme.AccentBlue, out _lblKpiProvTopVal, out _lblKpiProvTopSub), 2, 0);
        kpis.Controls.Add(UiHelpers.CreateKpiCard("MATERIAL MÁS KILOS", AppTheme.AccentEmerald, out _lblKpiMatTopVal, out _lblKpiMatTopSub), 3, 0);
        kpis.Controls.Add(UiHelpers.CreateKpiCard("COMPARATIVO AÑO", AppTheme.SidebarDark, out _lblKpiAnioCompVal, out _lblKpiAnioCompSub), 4, 0);

        Panel todayStrip = UiHelpers.CreateTodayKpiStrip(out _lblHoyRecVal, out _lblHoyMovIntVal, out _lblHoyDespVal, out _lblHoyTotVal);

        Panel statsBanner = new()
        {
            Dock = DockStyle.Top,
            Height = 34,
            BackColor = AppTheme.HeaderDark,
            Padding = new Padding(12, 4, 12, 4),
            Margin = new Padding(0, 2, 0, 6)
        };
        _lblFichaStats.Dock = DockStyle.Fill;
        _lblFichaStats.Font = AppTheme.FontSmallBold;
        _lblFichaStats.ForeColor = AppTheme.AccentGold;
        _lblFichaStats.UseMnemonic = false;
        _lblFichaStats.AutoEllipsis = true;
        _lblFichaStats.TextAlign = ContentAlignment.MiddleLeft;
        _lblFichaStats.Text = "Ficha Estadística: cargando indicadores del período...";
        statsBanner.Controls.Add(_lblFichaStats);

        _reportTabs.Font = AppTheme.FontBodyBold;

        // Tab 1: Resumen Ejecutivo y Gráficos
        TabPage tpResumen = new("Resumen y Gráficos") { BackColor = AppTheme.CanvasLight, Padding = new Padding(6) };
        TableLayoutPanel charts = new() { Dock = DockStyle.Top, Height = 215, ColumnCount = 3, RowCount = 1 };
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37F));
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33F));
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30F));
        _chartTendencia.Margin = new Padding(3);
        _chartTopProv.Margin = new Padding(3);
        _chartGrupos.Margin = new Padding(3);
        charts.Controls.Add(_chartTendencia, 0, 0);
        charts.Controls.Add(_chartTopProv, 1, 0);
        charts.Controls.Add(_chartGrupos, 2, 0);

        TableLayoutPanel bottom = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 4, 0, 0) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35F));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65F));

        Panel pnlPlantas = new() { Dock = DockStyle.Fill, BackColor = AppTheme.CardSurface, Margin = new Padding(3), Padding = new Padding(8) };
        AppTheme.StyleCorporateCard(pnlPlantas, AppTheme.AccentBlue, null, AppTheme.CardBorder);
        Label lblPlTitle = new() { Text = "Resumen por Planta", Font = AppTheme.FontSection, ForeColor = AppTheme.AccentBlue, Dock = DockStyle.Top, Height = 24 };
        _dgvPlantas.Columns.AddRange(
        [
            UiHelpers.AddTextCol("Planta", nameof(PlantaResumenItem.NombrePlanta), 100),
            UiHelpers.AddNumberCol("Viajes", nameof(PlantaResumenItem.Viajes), "N0", 55),
            UiHelpers.AddNumberCol("Kilos", nameof(PlantaResumenItem.Kilos), "N0", 85),
            UiHelpers.AddNumberCol("%", nameof(PlantaResumenItem.Porcentaje), "N1", 50)
        ]);
        pnlPlantas.Controls.Add(_dgvPlantas);
        pnlPlantas.Controls.Add(lblPlTitle);

        Panel pnlUltimos = new() { Dock = DockStyle.Fill, BackColor = AppTheme.CardSurface, Margin = new Padding(3), Padding = new Padding(8) };
        AppTheme.StyleCorporateCard(pnlUltimos, AppTheme.HeaderDark, null, AppTheme.CardBorder);
        Label lblUltTitle = new() { Text = "Últimos Movimientos (multi-selección habilitada)", Font = AppTheme.FontSection, ForeColor = AppTheme.HeaderDark, Dock = DockStyle.Top, Height = 24 };
        _dgvUltimos.Columns.AddRange(
        [
            UiHelpers.AddNumberCol("Folio", nameof(Pesaje.Folio), "N0", 55),
            UiHelpers.AddTextCol("Planta", nameof(Pesaje.Planta), 65),
            UiHelpers.AddDateCol("Fecha", nameof(Pesaje.FechaIngreso), 70),
            UiHelpers.AddTextCol("Patente", nameof(Pesaje.Patente), 60),
            UiHelpers.AddTextCol("Proveedor", nameof(Pesaje.NomCliente), 130),
            UiHelpers.AddTextCol("Grupo Material", nameof(Pesaje.GrupoMaterial), 115),
            UiHelpers.AddNumberCol("Neto Kg", nameof(Pesaje.PesoNeto), "N0", 65)
        ]);
        pnlUltimos.Controls.Add(_dgvUltimos);
        pnlUltimos.Controls.Add(lblUltTitle);

        bottom.Controls.Add(pnlPlantas, 0, 0);
        bottom.Controls.Add(pnlUltimos, 1, 0);
        tpResumen.Controls.Add(bottom);
        tpResumen.Controls.Add(charts);

        // Tab 2: Comparativo Mes a Mes (MoM) y Año a Año (YoY)
        TabPage tpComp = new("Comparativos YoY / MoM") { BackColor = AppTheme.CanvasLight, Padding = new Padding(6) };
        TableLayoutPanel compTop = new() { Dock = DockStyle.Top, Height = 215, ColumnCount = 2, RowCount = 1 };
        compTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48F));
        compTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52F));
        _chartYoY.Margin = new Padding(3);

        Panel pnlAnual = new() { Dock = DockStyle.Fill, BackColor = AppTheme.CardSurface, Margin = new Padding(3), Padding = new Padding(8) };
        AppTheme.StyleCorporateCard(pnlAnual, AppTheme.SidebarDark, null, AppTheme.CardBorder);
        Label lblAnualTitle = new() { Text = "Comparativo Año a Año (YoY)", Font = AppTheme.FontSection, ForeColor = AppTheme.SidebarDark, Dock = DockStyle.Top, Height = 24 };
        _dgvAnual.Columns.AddRange(
        [
            UiHelpers.AddNumberCol("Año", nameof(ComparativoAnualDto.Anio), "0", 48),
            UiHelpers.AddNumberCol("Viajes", nameof(ComparativoAnualDto.Viajes), "N0", 56),
            UiHelpers.AddNumberCol("Kilos", nameof(ComparativoAnualDto.Kilos), "N0", 85),
            UiHelpers.AddNumberCol("Ton.", nameof(ComparativoAnualDto.Toneladas), "N1", 62),
            UiHelpers.AddNumberCol("Año Ant. Kg", nameof(ComparativoAnualDto.KilosAnioAnterior), "N0", 82),
            UiHelpers.AddNumberCol("Var YoY %", nameof(ComparativoAnualDto.VariacionAnualPct), "N1", 62),
            UiHelpers.AddNumberCol("% Hist.", nameof(ComparativoAnualDto.ParticipacionHistoricaPct), "N1", 52),
            UiHelpers.AddNumberCol("Prom Kg/V", nameof(ComparativoAnualDto.PromedioKgViaje), "N0", 65)
        ]);
        _dgvAnual.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && _dgvAnual.Columns[e.ColumnIndex].DataPropertyName == nameof(ComparativoAnualDto.VariacionAnualPct))
            {
                UiHelpers.FormatVarianceCell(e);
            }
        };
        pnlAnual.Controls.Add(_dgvAnual);
        pnlAnual.Controls.Add(lblAnualTitle);
        compTop.Controls.Add(_chartYoY, 0, 0);
        compTop.Controls.Add(pnlAnual, 1, 0);

        Panel pnlMensual = new() { Dock = DockStyle.Fill, BackColor = AppTheme.CardSurface, Margin = new Padding(3, 6, 3, 0), Padding = new Padding(8) };
        AppTheme.StyleCorporateCard(pnlMensual, AppTheme.AccentBlue, null, AppTheme.CardBorder);
        Label lblMensualTitle = new() { Text = "Comparativo Mes a Mes (MoM) vs Mismo Mes Año Anterior (YoY)", Font = AppTheme.FontSection, ForeColor = AppTheme.AccentBlue, Dock = DockStyle.Top, Height = 24 };
        _dgvMensual.Columns.AddRange(
        [
            UiHelpers.AddTextCol("Mes", nameof(ComparativoMensualDto.MesLabel), 85),
            UiHelpers.AddNumberCol("Viajes", nameof(ComparativoMensualDto.Viajes), "N0", 55),
            UiHelpers.AddNumberCol("Kilos Mes", nameof(ComparativoMensualDto.KilosActual), "N0", 90),
            UiHelpers.AddNumberCol("Mes Ant.", nameof(ComparativoMensualDto.KilosMesAnterior), "N0", 85),
            UiHelpers.AddNumberCol("Var MoM %", nameof(ComparativoMensualDto.VariacionMoMPct), "N1", 68),
            UiHelpers.AddNumberCol("Mismo Mes Año Ant.", nameof(ComparativoMensualDto.KilosAnioAnterior), "N0", 95),
            UiHelpers.AddNumberCol("Var YoY %", nameof(ComparativoMensualDto.VariacionYoYPct), "N1", 68),
            UiHelpers.AddNumberCol("Prom Kg/Viaje", nameof(ComparativoMensualDto.PromedioKgViaje), "N0", 70)
        ]);
        _dgvMensual.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 &&
                (_dgvMensual.Columns[e.ColumnIndex].DataPropertyName == nameof(ComparativoMensualDto.VariacionMoMPct) ||
                 _dgvMensual.Columns[e.ColumnIndex].DataPropertyName == nameof(ComparativoMensualDto.VariacionYoYPct)))
            {
                UiHelpers.FormatVarianceCell(e);
            }
        };
        pnlMensual.Controls.Add(_dgvMensual);
        pnlMensual.Controls.Add(lblMensualTitle);

        tpComp.Controls.Add(pnlMensual);
        tpComp.Controls.Add(compTop);

        // Tab 3: Segmentación Dinámica y Explorador de Datos
        TabPage tpSeg = new("Segmentación y Datos") { BackColor = AppTheme.CanvasLight, Padding = new Padding(6) };
        SplitContainer segSplit = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        UiHelpers.ConfigureSplitter(segSplit, 0.45, 140, 140);

        Panel pnlSegTop = new() { Dock = DockStyle.Fill, BackColor = AppTheme.CardSurface, Padding = new Padding(8) };
        AppTheme.StyleCorporateCard(pnlSegTop, AppTheme.SidebarDark, null, AppTheme.CardBorder);
        Panel segHdr = new() { Dock = DockStyle.Top, Height = 40, Padding = new Padding(0, 0, 0, 4) };
        Label lblSegTitle = new() { Text = "Segmentación Dinámica (seleccione una o varias filas para filtrar/exportar)", Font = AppTheme.FontSection, ForeColor = AppTheme.SidebarDark, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        _btnVerTodosMovs = AppTheme.CreateButton("Ver Todos", IconKind.Refresh, ButtonVariant.Secondary,
            (_, _) =>
            {
                _dgvSegmentacion.ClearSelection();
                BindMovimientosGrid(_lastDto?.MovimientosFiltrados ?? []);
            }, "Mostrar todos los movimientos filtrados sin filtro por segmento", Tip, 0, 32);
        _btnVerTodosMovs.Margin = new Padding(8, 2, 0, 0);
        FlowLayoutPanel segHdrRight = new() { Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false };
        segHdrRight.Controls.Add(_btnVerTodosMovs);
        segHdr.Controls.Add(lblSegTitle);
        segHdr.Controls.Add(segHdrRight);

        _dgvSegmentacion.Columns.AddRange(
        [
            UiHelpers.AddTextCol("Segmento", nameof(SegmentacionItemDto.Segmento), 160),
            UiHelpers.AddNumberCol("Viajes", nameof(SegmentacionItemDto.Viajes), "N0", 55),
            UiHelpers.AddNumberCol("Kilos Actual", nameof(SegmentacionItemDto.KilosActual), "N0", 90),
            UiHelpers.AddNumberCol("% Part.", nameof(SegmentacionItemDto.ParticipacionPct), "N1", 55),
            UiHelpers.AddNumberCol("Prom Kg/V", nameof(SegmentacionItemDto.PromedioKgViaje), "N0", 65),
            UiHelpers.AddNumberCol("Período Ant.", nameof(SegmentacionItemDto.KilosPeriodoAnterior), "N0", 85),
            UiHelpers.AddNumberCol("Var %", nameof(SegmentacionItemDto.VariacionPct), "N1", 55),
            UiHelpers.AddNumberCol("Prov. Únicos", nameof(SegmentacionItemDto.ProveedoresUnicos), "N0", 60)
        ]);
        _dgvSegmentacion.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && _dgvSegmentacion.Columns[e.ColumnIndex].DataPropertyName == nameof(SegmentacionItemDto.VariacionPct))
            {
                UiHelpers.FormatVarianceCell(e);
            }
        };
        _dgvSegmentacion.SelectionChanged += (_, _) => ApplySegmentSelectionFilter();

        pnlSegTop.Controls.Add(_dgvSegmentacion);
        pnlSegTop.Controls.Add(segHdr);

        Panel pnlSegBot = new() { Dock = DockStyle.Fill, BackColor = AppTheme.CardSurface, Padding = new Padding(8) };
        AppTheme.StyleCorporateCard(pnlSegBot, AppTheme.AccentCyan, null, AppTheme.CardBorder);
        _lblSegStatus.Text = "Movimientos Filtrados (Ctrl/Shift + clic para exportar filas específicas)";
        _lblSegStatus.Font = AppTheme.FontSection;
        _lblSegStatus.ForeColor = AppTheme.AccentBlue;
        _lblSegStatus.Dock = DockStyle.Top;
        _lblSegStatus.Height = 24;

        _dgvMovimientos.Columns.AddRange(
        [
            UiHelpers.AddNumberCol("Folio", nameof(Pesaje.Folio), "N0", 55),
            UiHelpers.AddTextCol("Planta", nameof(Pesaje.Planta), 65),
            UiHelpers.AddDateCol("Fecha", nameof(Pesaje.FechaIngreso), 70),
            UiHelpers.AddTextCol("Patente", nameof(Pesaje.Patente), 60),
            UiHelpers.AddTextCol("RUT", nameof(Pesaje.RutCliente), 75),
            UiHelpers.AddTextCol("Proveedor", nameof(Pesaje.NomCliente), 135),
            UiHelpers.AddTextCol("Grupo Material", nameof(Pesaje.GrupoMaterial), 115),
            UiHelpers.AddTextCol("Cód", nameof(Pesaje.CodProducto), 68),
            UiHelpers.AddTextCol("Producto", nameof(Pesaje.NomProducto), 120),
            UiHelpers.AddTextCol("Origen", nameof(Pesaje.Origen), 80),
            UiHelpers.AddNumberCol("Neto Kg", nameof(Pesaje.PesoNeto), "N0", 68)
        ]);
        pnlSegBot.Controls.Add(_dgvMovimientos);
        pnlSegBot.Controls.Add(_lblSegStatus);

        segSplit.Panel1.Controls.Add(pnlSegTop);
        segSplit.Panel2.Controls.Add(pnlSegBot);
        tpSeg.Controls.Add(segSplit);

        // Tab 4: Réplica Avance de Recepción de Scrap (4 hojas Excel con fórmulas)
        _tpAvance.BackColor = AppTheme.CanvasLight;
        _tpAvance.Padding = new Padding(6);

        _lblAvanceSummary.Dock = DockStyle.Top;
        _lblAvanceSummary.Height = 24;
        _lblAvanceSummary.Font = AppTheme.FontBodyBold;
        _lblAvanceSummary.ForeColor = AppTheme.HeaderDark;
        _lblAvanceSummary.UseMnemonic = false;
        _lblAvanceSummary.AutoEllipsis = true;
        _lblAvanceSummary.TextAlign = ContentAlignment.MiddleLeft;
        _lblAvanceSummary.Text = "Avance Recepción de Scrap (Tipo 1) + Procesadora Giaier SpA (Tipos 1+2+3)";

        _btnAvanceMesAnterior = AppTheme.CreateButton("Mes Anterior", IconKind.Refresh, ButtonVariant.Secondary,
            async (_, _) =>
            {
                DateTime refMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-1);
                _dtpDesde.Value = refMonth;
                _dtpHasta.Value = refMonth.AddMonths(1).AddDays(-1);
                _reportTabs.SelectedTab = _tpAvance;
                await ActivateAsync();
            }, "Selecciona el mes calendario completo anterior para generar el Informe de Recepción de Scrap cerrado", Tip, 0, 30, AppTheme.FontButtonCompact);

        _btnAvanceAyer = AppTheme.CreateButton("Corte Oficial (Al Ayer)", IconKind.Document, ButtonVariant.Secondary,
            async (_, _) =>
            {
                (DateOnly defDesde, DateOnly defHasta) = BusinessRules.ResolveDefaultAvanceRange(DateOnly.FromDateTime(DateTime.Today));
                _dtpDesde.Value = defDesde.ToDateTime(TimeOnly.MinValue);
                _dtpHasta.Value = defHasta.ToDateTime(TimeOnly.MinValue);
                _reportTabs.SelectedTab = _tpAvance;
                await ActivateAsync();
            }, "Ajusta el rango del 1° del mes hasta ayer (día calendario anterior) según regla oficial", Tip, 0, 30, AppTheme.FontButtonCompact);

        _btnExportarAvance = AppTheme.CreateButton("Exportar Avance Scrap (.xlsx)", IconKind.Excel, ButtonVariant.Gold,
            (_, _) => ExportarAvanceReplica(), "Genera el libro Excel oficial AVANCE DE RECEPCION DE SCRAP AL DD-MM-AAAA.xlsx con 4 hojas y fórmulas", Tip, 0, 30, AppTheme.FontButtonCompact);

        _btnExportarAvancePdf = AppTheme.CreateButton("Exportar Avance PDF (.pdf)", IconKind.TicketPdf, ButtonVariant.Primary,
            (_, _) => ExportarAvancePdf(), "Genera el informe ejecutivo PDF AVANCE DE RECEPCION DE SCRAP AL DD-MM-AAAA.pdf", Tip, 0, 30, AppTheme.FontButtonCompact);

        _btnAuditoriaAvance = AppTheme.CreateButton("Auditoría: Sin Datos", IconKind.Shield, ButtonVariant.Secondary,
            (_, _) => VerAuditoriaDatosAvance(), "Revisa registros observados (post-corte excluidos, Neto != |Bruto-Tara|, pendientes, anulados o duplicados)", Tip, 0, 30, AppTheme.FontButtonCompact);

        _btnHubInformes = AppTheme.CreateButton("Informes Pesajes", IconKind.Document, ButtonVariant.Secondary,
            (_, _) => _navigateToTab(Forms.AppModuleIndex.InformesPesajes), "Abre el Centro de Informes por Patente, Material, Proveedor y RUT (Ctrl+2)", Tip, 0, 28, AppTheme.FontButtonCompact);
        _btnHubProveedores = AppTheme.CreateButton("Ranking Proveedores", IconKind.Store, ButtonVariant.Secondary,
            (_, _) => _navigateToTab(Forms.AppModuleIndex.AnalisisProveedores), "Abre Análisis Pareto ABC de Proveedores (Ctrl+3)", Tip, 0, 28, AppTheme.FontButtonCompact);
        _btnHubGrupos = AppTheme.CreateButton("Grupos de Material", IconKind.Layers, ButtonVariant.Secondary,
            (_, _) => _navigateToTab(Forms.AppModuleIndex.GruposMaterial), "Abre Jerarquía de Grupos de Material (Ctrl+4)", Tip, 0, 28, AppTheme.FontButtonCompact);

        FlowLayoutPanel avHdrRow = UiHelpers.CreateFilterRow(
            UiHelpers.CreateFilterLabel("Planta Avance:", 0),
            _cmbAvancePlanta,
            _btnAvanceMesAnterior,
            _btnAvanceAyer,
            _btnExportarAvance,
            _btnExportarAvancePdf,
            _btnAuditoriaAvance);

        FlowLayoutPanel avHubRow = UiHelpers.CreateFilterRow(
            UiHelpers.CreateFilterLabel("Acceso Directo Informes:", 0),
            _btnHubInformes,
            _btnHubProveedores,
            _btnHubGrupos);

        Panel pnlAvanceHdr = UiHelpers.BuildAutoFilterCard(avHdrRow, avHubRow);
        Panel pnlAvanceTopWrap = new()
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(0, 0, 0, 2)
        };
        pnlAvanceTopWrap.Controls.Add(pnlAvanceHdr);
        pnlAvanceTopWrap.Controls.Add(_lblAvanceSummary);

        SplitContainer avanceSplit = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        UiHelpers.ConfigureSplitter(avanceSplit, 0.56, 130, 120);

        TableLayoutPanel avanceTop = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 4, 0, 2) };
        avanceTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F));
        avanceTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));

        Panel pnlAvProv = new() { Dock = DockStyle.Fill, BackColor = AppTheme.CardSurface, Margin = new Padding(0, 0, 3, 0), Padding = new Padding(6) };
        AppTheme.StyleCorporateCard(pnlAvProv, AppTheme.SidebarDark, null, AppTheme.CardBorder);
        Label lblAvProvTitle = new() { Text = "Hoja 1: ANALISIS DE PROVEEDORES (5 Bloques · Recepción Tipo 1)", Font = AppTheme.FontSection, ForeColor = AppTheme.SidebarDark, Dock = DockStyle.Top, Height = 22 };
        _dgvAvanceProveedores.Columns.AddRange(
        [
            UiHelpers.AddTextCol("Bloque", nameof(AvanceProveedorComparativoDto.Bloque), 125),
            UiHelpers.AddTextCol("Ciudad", nameof(AvanceProveedorComparativoDto.Ciudad), 78),
            UiHelpers.AddTextCol("Proveedor", nameof(AvanceProveedorComparativoDto.Proveedor), 145),
            UiHelpers.AddNumberCol("Año Ant.", nameof(AvanceProveedorComparativoDto.KilosMismoMesAnioAnt), "N0", 72),
            UiHelpers.AddNumberCol("Mes Ant.", nameof(AvanceProveedorComparativoDto.KilosMesAnterior), "N0", 72),
            UiHelpers.AddNumberCol("Día Ant.", nameof(AvanceProveedorComparativoDto.KilosDiaAnterior), "N0", 72),
            UiHelpers.AddNumberCol("Acum. Corte", nameof(AvanceProveedorComparativoDto.KilosAcumuladoCorte), "N0", 80),
            UiHelpers.AddNumberCol("Av. Día", nameof(AvanceProveedorComparativoDto.DeltaUltimoDia), "N0", 62),
            UiHelpers.AddNumberCol("Var %", nameof(AvanceProveedorComparativoDto.VariacionVsMesAnteriorPct), "N1", 56)
        ]);
        _dgvAvanceProveedores.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && _dgvAvanceProveedores.Columns[e.ColumnIndex].DataPropertyName == nameof(AvanceProveedorComparativoDto.VariacionVsMesAnteriorPct))
            {
                UiHelpers.FormatVarianceCell(e);
            }
        };
        pnlAvProv.Controls.Add(_dgvAvanceProveedores);
        pnlAvProv.Controls.Add(lblAvProvTitle);

        Panel pnlAvMat = new() { Dock = DockStyle.Fill, BackColor = AppTheme.CardSurface, Margin = new Padding(3, 0, 0, 0), Padding = new Padding(6) };
        AppTheme.StyleCorporateCard(pnlAvMat, AppTheme.AccentBlue, null, AppTheme.CardBorder);
        Label lblAvMatTitle = new() { Text = "Hoja 2: RESUMEN DE COMPRAS POR MATERIAL (6 Categorías)", Font = AppTheme.FontSection, ForeColor = AppTheme.AccentBlue, Dock = DockStyle.Top, Height = 22 };
        _dgvAvanceMateriales.Columns.AddRange(
        [
            UiHelpers.AddTextCol("Categoría Material", nameof(AvanceMaterialResumenDto.Material), 130),
            UiHelpers.AddNumberCol("Bod. Vicky", nameof(AvanceMaterialResumenDto.KilosBodegaVicky), "N0", 75),
            UiHelpers.AddNumberCol("Total Planta", nameof(AvanceMaterialResumenDto.KilosTotalPlanta), "N0", 78),
            UiHelpers.AddNumberCol("Mes Ant.", nameof(AvanceMaterialResumenDto.KilosMesAnterior), "N0", 75),
            UiHelpers.AddNumberCol("% Part.", nameof(AvanceMaterialResumenDto.ParticipacionPct), "N1", 52),
            UiHelpers.AddNumberCol("Var %", nameof(AvanceMaterialResumenDto.VariacionVsMesAntPct), "N1", 56)
        ]);
        _dgvAvanceMateriales.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && _dgvAvanceMateriales.Columns[e.ColumnIndex].DataPropertyName == nameof(AvanceMaterialResumenDto.VariacionVsMesAntPct))
            {
                UiHelpers.FormatVarianceCell(e);
            }
        };
        _chartAvanceMateriales.Dock = DockStyle.Fill;
        _chartAvanceMateriales.Margin = new Padding(0, 2, 0, 4);
        TableLayoutPanel avMatLayout = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        avMatLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        avMatLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
        avMatLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
        avMatLayout.Controls.Add(_chartAvanceMateriales, 0, 0);
        avMatLayout.Controls.Add(_dgvAvanceMateriales, 0, 1);
        pnlAvMat.Controls.Add(avMatLayout);
        pnlAvMat.Controls.Add(lblAvMatTitle);

        avanceTop.Controls.Add(pnlAvProv, 0, 0);
        avanceTop.Controls.Add(pnlAvMat, 1, 0);
        avanceSplit.Panel1.Controls.Add(avanceTop);

        TableLayoutPanel avanceBot = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 2, 0, 0) };
        avanceBot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54F));
        avanceBot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46F));

        Panel pnlAvVicky = new() { Dock = DockStyle.Fill, BackColor = AppTheme.CardSurface, Margin = new Padding(0, 0, 3, 0), Padding = new Padding(6) };
        AppTheme.StyleCorporateCard(pnlAvVicky, AppTheme.HeaderDark, null, AppTheme.CardBorder);
        Label lblAvVickyTitle = new() { Text = "Hoja 3: BOD. VICKY (Recepción Tipo 1 por Producto y Proveedor)", Font = AppTheme.FontSection, ForeColor = AppTheme.HeaderDark, Dock = DockStyle.Top, Height = 22 };
        _dgvAvanceVicky.Columns.AddRange(
        [
            UiHelpers.AddTextCol("Código", nameof(AvanceProductoProveedorDetalleDto.Codigo), 78),
            UiHelpers.AddTextCol("Producto", nameof(AvanceProductoProveedorDetalleDto.Producto), 140),
            UiHelpers.AddTextCol("Proveedor", nameof(AvanceProductoProveedorDetalleDto.Proveedor), 135),
            UiHelpers.AddNumberCol("Viajes", nameof(AvanceProductoProveedorDetalleDto.Viajes), "N0", 48),
            UiHelpers.AddNumberCol("Kilos", nameof(AvanceProductoProveedorDetalleDto.Kilos), "N0", 72),
            UiHelpers.AddNumberCol("%", nameof(AvanceProductoProveedorDetalleDto.ParticipacionPct), "N1", 46)
        ]);
        pnlAvVicky.Controls.Add(_dgvAvanceVicky);
        pnlAvVicky.Controls.Add(lblAvVickyTitle);

        Panel pnlAvGiaier = new() { Dock = DockStyle.Fill, BackColor = AppTheme.CardSurface, Margin = new Padding(3, 0, 0, 0), Padding = new Padding(6) };
        AppTheme.StyleCorporateCard(pnlAvGiaier, AppTheme.AccentAmber, null, AppTheme.CardBorder);
        Label lblAvGiaierTitle = new() { Text = "Hoja 4: PROCESADORA GIAIER SPA (Tipos 1 + 2 + 3)", Font = AppTheme.FontSection, ForeColor = AppTheme.AccentAmber, Dock = DockStyle.Top, Height = 22 };
        _dgvAvanceGiaier.Columns.AddRange(
        [
            UiHelpers.AddTextCol("Código", nameof(AvanceProductoProveedorDetalleDto.Codigo), 78),
            UiHelpers.AddTextCol("Producto", nameof(AvanceProductoProveedorDetalleDto.Producto), 135),
            UiHelpers.AddTextCol("Movimiento", nameof(AvanceProductoProveedorDetalleDto.TipoMovimiento), 92),
            UiHelpers.AddNumberCol("Viajes", nameof(AvanceProductoProveedorDetalleDto.Viajes), "N0", 48),
            UiHelpers.AddNumberCol("Kilos", nameof(AvanceProductoProveedorDetalleDto.Kilos), "N0", 72),
            UiHelpers.AddNumberCol("%", nameof(AvanceProductoProveedorDetalleDto.ParticipacionPct), "N1", 46)
        ]);
        pnlAvGiaier.Controls.Add(_dgvAvanceGiaier);
        pnlAvGiaier.Controls.Add(lblAvGiaierTitle);

        avanceBot.Controls.Add(pnlAvVicky, 0, 0);
        avanceBot.Controls.Add(pnlAvGiaier, 1, 0);
        avanceSplit.Panel2.Controls.Add(avanceBot);

        _tpAvance.Controls.Add(avanceSplit);
        _tpAvance.Controls.Add(pnlAvanceTopWrap);

        _reportTabs.TabPages.AddRange([_tpAvance, tpResumen, tpComp, tpSeg]);
        _reportTabs.SelectedIndex = 0;

        Controls.Add(_reportTabs);
        Controls.Add(statsBanner);
        Controls.Add(todayStrip);
        Controls.Add(kpis);
        Controls.Add(_emptyBanner);
        Controls.Add(filterCard);

        AttachQuickExportMenu(_dgvUltimos, "Últimos Movimientos", "UltimosMovimientos");
        AttachQuickExportMenu(_dgvMovimientos, "Movimientos Filtrados", "MovimientosFiltrados");
        AttachQuickExportMenu(_dgvSegmentacion, "Segmentación Dinámica", "Segmentacion");
        AttachQuickExportMenu(_dgvAvanceProveedores, "Avance Proveedores por Bloque", "AvanceProveedores");
        AttachQuickExportMenu(_dgvAvanceMateriales, "Avance Resumen Materiales", "ResumenMateriales");
        AttachQuickExportMenu(_dgvAvanceVicky, "Detalle Bodega Vicky", "BodegaVicky");
        AttachQuickExportMenu(_dgvAvanceGiaier, "Procesadora Giaier SpA", "GiaierSpa");

        RefreshPermissions();
    }

    private void AttachQuickExportMenu(DataGridView dgv, string title, string sheet)
    {
        ContextMenuStrip menu = new();
        menu.Items.Add("Exportar selección a Excel (.xlsx)", null, (_, _) =>
        {
            if (_auth.HasPermission(PermisoSistema.ExportarExcel))
            {
                UiHelpers.ExportDataGridViewToExcel(this, dgv, _app.ExcelExporter, title, sheet, onlySelected: true, NotifyStatus);
            }
        });
        menu.Items.Add("Exportar tabla completa a Excel (.xlsx)", null, (_, _) =>
        {
            if (_auth.HasPermission(PermisoSistema.ExportarExcel))
            {
                UiHelpers.ExportDataGridViewToExcel(this, dgv, _app.ExcelExporter, title, sheet, onlySelected: false, NotifyStatus);
            }
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Copiar valor de celda", null, (_, _) =>
        {
            string? val = dgv.CurrentCell?.Value?.ToString();
            if (!string.IsNullOrEmpty(val))
            {
                Clipboard.SetText(val);
            }
        });
        bool isPesajeGrid = ReferenceEquals(dgv, _dgvUltimos) || ReferenceEquals(dgv, _dgvMovimientos);
        UiHelpers.AttachTicketPdfHandlers(
            this,
            dgv,
            menu,
            _app,
            enableDoubleClick: isPesajeGrid,
            menuLabel: isPesajeGrid ? "Ver Ticket de Pesaje (PDF)..." : "Buscar Ticket por Folio (PDF)...");
        _menus.Add(menu);
        UiHelpers.AttachGridContextMenu(dgv, menu);
    }

    public override void OpenSelectedTicketPdf()
    {
        Pesaje? selected = _dgvMovimientos.Focused && _dgvMovimientos.CurrentRow?.DataBoundItem is Pesaje movP
            ? movP
            : _dgvUltimos.CurrentRow?.DataBoundItem as Pesaje
              ?? _dgvMovimientos.CurrentRow?.DataBoundItem as Pesaje;
        UiHelpers.OpenTicketPdfPreview(this, _app, selected, selected?.FolioDisplay, selected?.Planta ?? UiHelpers.GetSelectedNullablePlanta(_cmbPlanta));
    }

    public override void RefreshPermissions()
    {
        bool canRead = _auth.HasPermission(PermisoSistema.VerInformeResumen);
        bool canExport = _auth.HasPermission(PermisoSistema.ExportarExcel);
        _btnConsultar.Enabled = canRead;
        _btnTodoHistorial.Enabled = canRead;
        _btnLimpiarFiltros.Enabled = canRead;
        _btnVerTodosMovs.Enabled = canRead;
        _btnAvanceMesAnterior.Enabled = canRead;
        _btnAvanceAyer.Enabled = canRead;
        _btnExportar.Enabled = canExport;
        _btnExportarSeleccion.Enabled = canExport;
        _btnExportarAvance.Enabled = canExport;
        _btnExportarAvancePdf.Enabled = canExport && _app.HasPdfAvanceExporter;
        _btnAuditoriaAvance.Enabled = canRead;
        _btnHubInformes.Enabled = canRead;
        _btnHubProveedores.Enabled = _auth.HasPermission(PermisoSistema.VerAnalisisProveedores);
        _btnHubGrupos.Enabled = _auth.HasPermission(PermisoSistema.VerGrupoMaterial);
        _btnImportarAhora.Enabled = _auth.HasPermission(PermisoSistema.ImportarDatos);
    }

    public void FocusAvanceTab() => _reportTabs.SelectedTab = _tpAvance;

    private async Task SyncPlantaAndReloadAsync(bool fromAvance)
    {
        if (_suppressFilterEvents)
        {
            return;
        }

        _suppressFilterEvents = true;
        try
        {
            Planta? selected = UiHelpers.GetSelectedNullablePlanta(fromAvance ? _cmbAvancePlanta : _cmbPlanta);
            UiHelpers.SelectNullablePlanta(fromAvance ? _cmbPlanta : _cmbAvancePlanta, selected);
        }
        finally
        {
            _suppressFilterEvents = false;
        }

        await ActivateAsync();
    }

    private async Task ClearFiltersAsync()
    {
        _suppressFilterEvents = true;
        try
        {
            _cmbPlanta.SelectedIndex = 0;
            _cmbAvancePlanta.SelectedIndex = 0;
            _cmbTipo.SelectedIndex = 0;
            _cmbGrupo.SelectedIndex = 0;
            _cmbSegmento.SelectedIndex = 0;
            _txtProveedor.Clear();
            _txtProducto.Clear();
            _chkExcluirCeros.Checked = false;
            _chkSinTraslados.Checked = false;
            (DateOnly defDesde, DateOnly defHasta) = BusinessRules.ResolveDefaultAvanceRange(DateOnly.FromDateTime(DateTime.Today));
            _dtpDesde.Value = defDesde.ToDateTime(TimeOnly.MinValue);
            _dtpHasta.Value = defHasta.ToDateTime(TimeOnly.MinValue);
        }
        finally
        {
            _suppressFilterEvents = false;
        }

        await ActivateAsync();
    }

    public override async Task ActivateAsync(CancellationToken ct = default)
    {
        await UiHelpers.RunSafeAsync(this, async () =>
        {
            InformeResumenFilterDto filter = new(
                Planta: UiHelpers.GetSelectedNullablePlanta(_cmbPlanta),
                TipoPesaje: UiHelpers.GetSelectedNullableTipo(_cmbTipo),
                Desde: DateOnly.FromDateTime(_dtpDesde.Value),
                Hasta: DateOnly.FromDateTime(_dtpHasta.Value),
                GrupoNodeId: (_cmbGrupo.SelectedItem as GrupoOpt)?.NodeId,
                ProveedorFiltro: _txtProveedor.Text,
                ProductoFiltro: _txtProducto.Text,
                Segmentacion: (_cmbSegmento.SelectedItem as SegmentoOpt)?.Dimension ?? SegmentacionDimension.GrupoMaterial,
                ExcluirTotalesCero: _chkExcluirCeros.Checked,
                ExcluirTrasladosInternos: _chkSinTraslados.Checked);

            InformeResumenYAvanceBundleDto bundle = await _app.GetInformeResumenYAvanceAsync(filter, ct);
            if (_auth.HasPermission(PermisoSistema.VerGrupoMaterial))
            {
                ApplyGrupoNodes(bundle.MaterialNodes);
            }
            _lastDto = bundle.Resumen;
            _lastAvanceDto = bundle.Avance;
            _lastAuditDto = await _app.GetAvanceIntegrityAuditAsync(
                filter.Planta,
                filter.TipoPesaje ?? TipoPesaje.RecepcionCarga,
                _lastAvanceDto.FechaDesde,
                _lastAvanceDto.FechaHasta,
                ct);
            _emptyBanner.Visible = _lastDto.TotalViajes == 0 && _lastDto.UltimosFolios.Count == 0;

            EstadisticaAvanzadaDto st = _lastDto.Estadisticas;
            string sigYoY = st.VariacionAnualYoYPct >= 0 ? "+" : string.Empty;
            _lblKpiKilosVal.Text = string.Create(UiHelpers.EsCl, $"{_lastDto.TotalKilos:N0} Kg");
            _lblKpiKilosSub.Text = string.Create(UiHelpers.EsCl, $"{_lastDto.TotalViajes:N0} v. · Año Ant: {st.KilosMismoPeriodoAnioAnterior:N0} Kg ({sigYoY}{st.VariacionAnualYoYPct:N1}%)");
            _lblKpiKilosSub.ForeColor = st.VariacionAnualYoYPct >= 0 ? AppTheme.AccentEmerald : AppTheme.AccentAmber;
            Tip.SetToolTip(_lblKpiKilosSub, _lblKpiKilosSub.Text);

            _lblKpiProvTopVal.Text = string.Create(UiHelpers.EsCl, $"{st.TopProveedorKilos:N0} Kg");
            _lblKpiProvTopSub.Text = string.Create(UiHelpers.EsCl, $"{st.TopProveedorNombre} ({st.TopProveedorPct:N1}%)");
            Tip.SetToolTip(_lblKpiProvTopSub, _lblKpiProvTopSub.Text);

            _lblKpiMatTopVal.Text = string.Create(UiHelpers.EsCl, $"{st.TopMaterialKilos:N0} Kg");
            _lblKpiMatTopSub.Text = string.Create(UiHelpers.EsCl, $"{st.TopMaterialNombre} ({st.TopMaterialPct:N1}%)");
            Tip.SetToolTip(_lblKpiMatTopSub, _lblKpiMatTopSub.Text);

            string sigYtd = st.VariacionAnioYtdPct >= 0 ? "+" : string.Empty;
            _lblKpiAnioCompVal.Text = string.Create(UiHelpers.EsCl, $"{st.AnioComparativoActual}: {st.KilosAnioActualYtd:N0} Kg");
            _lblKpiAnioCompSub.Text = string.Create(UiHelpers.EsCl, $"{sigYtd}{st.VariacionAnioYtdPct:N1}% vs {st.AnioComparativoActual - 1} ({st.KilosAnioAnteriorYtd:N0} Kg)");
            _lblKpiAnioCompSub.ForeColor = st.VariacionAnioYtdPct >= 0 ? AppTheme.AccentEmerald : AppTheme.AccentAmber;
            Tip.SetToolTip(_lblKpiAnioCompSub, _lblKpiAnioCompSub.Text);

            UiHelpers.BindTodayKpiStrip(_lastDto.MovimientosHoy, _lblHoyRecVal, _lblHoyMovIntVal, _lblHoyDespVal, _lblHoyTotVal, Tip);

            _lblFichaStats.Text = string.Create(
                UiHelpers.EsCl,
                $"Estadísticas [{_lastDto.PeriodoActualLabel}]  |  {st.TotalToneladas:N1} Ton  ·  Prom: {_lastDto.PromedioKilosViaje:N0} Kg/v  ·  Mín/Máx: {st.PesoMinimoKg:N0}/{st.PesoMaximoKg:N0} Kg  ·  Ritmo: {st.PromedioDiarioKg:N0} Kg/día ({st.DiasOperativos}d)  ·  Mejor Mes: {st.MejorMesLabel}");

            _chartTendencia.SetComparisonData("Tendencia Comparativa de Kilos", _lastDto.Tendencia, "Período Actual", "Comparación Prev./YoY");
            _chartTopProv.SetBarData("Top Proveedores / Clientes", _lastDto.TopProveedores);
            _chartGrupos.SetDonutData("Participación por Grupo", _lastDto.PorGrupo);

            List<WeekComparisonDto> monthlyChartSeries = [.. _lastDto.PorMes
                .OrderBy(m => m.Anio)
                .ThenBy(m => m.Mes)
                .TakeLast(12)
                .Select(m => new WeekComparisonDto($"{m.Mes:D2}/{m.Anio % 100:D2}", m.KilosActual, m.KilosAnioAnterior))];
            _chartYoY.SetComparisonData("Evolución Mensual vs Mismo Mes Año Anterior", monthlyChartSeries, "Mes Actual", "Año Anterior (YoY)");

            _dgvPlantas.DataSource = null;
            _dgvPlantas.DataSource = _lastDto.PorPlanta;

            _dgvUltimos.DataSource = null;
            _dgvUltimos.DataSource = _lastDto.UltimosFolios;

            _dgvAnual.DataSource = null;
            _dgvAnual.DataSource = _lastDto.PorAnio;

            _dgvMensual.DataSource = null;
            _dgvMensual.DataSource = _lastDto.PorMes;

            _dgvSegmentacion.DataSource = null;
            _dgvSegmentacion.DataSource = _lastDto.Segmentacion;

            BindMovimientosGrid(_lastDto.MovimientosFiltrados);
            BindAvanceTab(_lastAvanceDto);

            NotifyStatus($"Informe Resumen: {_lastDto.TotalViajes:N0} viajes / {_lastDto.TotalKilos.ToString("N0", UiHelpers.EsCl)} Kg · Avance Recepción: {_lastAvanceDto?.TotalCorteActual.ToString("N0", UiHelpers.EsCl) ?? "0"} Kg.");
        }, NotifyStatus, "Calculando analítica e indicadores...");
    }

    private void ApplyGrupoNodes(IReadOnlyList<MaterialGroupNode> nodes)
    {
        _nodes = nodes;
        _productGroupMap = BusinessRules.BuildProductToRootGroupMap(_nodes);
        long? prev = (_cmbGrupo.SelectedItem as GrupoOpt)?.NodeId;

        _cmbGrupo.BeginUpdate();
        try
        {
            _cmbGrupo.Items.Clear();
            _cmbGrupo.Items.Add(new GrupoOpt(null, "Todos los Grupos"));
            foreach (MaterialGroupNode root in _nodes.Where(n => n.ParentId is null && n.TipoNodo == NodoGrupoTipo.CarpetaGrupo).OrderBy(n => n.Orden))
            {
                _cmbGrupo.Items.Add(new GrupoOpt(root.Id, root.Nombre));
            }

            int sel = 0;
            if (prev.HasValue)
            {
                for (int i = 0; i < _cmbGrupo.Items.Count; i++)
                {
                    if (_cmbGrupo.Items[i] is GrupoOpt go && go.NodeId == prev.Value)
                    {
                        sel = i;
                        break;
                    }
                }
            }

            _cmbGrupo.SelectedIndex = sel;
        }
        finally
        {
            _cmbGrupo.EndUpdate();
        }
    }

    private void ApplySegmentSelectionFilter()
    {
        if (_lastDto is null)
        {
            return;
        }

        List<SegmentacionItemDto> selectedSegs = [.. _dgvSegmentacion.SelectedRows
            .Cast<DataGridViewRow>()
            .Select(r => r.DataBoundItem as SegmentacionItemDto)
            .OfType<SegmentacionItemDto>()];

        if (selectedSegs.Count == 0)
        {
            BindMovimientosGrid(_lastDto.MovimientosFiltrados);
            return;
        }

        HashSet<string> keys = new(selectedSegs.Select(s => s.Clave), StringComparer.OrdinalIgnoreCase);
        SegmentacionDimension dim = (_cmbSegmento.SelectedItem as SegmentoOpt)?.Dimension ?? SegmentacionDimension.GrupoMaterial;

        List<Pesaje> filtered = [.. _lastDto.MovimientosFiltrados.Where(p => keys.Contains(ResolveSegmentKeyForPesaje(p, dim)))];
        BindMovimientosGrid(filtered, $"Segmento(s) seleccionados: {filtered.Count:N0} pesajes ({filtered.Sum(x => (long)x.PesoNeto).ToString("N0", UiHelpers.EsCl)} Kg)");
    }

    private string ResolveSegmentKeyForPesaje(Pesaje p, SegmentacionDimension dim) => dim switch
    {
        SegmentacionDimension.Planta => p.Planta.ToString(),
        SegmentacionDimension.TipoPesaje => p.TipoPesaje.ToString(),
        SegmentacionDimension.Proveedor or SegmentacionDimension.Cliente => string.IsNullOrWhiteSpace(Domain.ValueObjects.RutChileno.NormalizeBody(p.RutCliente))
            ? p.NomCliente.Trim().ToUpperInvariant()
            : Domain.ValueObjects.RutChileno.NormalizeBody(p.RutCliente),
        SegmentacionDimension.Producto => p.CodProducto.Trim().ToUpperInvariant(),
        SegmentacionDimension.Patente => string.IsNullOrWhiteSpace(Domain.ValueObjects.PatenteChilena.Normalize(p.Patente))
            ? "S/P"
            : Domain.ValueObjects.PatenteChilena.Normalize(p.Patente),
        SegmentacionDimension.Origen => string.IsNullOrWhiteSpace(p.Origen) ? "SIN ORIGEN" : p.Origen.Trim().ToUpperInvariant(),
        SegmentacionDimension.EstadoPesaje => ((int)p.Estado).ToString(System.Globalization.CultureInfo.InvariantCulture),
        SegmentacionDimension.Mes => $"{p.FechaIngreso.Year:D4}-{p.FechaIngreso.Month:D2}",
        SegmentacionDimension.Anio => p.FechaIngreso.Year.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => (_productGroupMap.TryGetValue(p.CodProducto.Trim().ToUpperInvariant(), out string? grp) && !string.IsNullOrWhiteSpace(grp)
            ? grp : p.GrupoMaterial).Trim().ToUpperInvariant()
    };

    private void BindMovimientosGrid(IReadOnlyList<Pesaje> items, string? customLabel = null)
    {
        _dgvMovimientos.DataSource = null;
        _dgvMovimientos.DataSource = items;
        _lblSegStatus.Text = customLabel ?? $"Movimientos Filtrados ({items.Count:N0} registros · Shift/Ctrl + clic para exportar selección)";
    }

    private void ExportarResumenDirecto()
    {
        if (_lastDto is null || (_lastDto.TotalViajes == 0 && _lastDto.MovimientosFiltrados.Count == 0))
        {
            MessageBox.Show(this, "No hay datos en el período actual para exportar.", "Sin Datos", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string? path = UiHelpers.PromptSaveExcelPath(this, $"InformeResumen_Cambiaso_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            string saved = _app.ExcelExporter.ExportInformeResumen(
                path,
                _lastDto.PeriodoActualLabel,
                [.. _lastDto.PorPlanta.Select(x => (x.NombrePlanta, x.Viajes, x.Kilos))],
                [.. _lastDto.PorGrupo.Select(x => (x.Grupo, x.Viajes, x.Kilos, x.Porcentaje))],
                [.. _lastDto.TopProveedores.Select(x => (string.Empty, x.Label, 0, x.Value, _lastDto.TotalKilos > 0 ? Math.Round(x.Value * 100.0 / _lastDto.TotalKilos, 1) : 0.0))],
                _lastDto.MovimientosFiltrados);

            NotifyStatus($"Resumen exportado en: {saved}");
            MessageBox.Show(this, $"Informe resumen generado correctamente:\n{saved}", "Exportación Exitosa", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Error al Exportar", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void BindAvanceTab(AvanceRecepcionScrapDto? dto)
    {
        if (dto is null)
        {
            _lblKpiAvanceVal.Text = "0 Kg";
            _lblKpiAvanceSub.Text = "Sin recepción Tipo 1 en el corte seleccionado";
            _lblKpiAvanceSub.ForeColor = AppTheme.TextSecondary;
            return;
        }

        string sigMesAnt = dto.VariacionVsMesAntPct >= 0 ? "+" : string.Empty;
        _lblKpiAvanceVal.Text = string.Create(UiHelpers.EsCl, $"{dto.TotalCorteActual:N0} Kg");
        _lblKpiAvanceSub.Text = string.Create(
            UiHelpers.EsCl,
            $"{dto.MesAnteriorLabel}: {dto.TotalMesAnterior:N0} ({sigMesAnt}{dto.VariacionVsMesAntPct:N1}%) · Giaier {dto.TotalGiaierKilos:N0} Kg");
        _lblKpiAvanceSub.ForeColor = dto.VariacionVsMesAntPct >= 0 ? AppTheme.AccentEmerald : AppTheme.AccentAmber;

        _lblAvanceSummary.Text = string.Create(
            UiHelpers.EsCl,
            $"{dto.PlantaLabel} [{dto.FechaDesde:dd/MM} al {dto.FechaHasta:dd/MM/yyyy}]  |  Recepción Corte: {dto.TotalCorteActual:N0} Kg  |  {dto.MesAnteriorLabel}: {dto.TotalMesAnterior:N0} Kg ({sigMesAnt}{dto.VariacionVsMesAntPct:N1}%)  |  Día Ant. ({dto.FechaDiaAnterior:dd-MM}): {dto.TotalDiaAnterior:N0} Kg  |  Giaier (1+2+3): {dto.TotalGiaierKilos:N0} Kg");

        if (_lastAuditDto is not null)
        {
            int obsCount = _lastAuditDto.Observaciones.Count;
            _btnAuditoriaAvance.Text = obsCount == 0
                ? $"Auditoría: OK ({_lastAuditDto.RegistrosValidosConfirmados:N0})"
                : $"Auditoría: {obsCount:N0} obs.";
        }

        _chartAvanceMateriales.SetBarData($"Compras por Material ({dto.TotalCorteActual:N0} Kg)", dto.GraficoMateriales);

        _dgvAvanceProveedores.DataSource = null;
        _dgvAvanceProveedores.DataSource = dto.ProveedoresPorBloque;

        _dgvAvanceMateriales.DataSource = null;
        _dgvAvanceMateriales.DataSource = dto.ResumenMateriales;

        _dgvAvanceVicky.DataSource = null;
        _dgvAvanceVicky.DataSource = dto.DetalleBodegaVicky;

        _dgvAvanceGiaier.DataSource = null;
        _dgvAvanceGiaier.DataSource = dto.DetalleGiaier;
    }

    private void ExportarAvanceReplica()
    {
        if (_lastAvanceDto is null)
        {
            MessageBox.Show(this, "Ejecute una consulta primero antes de exportar el Informe / Avance de Recepción.", "Sin Datos", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string defaultName = BusinessRules.ResolveOfficialAvanceFileName(_lastAvanceDto.FechaHasta, ".xlsx");

        string? path = UiHelpers.PromptSaveExcelPath(this, defaultName);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            byte[] chartPng = RenderAvanceMaterialChartPng(_lastAvanceDto);
            string saved = _app.ExportAvanceRecepcionScrap(path, _lastAvanceDto, chartPng);
            NotifyStatus($"Libro Excel (4 hojas) exportado: {saved}");
            MessageBox.Show(
                this,
                $"Informe oficial Avance de Recepción de Scrap (4 hojas con fórmulas, logo y gráfico) exportado en:\n{saved}",
                "Exportación Exitosa",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Error al Exportar Avance", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ExportarAvancePdf()
    {
        if (_lastAvanceDto is null)
        {
            MessageBox.Show(this, "Ejecute una consulta primero antes de exportar el Avance de Recepción en PDF.", "Sin Datos", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string defaultName = BusinessRules.ResolveOfficialAvanceFileName(_lastAvanceDto.FechaHasta, ".pdf");
        string? path = UiHelpers.PromptSavePdfPath(this, defaultName);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            string saved = _app.ExportAvanceRecepcionScrapPdf(path, _lastAvanceDto);
            NotifyStatus($"Informe PDF oficial exportado: {saved}");
            MessageBox.Show(
                this,
                $"Informe oficial Avance de Recepción de Scrap (PDF de distribución) generado en:\n{saved}",
                "Exportación PDF Exitosa",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Error al Exportar Avance PDF", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void VerAuditoriaDatosAvance()
    {
        if (_lastAuditDto is null)
        {
            MessageBox.Show(this, "Ejecute primero una consulta para revisar la auditoría documental del período.", "Auditoría de Datos", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        UiHelpers.ShowPesajeIntegrityAuditDialog(this, _lastAuditDto, _app);
    }

    private static byte[] RenderAvanceMaterialChartPng(AvanceRecepcionScrapDto dto)
    {
        const int width = 880;
        const int height = 360;
        using Bitmap bmp = new(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Color.White);

        using Pen borderPen = new(Color.FromArgb(203, 213, 225), 1f);
        g.DrawRectangle(borderPen, 0, 0, width - 1, height - 1);

        using Font titleFont = new("Segoe UI", 12.5f, FontStyle.Bold);
        using Font labelFont = new("Segoe UI", 8.5f, FontStyle.Regular);
        using Font valFont = new("Segoe UI", 8.5f, FontStyle.Bold);
        using SolidBrush navyBrush = new(AppTheme.HeaderDark);
        using SolidBrush textBrush = new(Color.FromArgb(30, 41, 59));
        using SolidBrush barCurBrush = new(Color.FromArgb(11, 60, 93));
        using SolidBrush barPrevBrush = new(Color.FromArgb(201, 164, 110));
        using Pen gridPen = new(Color.FromArgb(226, 232, 240), 1f);
        using StringFormat centerFmt = new() { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };

        g.DrawString(
            $"RESUMEN COMPRAS POR MATERIAL EN KILOS - {dto.FechaDesde:dd-MM-yyyy} AL {dto.FechaHasta:dd-MM-yyyy}",
            titleFont,
            navyBrush,
            new RectangleF(16, 12, width - 32, 26));

        // Leyenda superior derecha
        g.FillRectangle(barCurBrush, width - 270, 44, 14, 12);
        g.DrawString("Total Planta Corte", labelFont, textBrush, width - 252, 42);
        g.FillRectangle(barPrevBrush, width - 140, 44, 14, 12);
        g.DrawString(dto.MesAnteriorLabel, labelFont, textBrush, width - 122, 42);

        IReadOnlyList<AvanceMaterialResumenDto> items = dto.ResumenMateriales;
        if (items.Count == 0)
        {
            g.DrawString("Sin datos para graficar en el período.", labelFont, textBrush, 24, 90);
        }
        else
        {
            long maxVal = Math.Max(1L, items.Max(i => Math.Max(i.KilosTotalPlanta, i.KilosMesAnterior)));
            int plotLeft = 66;
            int plotRight = width - 24;
            int plotTop = 70;
            int plotBottom = height - 56;
            int plotH = plotBottom - plotTop;
            int plotW = plotRight - plotLeft;

            for (int tick = 0; tick <= 4; tick++)
            {
                int y = plotBottom - (int)(plotH * (tick / 4.0));
                g.DrawLine(gridPen, plotLeft, y, plotRight, y);
                long tickVal = (long)(maxVal * (tick / 4.0));
                g.DrawString($"{tickVal / 1000.0:N0}k", labelFont, textBrush, 8, y - 7);
            }

            int slotW = plotW / items.Count;
            int barW = Math.Clamp((slotW - 22) / 2, 16, 44);
            for (int i = 0; i < items.Count; i++)
            {
                AvanceMaterialResumenDto m = items[i];
                int cx = plotLeft + (i * slotW) + (slotW / 2);
                int hCur = (int)Math.Round(m.KilosTotalPlanta * (double)plotH / maxVal);
                int hPrev = (int)Math.Round(m.KilosMesAnterior * (double)plotH / maxVal);

                Rectangle rCur = new(cx - barW - 2, plotBottom - hCur, barW, Math.Max(1, hCur));
                Rectangle rPrev = new(cx + 2, plotBottom - hPrev, barW, Math.Max(1, hPrev));
                g.FillRectangle(barCurBrush, rCur);
                g.FillRectangle(barPrevBrush, rPrev);

                if (m.KilosTotalPlanta > 0)
                {
                    g.DrawString($"{m.KilosTotalPlanta:N0}", valFont, navyBrush, new RectangleF(cx - barW - 14, Math.Max(48, rCur.Top - 16), barW + 24, 16), centerFmt);
                }

                g.DrawString(m.Material, labelFont, textBrush, new RectangleF(cx - (slotW / 2f) + 2, plotBottom + 6, slotW - 4, 38), centerFmt);
            }
        }

        using MemoryStream ms = new();
        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        return ms.ToArray();
    }

    private void ExportarPersonalizado()
    {
        if (_lastDto is null || (_lastDto.TotalViajes == 0 && _lastDto.MovimientosFiltrados.Count == 0))
        {
            MessageBox.Show(this, "Ejecute primero una consulta con datos antes de exportar.", "Sin Datos", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        List<Pesaje> selectedPesajes = GetSelectedMovimientos();
        List<SegmentacionItemDto> selectedSegs = [.. _dgvSegmentacion.SelectedRows.Cast<DataGridViewRow>().Select(r => r.DataBoundItem as SegmentacionItemDto).OfType<SegmentacionItemDto>()];
        List<ComparativoMensualDto> selectedMonths = [.. _dgvMensual.SelectedRows.Cast<DataGridViewRow>().Select(r => r.DataBoundItem as ComparativoMensualDto).OfType<ComparativoMensualDto>()];
        List<ComparativoAnualDto> selectedYears = [.. _dgvAnual.SelectedRows.Cast<DataGridViewRow>().Select(r => r.DataBoundItem as ComparativoAnualDto).OfType<ComparativoAnualDto>()];
        int totalSelectedCount = selectedPesajes.Count + selectedSegs.Count + selectedMonths.Count + selectedYears.Count;

        string[] sections =
        [
            "KPIs y Ficha Estadística",
            "Resumen por Planta",
            "Comparativo Año a Año (YoY)",
            "Comparativo Mes a Mes (MoM)",
            "Segmentación Dinámica",
            "Detalle de Movimientos"
        ];

        using ExportacionPersonalizadaDialog dlg = new(
            "Cambiaso · Análisis Personalizado de Scrap",
            totalSelectedCount,
            sections,
            _chkExcluirCeros.Checked);

        if (dlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        string? path = UiHelpers.PromptSaveExcelPath(this, $"AnalisisPersonalizado_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            IReadOnlyList<string> inc = dlg.SeccionesSeleccionadas;
            bool onlySel = dlg.SoloSeleccionActual;
            bool exZero = dlg.ExcluirCeros;

            List<(string Indicador, string Valor, string Detalle)> kpis = [];
            if (inc.Contains("KPIs y Ficha Estadística"))
            {
                kpis.Add(("Volumen Período", $"{_lastDto.TotalKilos:N0} Kg ({_lastDto.Estadisticas.TotalToneladas:N2} Ton)", $"Var. período previo: {_lastDto.VariacionPorcentual:N1}%"));
                kpis.Add(("Variación Anual (YoY)", $"{_lastDto.Estadisticas.VariacionAnualYoYPct:N1}%", $"Año ant.: {_lastDto.Estadisticas.KilosMismoPeriodoAnioAnterior:N0} Kg"));
                kpis.Add(("Viajes / Promedio / Mediana", $"{_lastDto.TotalViajes:N0} viajes", $"Prom {_lastDto.PromedioKilosViaje:N0} Kg · Med {_lastDto.Estadisticas.MedianaKgViaje:N0} Kg"));
                kpis.Add(("Rango Pesajes y Desviación", $"Mín {_lastDto.Estadisticas.PesoMinimoKg:N0} / Máx {_lastDto.Estadisticas.PesoMaximoKg:N0} Kg", $"Desv.Est.: {_lastDto.Estadisticas.DesviacionEstandarKg:N0} Kg"));
                kpis.Add(("Mejor Mes y Año Histórico", _lastDto.Estadisticas.MejorMesLabel, $"{_lastDto.Estadisticas.MejorMesKilos:N0} Kg (Año top: {_lastDto.Estadisticas.MejorAnioLabel})"));
            }

            List<ExportTableSection> tableSections = [];
            if (inc.Contains("Resumen por Planta"))
            {
                IEnumerable<PlantaResumenItem> rows = exZero ? _lastDto.PorPlanta.Where(x => x.Kilos > 0) : _lastDto.PorPlanta;
                tableSections.Add(new ExportTableSection(
                    "Por Planta",
                    "Resumen por Planta",
                    ["Planta", "Viajes", "Kilos Netos", "% Participación"],
                    [.. rows.Select(x => new object?[] { x.NombrePlanta, x.Viajes, x.Kilos, x.Porcentaje })]));
            }

            if (inc.Contains("Comparativo Año a Año (YoY)"))
            {
                IEnumerable<ComparativoAnualDto> src = (onlySel && selectedYears.Count > 0) ? selectedYears : _lastDto.PorAnio;
                if (exZero) src = src.Where(x => x.Kilos > 0);
                tableSections.Add(new ExportTableSection(
                    "Comparativo YoY",
                    "Comparativo Año a Año",
                    ["Año", "Viajes", "Kilos", "Toneladas", "Año Anterior Kg", "Var YoY %", "% Histórico", "Prom Kg/Viaje", "Proveedores"],
                    [.. src.Select(x => new object?[] { x.Anio, x.Viajes, x.Kilos, x.Toneladas, x.KilosAnioAnterior, x.VariacionAnualPct, x.ParticipacionHistoricaPct, x.PromedioKgViaje, x.ProveedoresActivos })]));
            }

            if (inc.Contains("Comparativo Mes a Mes (MoM)"))
            {
                IEnumerable<ComparativoMensualDto> src = (onlySel && selectedMonths.Count > 0) ? selectedMonths : _lastDto.PorMes;
                if (exZero) src = src.Where(x => x.KilosActual > 0);
                tableSections.Add(new ExportTableSection(
                    "Comparativo MoM",
                    "Comparativo Mes a Mes (MoM y YoY)",
                    ["Mes", "Viajes", "Kilos Actual", "Mes Anterior", "Var MoM %", "Mismo Mes Año Ant.", "Var YoY %", "Prom Kg/Viaje"],
                    [.. src.Select(x => new object?[] { x.MesLabel, x.Viajes, x.KilosActual, x.KilosMesAnterior, x.VariacionMoMPct, x.KilosAnioAnterior, x.VariacionYoYPct, x.PromedioKgViaje })]));
            }

            if (inc.Contains("Segmentación Dinámica"))
            {
                IEnumerable<SegmentacionItemDto> src = (onlySel && selectedSegs.Count > 0) ? selectedSegs : _lastDto.Segmentacion;
                if (exZero) src = src.Where(x => x.KilosActual > 0);
                tableSections.Add(new ExportTableSection(
                    "Segmentación",
                    $"Segmentación por {_cmbSegmento.SelectedItem}",
                    ["Segmento", "Viajes", "Kilos Actual", "% Part.", "Prom Kg/V", "Período Ant.", "Var %", "Proveedores Únicos"],
                    [.. src.Select(x => new object?[] { x.Segmento, x.Viajes, x.KilosActual, x.ParticipacionPct, x.PromedioKgViaje, x.KilosPeriodoAnterior, x.VariacionPct, x.ProveedoresUnicos })]));
            }

            if (inc.Contains("Detalle de Movimientos"))
            {
                IEnumerable<Pesaje> src = (onlySel && selectedPesajes.Count > 0)
                    ? selectedPesajes
                    : (_dgvMovimientos.DataSource as IEnumerable<Pesaje> ?? _lastDto.MovimientosFiltrados);
                if (exZero) src = src.Where(p => p.PesoNeto > 0);
                tableSections.Add(new ExportTableSection(
                    "Detalle Movimientos",
                    onlySel ? "Movimientos Seleccionados" : "Movimientos Filtrados",
                    ["Folio", "Planta", "Fecha", "Patente", "RUT", "Proveedor", "Grupo", "Código", "Producto", "Origen", "Neto Kg"],
                    [.. src.Select(p => new object?[] { p.Folio, p.Planta.ToShortTitle(), p.FechaIngreso, p.Patente, p.RutCliente, p.NomCliente, p.GrupoMaterial, p.CodProducto, p.NomProducto, p.Origen, p.PesoNeto })]));
            }

            string saved = _app.ExcelExporter.ExportReportePersonalizado(
                path,
                new ReportePersonalizadoPayload(dlg.TituloPersonalizado, _lastDto.PeriodoActualLabel, kpis, tableSections));

            NotifyStatus($"Análisis personalizado exportado: {saved}");
            MessageBox.Show(this, $"Informe personalizado exportado correctamente:\n{saved}", "Exportación Exitosa", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Error al Exportar", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private List<Pesaje> GetSelectedMovimientos()
    {
        IEnumerable<Pesaje> fromSegExplorer = _dgvMovimientos.SelectedRows.Cast<DataGridViewRow>().Select(r => r.DataBoundItem as Pesaje).OfType<Pesaje>();
        IEnumerable<Pesaje> fromUltimos = _dgvUltimos.SelectedRows.Cast<DataGridViewRow>().Select(r => r.DataBoundItem as Pesaje).OfType<Pesaje>();
        return [.. fromSegExplorer.Concat(fromUltimos).DistinctBy(p => (p.Planta, p.Folio, p.HoraIngreso))];
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (ContextMenuStrip m in _menus)
            {
                m.Dispose();
            }
        }

        base.Dispose(disposing);
    }
}
