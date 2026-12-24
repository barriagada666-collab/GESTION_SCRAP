using System.Globalization;
using System.Text.RegularExpressions;
using GestionScrap.Application.DTOs;
using GestionScrap.Domain;
using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;
using GestionScrap.Domain.Interfaces;
using GestionScrap.Domain.ValueObjects;

namespace GestionScrap.Application.Services;

/// <summary>
/// Servicio principal de aplicación enfocado en Informe Resumen con analítica YoY/MoM y segmentación,
/// Grupos de Material Jerárquicos, Análisis de Proveedores, Importador trazable, Tickets PDF y Perfiles RBAC.
/// </summary>
public sealed partial class ScrapApplicationService(
    IScrapRepository repository,
    IAuthService authService,
    IFirebirdSyncService firebirdSync,
    IExcelExportService excelExport,
    IMdbMigrationService mdbMigration,
    IAppLogger? logger = null,
    IPdfTicketExportService? pdfTicketExporter = null,
    AppSettings? settings = null,
    IAppSettingsStore? settingsStore = null,
    IPdfAvanceExportService? pdfAvanceExporter = null)
{
    private readonly IScrapRepository _repository = repository;
    private readonly IAuthService _auth = authService;
    private readonly IFirebirdSyncService _firebird = firebirdSync;
    private readonly IExcelExportService _excel = excelExport;
    private readonly IMdbMigrationService _mdbMigration = mdbMigration;
    private readonly IAppLogger _logger = logger ?? NullAppLogger.Instance;
    private readonly IPdfTicketExportService? _pdfTicketExporter = pdfTicketExporter;
    private readonly IPdfAvanceExportService? _pdfAvanceExporter = pdfAvanceExporter;
    private readonly AppSettings? _settings = settings;
    private readonly IAppSettingsStore? _settingsStore = settingsStore;

    public TicketDisplayOptions GetTicketDisplayOptions() =>
        _settings?.TicketOptions?.Clone() ?? TicketDisplayOptions.CreateAllVisible();

    public void SaveTicketDisplayOptions(TicketDisplayOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (_settings is null)
        {
            return;
        }

        _settings.TicketOptions = options.Clone();
        _settingsStore?.Save(_settings);
    }

    private string Actor => _auth.CurrentUser?.NombreUsuario ?? "SISTEMA";

    public Task<InformeResumenDto> GetInformeResumenAsync(
        Planta? planta = null,
        TipoPesaje? tipoPesaje = null,
        DateOnly? desde = null,
        DateOnly? hasta = null,
        CancellationToken ct = default) =>
        GetInformeResumenAsync(new InformeResumenFilterDto(planta, tipoPesaje, desde, hasta), ct);

    public async Task<InformeResumenDto> GetInformeResumenAsync(
        InformeResumenFilterDto filter,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.VerInformeResumen);

        IReadOnlyList<Pesaje> rawPesajes = await _repository.GetPesajesAsync(filter.Planta, ct: ct).ConfigureAwait(false);
        IReadOnlyList<MaterialGroupNode> nodes = await _repository.GetMaterialNodesAsync(ct).ConfigureAwait(false);
        return BuildInformeResumenCore(rawPesajes, nodes, filter);
    }

    public async Task<MovimientosHoyKpiDto> GetMovimientosHoyKpiAsync(
        Planta? planta = null,
        DateOnly? fecha = null,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.VerInformeResumen);
        IReadOnlyList<Pesaje> rawPesajes = await _repository.GetPesajesAsync(planta, ct: ct).ConfigureAwait(false);
        return BusinessRules.ComputeMovimientosHoyKpi(rawPesajes, fecha ?? DateOnly.FromDateTime(DateTime.Today), planta);
    }

    /// <summary>
    /// Carga en una sola lectura SQLite el Informe Resumen Ejecutivo, el Avance de Recepción de Scrap
    /// y la jerarquía de nodos de material, evitando consultas e hidrataciones duplicadas en memoria.
    /// </summary>
    public async Task<InformeResumenYAvanceBundleDto> GetInformeResumenYAvanceAsync(
        InformeResumenFilterDto filter,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.VerInformeResumen);

        IReadOnlyList<Pesaje> rawPesajes = await _repository.GetPesajesAsync(filter.Planta, ct: ct).ConfigureAwait(false);
        IReadOnlyList<MaterialGroupNode> nodes = await _repository.GetMaterialNodesAsync(ct).ConfigureAwait(false);
        IReadOnlyList<Cliente> clientes = await _repository.GetClientesAsync(null, ct).ConfigureAwait(false);

        InformeResumenDto resumen = BuildInformeResumenCore(rawPesajes, nodes, filter);
        DateOnly effectiveHasta = filter.Hasta ?? resumen.UltimaFecha;
        DateOnly effectiveDesde = filter.Desde ?? new DateOnly(effectiveHasta.Year, effectiveHasta.Month, 1);
        AvanceRecepcionScrapDto avance = BusinessRules.BuildAvanceRecepcionScrap(
            effectiveDesde,
            effectiveHasta,
            filter.Planta,
            rawPesajes,
            clientes,
            filter.ExcluirTotalesCero);

        return new InformeResumenYAvanceBundleDto(resumen, avance, nodes);
    }

    private static InformeResumenDto BuildInformeResumenCore(
        IReadOnlyList<Pesaje> rawPesajes,
        IReadOnlyList<MaterialGroupNode> nodes,
        InformeResumenFilterDto filter)
    {
        Dictionary<string, string> groupMap = BusinessRules.BuildProductToRootGroupMap(nodes);

        HashSet<string>? allowedCodes = null;
        if (filter.GrupoNodeId.HasValue && filter.GrupoNodeId.Value > 0)
        {
            allowedCodes = CollectDescendantCodes(nodes, filter.GrupoNodeId.Value);
        }

        IEnumerable<Pesaje> scoped = rawPesajes.Where(p => p.Estado == EstadoPesaje.Confirmado);
        if (filter.TipoPesaje.HasValue)
        {
            scoped = scoped.Where(p => p.TipoPesaje == filter.TipoPesaje.Value);
        }

        if (filter.ExcluirTrasladosInternos)
        {
            scoped = scoped.Where(p => !p.EsTraslado);
        }

        if (filter.ExcluirTotalesCero)
        {
            scoped = scoped.Where(p => p.PesoNeto > 0);
        }

        if (allowedCodes is not null)
        {
            scoped = scoped.Where(p => allowedCodes.Contains(p.CodProducto.Trim().ToUpperInvariant()));
        }

        if (!string.IsNullOrWhiteSpace(filter.ProveedorFiltro))
        {
            string term = filter.ProveedorFiltro.Trim();
            scoped = scoped.Where(p =>
                p.NomCliente.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.RutCliente.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Patente.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(filter.ProductoFiltro))
        {
            string term = filter.ProductoFiltro.Trim();
            scoped = scoped.Where(p =>
                p.CodProducto.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.NomProducto.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(filter.OrigenFiltro))
        {
            string term = filter.OrigenFiltro.Trim();
            scoped = scoped.Where(p =>
                p.Origen.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Destino.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        List<Pesaje> allInScope = [.. scoped];

        DateOnly endDate = filter.Hasta ?? (allInScope.Count > 0 ? allInScope.Max(p => p.FechaIngreso) : DateOnly.FromDateTime(DateTime.Today));
        DateOnly startDate = filter.Desde ?? (allInScope.Count > 0 ? new DateOnly(endDate.Year, endDate.Month, 1) : endDate.AddMonths(-1));
        ValidateDateRange(startDate, endDate);

        int rangeDays = Math.Max(1, endDate.DayNumber - startDate.DayNumber + 1);
        DateOnly prevEnd = startDate.AddDays(-1);
        DateOnly prevStart = prevEnd.AddDays(-(rangeDays - 1));

        List<Pesaje> actuales = [.. allInScope.Where(p => p.FechaIngreso >= startDate && p.FechaIngreso <= endDate)];
        List<Pesaje> anteriores = [.. allInScope.Where(p => p.FechaIngreso >= prevStart && p.FechaIngreso <= prevEnd)];

        long totalKilos = actuales.Sum(p => (long)p.PesoNeto);
        int totalViajes = actuales.Count;
        double promViaje = totalViajes > 0 ? Math.Round((double)totalKilos / totalViajes, 1) : 0.0;
        long totalAnterior = anteriores.Sum(p => (long)p.PesoNeto);
        double variacion = BusinessRules.CalculatePercentDelta(totalKilos, totalAnterior);

        int provActivos = actuales
            .Select(p => RutChileno.NormalizeBody(p.RutCliente))
            .Where(r => !string.IsNullOrEmpty(r))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        int prodActivos = actuales
            .Select(p => p.CodProducto.Trim())
            .Where(c => !string.IsNullOrEmpty(c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        DateOnly ultimaFecha = actuales.Count > 0
            ? actuales.Max(p => p.FechaIngreso)
            : (allInScope.Count > 0 ? allInScope.Max(p => p.FechaIngreso) : endDate);
        List<Pesaje> ultimaJornada = [.. allInScope.Where(p => p.FechaIngreso == ultimaFecha)];

        List<PlantaResumenItem> porPlanta = [.. Enum.GetValues<Planta>()
            .Select(pl =>
            {
                List<Pesaje> rows = [.. actuales.Where(p => p.Planta == pl)];
                long k = rows.Sum(x => (long)x.PesoNeto);
                double pct = totalKilos > 0 ? Math.Round(k * 100.0 / totalKilos, 1) : 0.0;
                return new PlantaResumenItem(pl, pl.ToShortTitle(), rows.Count, k, pct);
            })
            .Where(x => (!filter.ExcluirTotalesCero && !filter.Planta.HasValue) || x.Kilos > 0 || (x.Viajes > 0 && !filter.ExcluirTotalesCero))];

        List<TipoPesajeResumenItem> porTipo = [.. Enum.GetValues<TipoPesaje>()
            .Select(tp =>
            {
                List<Pesaje> rows = [.. actuales.Where(p => p.TipoPesaje == tp)];
                long k = rows.Sum(x => (long)x.PesoNeto);
                double pct = totalKilos > 0 ? Math.Round(k * 100.0 / totalKilos, 1) : 0.0;
                return new TipoPesajeResumenItem(tp, tp.ToDisplayName(), rows.Count, k, pct);
            })
            .Where(x => !filter.ExcluirTotalesCero || x.Kilos > 0)
            .OrderByDescending(x => x.Kilos)];

        List<GrupoKilosItem> porGrupo = [.. actuales
            .GroupBy(p =>
            {
                string c = p.CodProducto.Trim().ToUpperInvariant();
                return groupMap.TryGetValue(c, out string? gName) ? gName : p.GrupoMaterial;
            })
            .Select(g =>
            {
                long k = g.Sum(x => (long)x.PesoNeto);
                double pct = totalKilos > 0 ? Math.Round(k * 100.0 / totalKilos, 1) : 0.0;
                return new GrupoKilosItem(g.Key, k, g.Count(), pct);
            })
            .Where(x => !filter.ExcluirTotalesCero || x.Kilos > 0)
            .OrderByDescending(x => x.Kilos)];

        List<BarChartItemDto> topProveedores = [.. actuales
            .GroupBy(p => p.NomCliente)
            .Select(g => new BarChartItemDto(g.Key, g.Sum(x => (long)x.PesoNeto)))
            .Where(x => !filter.ExcluirTotalesCero || x.Value > 0)
            .OrderByDescending(x => x.Value)
            .Take(8)];

        List<WeekComparisonDto> tendencia = BuildTendenciaComparativa(actuales, anteriores, allInScope, startDate, endDate, prevStart, prevEnd, rangeDays);

        List<Pesaje> ordenadosDesc = [.. actuales
            .OrderByDescending(p => p.FechaIngreso)
            .ThenByDescending(p => p.Folio)];

        List<Pesaje> ultimos = [.. ordenadosDesc.Take(40)];

        EstadisticaAvanzadaDto estadisticas = BusinessRules.ComputeEstadisticas(actuales, allInScope, startDate, endDate);
        IReadOnlyList<ComparativoMensualDto> porMes = BusinessRules.BuildComparativoMensual(allInScope, filter.ExcluirTotalesCero);
        IReadOnlyList<ComparativoAnualDto> porAnio = BusinessRules.BuildComparativoAnual(allInScope, filter.ExcluirTotalesCero);
        IReadOnlyList<SegmentacionItemDto> segmentacion = BusinessRules.BuildSegmentacion(
            filter.Segmentacion, actuales, anteriores, groupMap, filter.ExcluirTotalesCero);
        MovimientosHoyKpiDto movHoy = BusinessRules.ComputeMovimientosHoyKpi(
            rawPesajes, DateOnly.FromDateTime(DateTime.Today), filter.Planta);

        return new InformeResumenDto(
            $"{startDate:dd/MM/yyyy} al {endDate:dd/MM/yyyy}",
            $"{prevStart:dd/MM/yyyy} al {prevEnd:dd/MM/yyyy}",
            totalKilos,
            totalViajes,
            promViaje,
            totalAnterior,
            variacion,
            provActivos,
            prodActivos,
            ultimaFecha,
            ultimaJornada.Sum(p => (long)p.PesoNeto),
            ultimaJornada.Count,
            porPlanta,
            porTipo,
            porGrupo,
            tendencia,
            topProveedores,
            ultimos,
            estadisticas,
            porMes,
            porAnio,
            segmentacion,
            ordenadosDesc,
            movHoy);
    }

    private static List<WeekComparisonDto> BuildTendenciaComparativa(
        IReadOnlyList<Pesaje> actuales,
        IReadOnlyList<Pesaje> anteriores,
        IReadOnlyList<Pesaje> allInScope,
        DateOnly startDate,
        DateOnly endDate,
        DateOnly prevStart,
        DateOnly prevEnd,
        int rangeDays)
    {
        List<WeekComparisonDto> tendencia = [];
        if (rangeDays <= 62)
        {
            int buckets = Math.Min(4, Math.Max(1, rangeDays));
            for (int i = 0; i < buckets; i++)
            {
                int startOffset = (int)Math.Floor(i * rangeDays / (double)buckets);
                int endOffset = (int)Math.Floor((i + 1) * rangeDays / (double)buckets) - 1;
                endOffset = Math.Clamp(Math.Max(startOffset, endOffset), 0, rangeDays - 1);

                DateOnly sA = startDate.AddDays(startOffset);
                DateOnly eA = i == buckets - 1 ? endDate : startDate.AddDays(endOffset);
                DateOnly sP = prevStart.AddDays(startOffset);
                DateOnly eP = i == buckets - 1 ? prevEnd : prevStart.AddDays(endOffset);
                long kA = actuales.Where(p => p.FechaIngreso >= sA && p.FechaIngreso <= eA).Sum(p => (long)p.PesoNeto);
                long kP = anteriores.Where(p => p.FechaIngreso >= sP && p.FechaIngreso <= eP).Sum(p => (long)p.PesoNeto);
                tendencia.Add(new WeekComparisonDto(sA == eA ? $"{sA:dd/MM}" : $"{sA:dd/MM}-{eA:dd/MM}", kA, kP));
            }
            return tendencia;
        }

        // En rangos amplios (> 2 meses), muestra últimos 8 meses del rango comparando mismo mes año anterior (YoY)
        Dictionary<(int Year, int Month), long> byMonth = allInScope
            .GroupBy(p => (p.FechaIngreso.Year, p.FechaIngreso.Month))
            .ToDictionary(g => g.Key, g => g.Sum(x => (long)x.PesoNeto));

        List<(int Year, int Month)> monthsInRange = [.. actuales
            .GroupBy(p => (p.FechaIngreso.Year, p.FechaIngreso.Month))
            .Select(g => g.Key)
            .OrderBy(k => k.Year)
            .ThenBy(k => k.Month)
            .TakeLast(8)];

        foreach ((int y, int m) in monthsInRange)
        {
            long kA = byMonth.TryGetValue((y, m), out long cur) ? cur : 0L;
            long kPrevYear = byMonth.TryGetValue((y - 1, m), out long py) ? py : 0L;
            tendencia.Add(new WeekComparisonDto($"{m:D2}/{y % 100:D2}", kA, kPrevYear));
        }

        return tendencia;
    }

    public async Task<IReadOnlyList<MaterialGroupNode>> GetMaterialGroupTreeAsync(CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.VerGrupoMaterial);
        return await _repository.GetMaterialNodesAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Producto>> GetUnassignedProductsAsync(CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.VerGrupoMaterial);
        IReadOnlyList<MaterialGroupNode> nodes = await _repository.GetMaterialNodesAsync(ct).ConfigureAwait(false);
        IReadOnlyList<Producto> prods = await _repository.GetProductosAsync(ct).ConfigureAwait(false);

        HashSet<string> assigned = [.. nodes
            .Where(n => n.TipoNodo == NodoGrupoTipo.ProductoAsignado && !string.IsNullOrWhiteSpace(n.CodigoProducto))
            .Select(n => n.CodigoProducto.Trim().ToUpperInvariant())];

        return [.. prods.Where(p => !assigned.Contains(p.Codigo.Trim().ToUpperInvariant())).OrderBy(p => p.Codigo)];
    }

    public async Task<IReadOnlyList<Producto>> GetProductosAsync(CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.VerGrupoMaterial);
        return await _repository.GetProductosAsync(ct).ConfigureAwait(false);
    }

    public async Task<MaterialGroupNode> SaveMaterialNodeAsync(MaterialGroupNode node, CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.AdministrarGrupoMaterial);
        if (string.IsNullOrWhiteSpace(node.Nombre))
        {
            throw new ArgumentException("El nombre del nodo o grupo de material es obligatorio.");
        }

        return await _repository.SaveMaterialNodeAsync(node, Actor, ct).ConfigureAwait(false);
    }

    public async Task MoveMaterialNodeAsync(long nodeId, long? newParentId, int newOrden = 999, CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.AdministrarGrupoMaterial);
        if (nodeId == newParentId)
        {
            throw new InvalidOperationException("Un nodo no puede moverse dentro de sí mismo.");
        }

        if (newParentId.HasValue)
        {
            IReadOnlyList<MaterialGroupNode> all = await _repository.GetMaterialNodesAsync(ct).ConfigureAwait(false);
            Dictionary<long, MaterialGroupNode> byId = all.ToDictionary(n => n.Id);
            HashSet<long> visited = [];
            long? cursor = newParentId;
            while (cursor.HasValue && visited.Add(cursor.Value) && byId.TryGetValue(cursor.Value, out MaterialGroupNode? p))
            {
                if (p.Id == nodeId)
                {
                    throw new InvalidOperationException("No es válido mover un grupo padre dentro de uno de sus propios hijos.");
                }

                cursor = p.ParentId;
            }
        }

        await _repository.MoveMaterialNodeAsync(nodeId, newParentId, newOrden, Actor, ct).ConfigureAwait(false);
    }

    public async Task ReorderMaterialNodeAsync(long nodeId, bool moveUp, CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.AdministrarGrupoMaterial);
        await _repository.SwapMaterialNodeOrderAsync(nodeId, moveUp, Actor, ct).ConfigureAwait(false);
    }

    public async Task DeleteMaterialNodeAsync(long nodeId, bool deleteSubtree, CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.AdministrarGrupoMaterial);
        await _repository.DeleteMaterialNodeAsync(nodeId, deleteSubtree, Actor, ct).ConfigureAwait(false);
    }

    public async Task<GrupoMaterialReportResultDto> GetGrupoMaterialReportAsync(
        Planta? planta,
        DateOnly desde,
        DateOnly hasta,
        bool soloRecepciones = false,
        long? selectedNodeId = null,
        bool excluirTotalesCero = false,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.VerGrupoMaterial);
        ValidateDateRange(desde, hasta);

        IReadOnlyList<Pesaje> rawPesajes = await _repository.GetPesajesAsync(planta, desde, hasta, ct).ConfigureAwait(false);
        List<Pesaje> pesajes = [.. rawPesajes.Where(p => p.Estado == EstadoPesaje.Confirmado)];
        if (soloRecepciones)
        {
            pesajes = [.. pesajes.Where(p => p.TipoPesaje == TipoPesaje.RecepcionCarga)];
        }

        IReadOnlyList<MaterialGroupNode> nodes = await _repository.GetMaterialNodesAsync(ct).ConfigureAwait(false);
        IReadOnlyList<Producto> prods = await _repository.GetProductosAsync(ct).ConfigureAwait(false);

        string label = $"{(planta?.ToShortTitle() ?? "Todas las Plantas")} · {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy}";
        return BusinessRules.BuildMaterialTreeReport(label, nodes, pesajes, prods, selectedNodeId, excluirTotalesCero);
    }

    public async Task<AnalisisProveedoresResultDto> GetAnalisisProveedoresAsync(
        Planta? planta,
        DateOnly desde,
        DateOnly hasta,
        TipoPesaje? tipoPesaje = TipoPesaje.RecepcionCarga,
        long? filterGroupNodeId = null,
        string? searchTerm = null,
        bool excluirTotalesCero = false,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.VerAnalisisProveedores);
        ValidateDateRange(desde, hasta);

        int days = Math.Max(1, hasta.DayNumber - desde.DayNumber + 1);
        DateOnly prevHasta = desde.AddDays(-1);
        DateOnly prevDesde = prevHasta.AddDays(-(days - 1));

        IReadOnlyList<Pesaje> allWindow = await _repository.GetPesajesAsync(planta, prevDesde, hasta, ct).ConfigureAwait(false);
        IReadOnlyList<Cliente> clientes = await _repository.GetClientesAsync(planta, ct).ConfigureAwait(false);
        IReadOnlyList<MaterialGroupNode> nodes = await _repository.GetMaterialNodesAsync(ct).ConfigureAwait(false);
        Dictionary<string, string> prodToRoot = BusinessRules.BuildProductToRootGroupMap(nodes);

        HashSet<string>? allowedCodes = null;
        if (filterGroupNodeId.HasValue && filterGroupNodeId.Value > 0)
        {
            allowedCodes = CollectDescendantCodes(nodes, filterGroupNodeId.Value);
        }

        IEnumerable<Pesaje> filteredAll = allWindow.Where(p => p.Estado == EstadoPesaje.Confirmado);
        if (tipoPesaje.HasValue)
        {
            filteredAll = filteredAll.Where(p => p.TipoPesaje == tipoPesaje.Value);
        }

        if (allowedCodes is not null)
        {
            filteredAll = filteredAll.Where(p => allowedCodes.Contains(p.CodProducto.Trim().ToUpperInvariant()));
        }

        List<Pesaje> allList = [.. filteredAll];
        List<Pesaje> actuales = [.. allList.Where(p => p.FechaIngreso >= desde && p.FechaIngreso <= hasta)];
        List<Pesaje> anteriores = [.. allList.Where(p => p.FechaIngreso >= prevDesde && p.FechaIngreso <= prevHasta)];

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            string term = searchTerm.Trim();
            actuales = [.. actuales.Where(p =>
                p.NomCliente.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.RutCliente.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Patente.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.NomProducto.Contains(term, StringComparison.OrdinalIgnoreCase))];
        }

        string label = $"{(planta?.ToShortTitle() ?? "Todas las Plantas")} · {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy}";
        return BusinessRules.BuildAnalisisProveedores(label, hasta, actuales, anteriores, clientes, prodToRoot, excluirTotalesCero);
    }

    public async Task<ProveedorDetalleResultDto> GetProveedorDetalleAsync(
        ProveedorRankingRowDto proveedor,
        Planta? planta,
        DateOnly desde,
        DateOnly hasta,
        TipoPesaje? tipoPesaje = TipoPesaje.RecepcionCarga,
        bool excluirTotalesCero = false,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.VerAnalisisProveedores);
        ValidateDateRange(desde, hasta);

        IReadOnlyList<Pesaje> pesajes = await _repository.GetPesajesAsync(planta, desde, hasta, ct).ConfigureAwait(false);
        IReadOnlyList<MaterialGroupNode> nodes = await _repository.GetMaterialNodesAsync(ct).ConfigureAwait(false);
        Dictionary<string, string> prodToRoot = BusinessRules.BuildProductToRootGroupMap(nodes);

        List<Pesaje> entregas = [.. pesajes.Where(p =>
            p.Estado == EstadoPesaje.Confirmado &&
            (!tipoPesaje.HasValue || p.TipoPesaje == tipoPesaje.Value) &&
            (RutChileno.Matches(p.RutCliente, proveedor.Rut) ||
             string.Equals(p.NomCliente.Trim(), proveedor.Nombre.Trim(), StringComparison.OrdinalIgnoreCase)))];

        return BusinessRules.BuildProveedorDetalle(proveedor, entregas, prodToRoot, excluirTotalesCero);
    }

    /// <summary>
    /// Obtiene el análisis completo "Avance de Recepción de Scrap" (Proveedores por bloque, Resumen por Material,
    /// Bodega Vicky y Procesadora Giaier SpA) listo para visualización e exportación fiel 4 hojas a Excel.
    /// </summary>
    public async Task<AvanceRecepcionScrapDto> GetAvanceRecepcionScrapAsync(
        DateOnly desde,
        DateOnly hasta,
        Planta? plantaFilter = Planta.Placilla,
        bool excluirTotalesCero = false,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.VerInformeResumen);
        ValidateDateRange(desde, hasta);

        DateOnly yoyStart = new DateOnly(desde.Year, desde.Month, 1).AddMonths(-1).AddYears(-1);
        IReadOnlyList<Pesaje> pesajes = await _repository.GetPesajesAsync(plantaFilter, yoyStart, hasta, ct).ConfigureAwait(false);
        IReadOnlyList<Cliente> clientes = await _repository.GetClientesAsync(null, ct).ConfigureAwait(false);

        return BusinessRules.BuildAvanceRecepcionScrap(desde, hasta, plantaFilter, pesajes, clientes, excluirTotalesCero);
    }

    /// <summary>
    /// Convierte el DTO de Informe/Avance de Recepción de Scrap en el payload de exportación Excel y genera el archivo .xlsx.
    /// </summary>
    public string ExportAvanceRecepcionScrap(string filePath, AvanceRecepcionScrapDto dto, byte[]? resumenChartPng = null)
    {
        _auth.EnsurePermission(PermisoSistema.ExportarExcel);
        AvanceRecepcionExportPayload payload = BuildAvanceExportPayload(dto, resumenChartPng);
        string exported = _excel.ExportAvanceRecepcionScrap(filePath, payload);
        _logger.Log(DiagnosticLogLevel.Info, "Export", $"Avance/Informe Recepción de Scrap exportado a {exported} por {Actor}.");
        return exported;
    }

    /// <summary>
    /// Construye la carga útil de dominio para la réplica Excel de 4 hojas del Informe/Avance de Recepción de Scrap.
    /// </summary>
    public static AvanceRecepcionExportPayload BuildAvanceExportPayload(AvanceRecepcionScrapDto dto, byte[]? resumenChartPng = null)
    {
        ArgumentNullException.ThrowIfNull(dto);

        List<AvanceProveedorFilaPayload> provRows = [.. dto.ProveedoresPorBloque.Select(p =>
            new AvanceProveedorFilaPayload(
                p.Bloque,
                p.Ciudad,
                p.Proveedor,
                p.KilosMismoMesAnioAnt,
                p.KilosMesAnterior,
                p.KilosDiaAnterior,
                p.KilosAcumuladoCorte))];

        List<AvanceMaterialResumenPayload> matRows = [.. dto.ResumenMateriales.Select(m =>
            new AvanceMaterialResumenPayload(
                m.Material,
                m.KilosBodegaVicky,
                m.KilosTotalPlanta,
                m.KilosMesAnterior))];

        List<AvanceDetalleProductoPayload> vickyRows = [.. dto.DetalleBodegaVicky.Select(v =>
            new AvanceDetalleProductoPayload(
                v.Codigo,
                v.Producto,
                v.Proveedor,
                v.TipoMovimiento,
                v.Viajes,
                v.Kilos))];

        List<AvanceDetalleProductoPayload> giaierRows = [.. dto.DetalleGiaier.Select(g =>
            new AvanceDetalleProductoPayload(
                g.Codigo,
                g.Producto,
                g.Proveedor,
                g.TipoMovimiento,
                g.Viajes,
                g.Kilos))];

        return new AvanceRecepcionExportPayload(
            dto.FechaDesde,
            dto.FechaHasta,
            dto.PlantaLabel,
            dto.MesAnioAntLabel,
            dto.MesAnteriorLabel,
            dto.FechaDiaAnterior,
            provRows,
            matRows,
            vickyRows,
            giaierRows,
            dto.TotalMesAnterior,
            dto.TotalDiaAnterior,
            dto.TotalCorteActual,
            dto.TotalGiaierKilos,
            resumenChartPng);
    }

    private static HashSet<string> CollectDescendantCodes(IReadOnlyList<MaterialGroupNode> nodes, long rootId)
    {
        HashSet<string> codes = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<long, MaterialGroupNode> byId = nodes.ToDictionary(n => n.Id);
        Dictionary<long, List<MaterialGroupNode>> byParent = nodes
            .GroupBy(n => n.ParentId ?? 0L)
            .ToDictionary(g => g.Key, g => g.ToList());
        HashSet<long> visited = [];

        void Walk(long id)
        {
            if (!visited.Add(id) || !byId.TryGetValue(id, out MaterialGroupNode? n))
            {
                return;
            }

            if (n.TipoNodo == NodoGrupoTipo.ProductoAsignado && !string.IsNullOrWhiteSpace(n.CodigoProducto))
            {
                codes.Add(n.CodigoProducto.Trim().ToUpperInvariant());
            }

            if (byParent.TryGetValue(id, out List<MaterialGroupNode>? kids))
            {
                foreach (MaterialGroupNode k in kids)
                {
                    Walk(k.Id);
                }
            }
        }

        Walk(rootId);
        return codes;
    }

    public async Task<(bool Success, int PingMs, int TablesCount, long PesajesCount, string DateBounds, string Message)> TestFirebirdConnectionAsync(
        FirebirdPlantaEndpoint endpoint,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.ImportarDatos);
        return await _firebird.TestConnectionAsync(endpoint, ct).ConfigureAwait(false);
    }

    public async Task<FirebirdExtractPackage> QueryFirebirdPackageAsync(
        FirebirdPlantaEndpoint endpoint,
        DateOnly? desde,
        DateOnly? hasta,
        bool allowFallbackDemo,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.ImportarDatos);
        if (desde.HasValue && hasta.HasValue)
        {
            ValidateDateRange(desde.Value, hasta.Value);
        }

        return await _firebird.QueryRemotePackageAsync(endpoint, desde, hasta, allowFallbackDemo, ct).ConfigureAwait(false);
    }

    public Task<(int ImportedPesajes, int Duplicates, int ClientesUpserted, int ProductosUpserted)> ImportFirebirdPackageAsync(
        Planta planta,
        FirebirdExtractPackage package,
        CancellationToken ct = default) =>
        ImportFirebirdPackageAsync(planta, package, null, "Todo el historial", false, ct);

    public async Task<(int ImportedPesajes, int Duplicates, int ClientesUpserted, int ProductosUpserted)> ImportFirebirdPackageAsync(
        Planta planta,
        FirebirdExtractPackage package,
        FirebirdPlantaEndpoint? sourceEndpoint,
        string rangoFiltro,
        bool excluirCeroKg,
        CancellationToken ct = default)
    {
        ImportExecutionResultDto r = await ImportFirebirdPackageCoreAsync(
            planta, package, sourceEndpoint, rangoFiltro, excluirCeroKg, SqliteCleanScope.Ninguno, false, null, ct).ConfigureAwait(false);
        return (r.ImportedPesajes, r.DuplicatesSkipped, r.ClientesSynced, r.ProductosSynced);
    }

    public async Task<FirebirdDiffPreviewDto> AnalyzeFirebirdDiffAsync(
        FirebirdPlantaEndpoint endpoint,
        DateOnly? desde,
        DateOnly? hasta,
        bool allowFallbackDemo,
        bool excluirCeroKg,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.ImportarDatos);
        if (desde.HasValue && hasta.HasValue)
        {
            ValidateDateRange(desde.Value, hasta.Value);
        }

        FirebirdExtractPackage package = await _firebird.QueryRemotePackageAsync(endpoint, desde, hasta, allowFallbackDemo, ct).ConfigureAwait(false);
        return await AnalyzeFirebirdPackageDiffAsync(package, endpoint, desde, hasta, excluirCeroKg, ct).ConfigureAwait(false);
    }

    public async Task<FirebirdDiffPreviewDto> AnalyzeFirebirdPackageDiffAsync(
        FirebirdExtractPackage package,
        FirebirdPlantaEndpoint endpoint,
        DateOnly? desde,
        DateOnly? hasta,
        bool excluirCeroKg,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.ImportarDatos);
        IReadOnlyList<MaterialGroupNode> nodes = await _repository.GetMaterialNodesAsync(ct).ConfigureAwait(false);
        Dictionary<string, string> groups = BusinessRules.BuildProductToRootGroupMap(nodes);

        IEnumerable<FirebirdRemotePesaje> filteredRaw = FilterFirebirdPesajes(package.Pesajes, excluirCeroKg);
        List<Pesaje> mapped = [];
        Dictionary<(Planta, long, TimeOnly), string> rawTipos = [];

        foreach (FirebirdRemotePesaje raw in filteredRaw)
        {
            Pesaje p = BusinessRules.MapRemoteToPesaje(raw, endpoint.Planta, groups);
            mapped.Add(p);
            rawTipos.TryAdd(BusinessRules.BuildPesajeImportKey(p), raw.TipoPesajeRaw);
        }

        string origen = $"{endpoint.ServidorIp}:{endpoint.Puerto} · {endpoint.RutaArchivo} ({endpoint.Planta.ToShortTitle()})";
        ImportDiffAnalysisDto analysis = await BuildImportDiffAnalysisAsync(
            mapped,
            package.Clientes,
            package.Productos,
            [endpoint.Planta],
            desde,
            hasta,
            origen,
            [package.StatusMessage],
            rawTipos,
            ct).ConfigureAwait(false);

        return new FirebirdDiffPreviewDto(package, analysis);
    }

    public Task<ImportExecutionResultDto> ImportFirebirdWithOptionsAsync(
        Planta planta,
        FirebirdExtractPackage? preExtractedPackage,
        FirebirdPlantaEndpoint endpoint,
        DateOnly? desde,
        DateOnly? hasta,
        bool allowFallbackDemo,
        bool excluirCeroKg,
        SqliteCleanScope cleanScope,
        bool updateDifferences,
        string? cleanConfirmationPhrase = null,
        CancellationToken ct = default) =>
        ImportFirebirdWithOptionsCoreAsync(
            planta, preExtractedPackage, endpoint, desde, hasta, allowFallbackDemo,
            excluirCeroKg, cleanScope, updateDifferences, cleanConfirmationPhrase, ct);

    private async Task<ImportExecutionResultDto> ImportFirebirdWithOptionsCoreAsync(
        Planta planta,
        FirebirdExtractPackage? preExtractedPackage,
        FirebirdPlantaEndpoint endpoint,
        DateOnly? desde,
        DateOnly? hasta,
        bool allowFallbackDemo,
        bool excluirCeroKg,
        SqliteCleanScope cleanScope,
        bool updateDifferences,
        string? cleanConfirmationPhrase,
        CancellationToken ct)
    {
        _auth.EnsurePermission(PermisoSistema.ImportarDatos);
        if (cleanScope != SqliteCleanScope.Ninguno)
        {
            _auth.EnsurePermission(PermisoSistema.MantenimientoBaseDatos);
            ValidateCleanConfirmation(cleanConfirmationPhrase);
        }

        if (desde.HasValue && hasta.HasValue)
        {
            ValidateDateRange(desde.Value, hasta.Value);
        }

        // Extraer y validar origen ANTES de limpiar SQLite para no dejar la BD vacía si falla la red
        FirebirdExtractPackage package = preExtractedPackage
            ?? await _firebird.QueryRemotePackageAsync(endpoint, desde, hasta, allowFallbackDemo, ct).ConfigureAwait(false);

        string rango = desde.HasValue && hasta.HasValue ? $"{desde.Value:dd/MM/yyyy} - {hasta.Value:dd/MM/yyyy}" : "Todo el historial";
        return await ImportFirebirdPackageCoreAsync(
            planta, package, endpoint, rango, excluirCeroKg, cleanScope, updateDifferences, cleanConfirmationPhrase, ct).ConfigureAwait(false);
    }

    private async Task<ImportExecutionResultDto> ImportFirebirdPackageCoreAsync(
        Planta planta,
        FirebirdExtractPackage package,
        FirebirdPlantaEndpoint? sourceEndpoint,
        string rangoFiltro,
        bool excluirCeroKg,
        SqliteCleanScope cleanScope,
        bool updateDifferences,
        string? cleanConfirmationPhrase,
        CancellationToken ct)
    {
        _auth.EnsurePermission(PermisoSistema.ImportarDatos);

        SqliteCleanResult? cleanRes = null;
        if (cleanScope != SqliteCleanScope.Ninguno)
        {
            _auth.EnsurePermission(PermisoSistema.MantenimientoBaseDatos);
            ValidateCleanConfirmation(cleanConfirmationPhrase);
            cleanRes = await _repository.CleanDatabaseAsync(cleanScope, planta, Actor, ct).ConfigureAwait(false);
        }

        if (package.Clientes.Count > 0)
        {
            await _repository.UpsertClientesAsync(package.Clientes, Actor, ct).ConfigureAwait(false);
        }

        if (package.Productos.Count > 0)
        {
            await _repository.UpsertProductosAsync(package.Productos, Actor, ct).ConfigureAwait(false);
        }

        IReadOnlyList<MaterialGroupNode> nodes = await _repository.GetMaterialNodesAsync(ct).ConfigureAwait(false);
        Dictionary<string, string> groups = BusinessRules.BuildProductToRootGroupMap(nodes);

        IEnumerable<FirebirdRemotePesaje> rawList = FilterFirebirdPesajes(package.Pesajes, excluirCeroKg);
        List<Pesaje> mapped = [.. rawList.Select(r => BusinessRules.MapRemoteToPesaje(r, planta, groups))];

        bool effectiveUpdate = updateDifferences && cleanScope == SqliteCleanScope.Ninguno;
        (int imported, int updated, int duplicates) = await _repository.ImportPesajesWithModeAsync(mapped, effectiveUpdate, Actor, ct).ConfigureAwait(false);

        long kilosTotal = mapped.Sum(p => (long)p.PesoNeto);
        string origenStr = sourceEndpoint is not null
            ? $"{sourceEndpoint.ServidorIp}:{sourceEndpoint.Puerto} · {sourceEndpoint.RutaArchivo}"
            : $"Firebird ({planta.ToShortTitle()})";

        string modeTag = cleanRes is not null
            ? $"[DESDE CERO: {cleanRes.Scope.ToDisplayName()}] "
            : effectiveUpdate ? "[INCREMENTAL + ACT. DIFERENCIAS] " : "[INCREMENTAL] ";

        await _repository.AddImportHistoryAsync(new ImportacionHistorial
        {
            Usuario = Actor,
            TipoOrigen = package.UsedSimulatedFallback ? "Firebird (Demo Local)" : "Firebird TCP",
            OrigenDetalle = origenStr,
            PlantaDestino = planta.ToShortTitle(),
            DestinoDetalle = _repository.DatabasePath,
            RangoFiltro = rangoFiltro,
            LeidosOrigen = package.Pesajes.Count,
            ImportadosNuevos = imported,
            DuplicadosOmitidos = duplicates,
            ClientesSincronizados = package.Clientes.Count,
            ProductosSincronizados = package.Productos.Count,
            KilosImportados = kilosTotal,
            Estado = (imported + updated) > 0 ? "COMPLETADA" : "SIN NOVEDADES",
            Observacion = $"{modeTag}Act={updated} | {package.StatusMessage}"
        }, ct).ConfigureAwait(false);

        string summary = BuildExecutionSummaryText(
            origenStr, $"SQLite [{planta.ToShortTitle()}]",
            imported, updated, duplicates, package.Clientes.Count, package.Productos.Count, cleanRes);

        return new ImportExecutionResultDto(imported, updated, duplicates, package.Clientes.Count, package.Productos.Count, kilosTotal, cleanRes, summary);
    }

    public async Task<(FirebirdExtractPackage Package, int ImportedPesajes, int Duplicates, int ClientesUpserted, int ProductosUpserted)>
        ImportDirectFromFirebirdAsync(
            FirebirdPlantaEndpoint endpoint,
            DateOnly? desde,
            DateOnly? hasta,
            bool allowFallbackDemo,
            bool excluirCeroKg,
            CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.ImportarDatos);
        if (desde.HasValue && hasta.HasValue)
        {
            ValidateDateRange(desde.Value, hasta.Value);
        }

        FirebirdExtractPackage package = await _firebird.QueryRemotePackageAsync(endpoint, desde, hasta, allowFallbackDemo, ct).ConfigureAwait(false);
        string rango = desde.HasValue && hasta.HasValue ? $"{desde.Value:dd/MM/yyyy} - {hasta.Value:dd/MM/yyyy}" : "Todo el historial";
        ImportExecutionResultDto res = await ImportFirebirdPackageCoreAsync(
            endpoint.Planta, package, endpoint, rango, excluirCeroKg, SqliteCleanScope.Ninguno, false, null, ct).ConfigureAwait(false);
        return (package, res.ImportedPesajes, res.DuplicatesSkipped, res.ClientesSynced, res.ProductosSynced);
    }

    public async Task<AccessDiffPreviewDto> AnalyzeAccessMdbDiffAsync(
        string mdbPath,
        bool excluirCeroKg,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.ImportarDatos);
        MdbExtractPackage pkg = await _mdbMigration.ExtractMdbPackageAsync(mdbPath, ct).ConfigureAwait(false);
        return await AnalyzeAccessPackageDiffAsync(pkg, mdbPath, excluirCeroKg, ct).ConfigureAwait(false);
    }

    public async Task<AccessDiffPreviewDto> AnalyzeAccessPackageDiffAsync(
        MdbExtractPackage pkg,
        string mdbPath,
        bool excluirCeroKg,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.ImportarDatos);
        List<Pesaje> filtered = FilterDomainPesajes(pkg.Pesajes, excluirCeroKg);
        Planta[] scopedPlants = filtered.Count > 0
            ? [.. filtered.Select(p => p.Planta).Distinct()]
            : [Planta.Placilla, Planta.Santiago, Planta.Talcahuano];

        ImportDiffAnalysisDto analysis = await BuildImportDiffAnalysisAsync(
            filtered,
            pkg.Clientes,
            pkg.Productos,
            scopedPlants,
            null,
            null,
            mdbPath,
            pkg.Warnings,
            null,
            ct).ConfigureAwait(false);

        return new AccessDiffPreviewDto(pkg, analysis);
    }

    public async Task<ImportExecutionResultDto> ImportAccessMdbWithOptionsAsync(
        string mdbPath,
        MdbExtractPackage? preExtractedPackage,
        bool excluirCeroKg,
        SqliteCleanScope cleanScope,
        bool updateDifferences,
        string? cleanConfirmationPhrase = null,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.ImportarDatos);
        if (cleanScope != SqliteCleanScope.Ninguno)
        {
            _auth.EnsurePermission(PermisoSistema.MantenimientoBaseDatos);
            ValidateCleanConfirmation(cleanConfirmationPhrase);
        }

        // Extraer origen MDB ANTES de limpiar SQLite
        MdbExtractPackage pkg = preExtractedPackage
            ?? await _mdbMigration.ExtractMdbPackageAsync(mdbPath, ct).ConfigureAwait(false);

        List<Pesaje> filteredPesajes = FilterDomainPesajes(pkg.Pesajes, excluirCeroKg);

        SqliteCleanResult? cleanRes = null;
        if (cleanScope != SqliteCleanScope.Ninguno)
        {
            SqliteCleanScope effectiveScope = cleanScope == SqliteCleanScope.SoloPesajesPlantaActual
                ? SqliteCleanScope.TodosLosPesajes
                : cleanScope;
            cleanRes = await _repository.CleanDatabaseAsync(effectiveScope, null, Actor, ct).ConfigureAwait(false);
        }

        if (pkg.Productos.Count > 0)
        {
            await _repository.UpsertProductosAsync(pkg.Productos, Actor, ct).ConfigureAwait(false);
        }

        if (pkg.Clientes.Count > 0)
        {
            await _repository.UpsertClientesAsync(pkg.Clientes, Actor, ct).ConfigureAwait(false);
        }

        bool effectiveUpdate = updateDifferences && cleanScope == SqliteCleanScope.Ninguno;
        int imported = 0, updated = 0, duplicates = 0;
        if (filteredPesajes.Count > 0)
        {
            (imported, updated, duplicates) = await _repository.ImportPesajesWithModeAsync(filteredPesajes, effectiveUpdate, Actor, ct).ConfigureAwait(false);
        }

        long kilosTotal = filteredPesajes.Sum(p => (long)p.PesoNeto);
        string modeTag = cleanRes is not null
            ? $"[DESDE CERO: {cleanRes.Scope.ToDisplayName()}] "
            : effectiveUpdate ? "[INCREMENTAL + ACT. DIFERENCIAS] " : "[INCREMENTAL] ";
        string baseObs = pkg.Warnings.Count > 0 ? string.Join(" | ", pkg.Warnings.Take(2)) : "Migración Access completada";

        await _repository.AddImportHistoryAsync(new ImportacionHistorial
        {
            Usuario = Actor,
            TipoOrigen = "Access MDB",
            OrigenDetalle = mdbPath,
            PlantaDestino = "Multi-Planta Access",
            DestinoDetalle = _repository.DatabasePath,
            RangoFiltro = "Todo el historial",
            LeidosOrigen = filteredPesajes.Count,
            ImportadosNuevos = imported,
            DuplicadosOmitidos = duplicates,
            ClientesSincronizados = pkg.Clientes.Count,
            ProductosSincronizados = pkg.Productos.Count,
            KilosImportados = kilosTotal,
            Estado = (imported + updated) > 0 ? "COMPLETADA" : "SIN NOVEDADES",
            Observacion = $"{modeTag}Act={updated} | {baseObs}"
        }, ct).ConfigureAwait(false);

        await _repository.AddAuditLogAsync(new AuditLogEntry
        {
            Usuario = Actor,
            Accion = "MIGRACION_MDB",
            Entidad = "ACCESS",
            Detalle = $"{modeTag}Migración desde '{Path.GetFileName(mdbPath)}': {imported} nuevos, {updated} actualizados, {duplicates} omitidos, {pkg.Clientes.Count} clientes, {pkg.Productos.Count} productos."
        }, ct).ConfigureAwait(false);

        string summary = BuildExecutionSummaryText(
            mdbPath, "SQLite (Multi-Planta Access)",
            imported, updated, duplicates, pkg.Clientes.Count, pkg.Productos.Count, cleanRes);

        return new ImportExecutionResultDto(imported, updated, duplicates, pkg.Clientes.Count, pkg.Productos.Count, kilosTotal, cleanRes, summary);
    }

    public async Task<(int PesajesImported, int ClientesImported, int ProductosImported, IReadOnlyList<string> Warnings)>
        ImportFromAccessMdbAsync(string mdbPath, CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.ImportarDatos);
        return await _mdbMigration.ImportFromMdbAsync(mdbPath, Actor, ct).ConfigureAwait(false);
    }

    private async Task<ImportDiffAnalysisDto> BuildImportDiffAnalysisAsync(
        List<Pesaje> incomingPesajes,
        IReadOnlyList<Cliente> sourceClientes,
        IReadOnlyList<Producto> sourceProductos,
        IReadOnlyCollection<Planta> scopedPlants,
        DateOnly? desde,
        DateOnly? hasta,
        string origenDescripcion,
        IReadOnlyList<string> warnings,
        Dictionary<(Planta, long, TimeOnly), string>? rawTipoByKey,
        CancellationToken ct)
    {
        List<Pesaje> existingPesajes = [];
        foreach (Planta pl in scopedPlants.Distinct())
        {
            IReadOnlyList<Pesaje> plRows = await _repository.GetPesajesAsync(pl, desde, hasta, ct).ConfigureAwait(false);
            existingPesajes.AddRange(plRows);
        }

        IReadOnlyList<Cliente> existingClientes = await _repository.GetClientesAsync(null, ct).ConfigureAwait(false);
        IReadOnlyList<Producto> existingProductos = await _repository.GetProductosAsync(ct).ConfigureAwait(false);

        Dictionary<(Planta, long, TimeOnly), Pesaje> existingMap = [];
        foreach (Pesaje ex in existingPesajes)
        {
            existingMap.TryAdd(BusinessRules.BuildPesajeImportKey(ex), ex);
        }

        Dictionary<string, Cliente> existingClientesMap = new(StringComparer.OrdinalIgnoreCase);
        foreach (Cliente c in existingClientes)
        {
            string key = string.IsNullOrWhiteSpace(c.RutClave) ? c.Rut.Trim() : c.RutClave;
            if (!string.IsNullOrWhiteSpace(key))
            {
                existingClientesMap.TryAdd(key, c);
            }
        }

        Dictionary<string, Producto> existingProductosMap = new(StringComparer.OrdinalIgnoreCase);
        foreach (Producto pr in existingProductos)
        {
            if (!string.IsNullOrWhiteSpace(pr.Codigo))
            {
                existingProductosMap.TryAdd(pr.Codigo.Trim().ToUpperInvariant(), pr);
            }
        }

        int cliNuevos = 0, cliMod = 0;
        foreach (Cliente c in sourceClientes)
        {
            string key = string.IsNullOrWhiteSpace(c.RutClave) ? c.Rut.Trim() : c.RutClave;
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            if (!existingClientesMap.TryGetValue(key, out Cliente? exCli))
            {
                cliNuevos++;
            }
            else if (BusinessRules.HasClienteImportDifference(c, exCli))
            {
                cliMod++;
            }
        }

        int prodNuevos = 0, prodMod = 0;
        foreach (Producto p in sourceProductos)
        {
            string key = p.Codigo.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            if (!existingProductosMap.TryGetValue(key, out Producto? exProd))
            {
                prodNuevos++;
            }
            else if (BusinessRules.HasProductoImportDifference(p, exProd))
            {
                prodMod++;
            }
        }

        HashSet<(Planta, long, TimeOnly)> matchedKeys = [];
        List<ImportDiffRowDto> diffRows = new(incomingPesajes.Count);
        int nuevos = 0, diferencias = 0, iguales = 0;
        long kilosOrigen = 0, kilosNuevos = 0, kilosDelta = 0;

        foreach (Pesaje inc in incomingPesajes)
        {
            kilosOrigen += inc.PesoNeto;
            (Planta, long, TimeOnly) key = BusinessRules.BuildPesajeImportKey(inc);
            matchedKeys.Add(key);

            ImportDiffKind kind;
            string estado;
            string detalle;

            if (!existingMap.TryGetValue(key, out Pesaje? ex))
            {
                kind = ImportDiffKind.Nuevo;
                estado = kind.ToDisplayName();
                detalle = "Registro nuevo (no existe en SQLite)";
                nuevos++;
                kilosNuevos += inc.PesoNeto;
            }
            else
            {
                IReadOnlyList<string> changes = BusinessRules.DescribePesajeImportDifferences(inc, ex);
                if (changes.Count > 0)
                {
                    kind = ImportDiffKind.Diferencia;
                    estado = kind.ToDisplayName();
                    detalle = string.Join(" | ", changes);
                    diferencias++;
                    kilosDelta += (inc.PesoNeto - ex.PesoNeto);
                }
                else
                {
                    kind = ImportDiffKind.Igual;
                    estado = kind.ToDisplayName();
                    detalle = "Sin diferencias respecto a SQLite";
                    iguales++;
                }
            }

            string tipoRaw = rawTipoByKey is not null && rawTipoByKey.TryGetValue(key, out string? rawVal)
                ? rawVal
                : ((int)inc.TipoPesaje).ToString(System.Globalization.CultureInfo.InvariantCulture);

            diffRows.Add(new ImportDiffRowDto(
                kind,
                estado,
                inc.Planta,
                inc.Planta.ToShortTitle(),
                inc.Folio,
                tipoRaw,
                inc.Patente,
                inc.PesoBruto,
                inc.PesoTara,
                inc.PesoNeto,
                inc.CodProducto,
                inc.NomProducto,
                inc.RutCliente,
                inc.NomCliente,
                inc.Origen,
                inc.Destino,
                inc.Chofer,
                inc.FechaIngreso,
                inc.HoraIngreso,
                detalle));
        }

        int soloEnSqlite = existingPesajes.Count(ex => !matchedKeys.Contains(BusinessRules.BuildPesajeImportKey(ex)));

        List<ImportDiffRowDto> orderedRows = [.. diffRows
            .OrderBy(r => r.DiffKind == ImportDiffKind.Diferencia ? 0 : r.DiffKind == ImportDiffKind.Nuevo ? 1 : 2)
            .ThenByDescending(r => r.FechaIngreso)
            .ThenByDescending(r => r.Folio)];

        bool hasDiff = nuevos > 0 || diferencias > 0 || soloEnSqlite > 0 || cliNuevos > 0 || cliMod > 0 || prodNuevos > 0 || prodMod > 0;
        return new ImportDiffAnalysisDto(
            origenDescripcion,
            incomingPesajes.Count,
            nuevos,
            diferencias,
            iguales,
            soloEnSqlite,
            existingPesajes.Count,
            cliNuevos,
            cliMod,
            prodNuevos,
            prodMod,
            kilosOrigen,
            kilosNuevos,
            kilosDelta,
            hasDiff,
            orderedRows,
            warnings);
    }

    private static IEnumerable<FirebirdRemotePesaje> FilterFirebirdPesajes(IEnumerable<FirebirdRemotePesaje> source, bool excluirCeroKg) =>
        excluirCeroKg
            ? source.Where(r => (r.PesoNeto > 0 ? r.PesoNeto : Math.Max(0, r.PesoBruto - r.PesoTara)) > 0)
            : source;

    private static List<Pesaje> FilterDomainPesajes(IEnumerable<Pesaje> source, bool excluirCeroKg) =>
        excluirCeroKg
            ? [.. source.Where(p => p.PesoNeto > 0 || p.PesoBruto > p.PesoTara)]
            : [.. source];

    private static string BuildExecutionSummaryText(
        string origen,
        string destino,
        int imported,
        int updated,
        int duplicates,
        int clientes,
        int productos,
        SqliteCleanResult? cleanRes)
    {
        System.Globalization.CultureInfo esCl = System.Globalization.CultureInfo.GetCultureInfo("es-CL");
        List<string> lines =
        [
            "Sincronización completada:",
            string.Empty,
            $"• Origen: {origen}",
            $"• Destino: {destino}"
        ];

        if (cleanRes is not null)
        {
            lines.Add(string.Create(esCl, $"• Limpieza previa ({cleanRes.Scope.ToDisplayName()}): {cleanRes.PesajesDeleted:N0} pesajes y {cleanRes.ClientesDeleted:N0} clientes depurados"));
        }

        lines.Add(string.Create(esCl, $"• Pesajes nuevos importados: {imported:N0}"));
        if (updated > 0)
        {
            lines.Add(string.Create(esCl, $"• Pesajes actualizados por diferencia: {updated:N0}"));
        }

        lines.Add(string.Create(esCl, $"• Omitidos / sin cambio: {duplicates:N0}"));
        lines.Add(string.Create(esCl, $"• Clientes sincronizados: {clientes:N0}"));
        lines.Add(string.Create(esCl, $"• Productos sincronizados: {productos:N0}"));
        return string.Join(Environment.NewLine, lines);
    }

    public async Task<IReadOnlyList<ImportacionHistorial>> GetImportHistoryAsync(int limit = 200, CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.ImportarDatos);
        return await _repository.GetImportHistoryAsync(limit, ct).ConfigureAwait(false);
    }

    public async Task<DatabaseResumenStatsDto> GetDatabaseResumenStatsAsync(CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.ImportarDatos);
        DatabaseSummaryMetrics metrics = await _repository.GetDatabaseSummaryMetricsAsync(ct).ConfigureAwait(false);
        return new DatabaseResumenStatsDto(
            metrics.TotalPesajes,
            metrics.TotalKilos,
            metrics.TotalClientes,
            metrics.TotalProductos,
            metrics.TotalImportaciones,
            metrics.PrimeraFecha,
            metrics.UltimaFecha,
            metrics.UltimaImportacionUtc,
            metrics.UltimoOrigenResumen,
            _repository.DatabasePath);
    }

    public async Task<DatabaseIntegrityReport> VerifyDatabaseIntegrityAsync(CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.AdministrarSeguridadPerfiles);
        DatabaseIntegrityReport report = await _repository.VerifyIntegrityAsync(ct).ConfigureAwait(false);
        _logger.Log(
            report.IsHealthy ? DiagnosticLogLevel.Info : DiagnosticLogLevel.Warning,
            nameof(ScrapApplicationService),
            report.Summary,
            context: $"Actor={Actor}; SchemaVersion={report.AppliedSchemaVersion}; Pesajes={report.PesajesCount}");
        return report;
    }

    public async Task<IReadOnlyList<AuditLogEntry>> GetAuditLogsAsync(int limit = 500, string? accion = null, string? usuario = null, CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.VerAuditoria);
        return await _repository.GetAuditLogsAsync(limit, accion, usuario, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PerfilUsuario>> GetPerfilesAsync(CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.AdministrarSeguridadPerfiles);
        return await _repository.GetPerfilesAsync(ct).ConfigureAwait(false);
    }

    public async Task<PerfilUsuario> SavePerfilAsync(PerfilUsuario perfil, CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.AdministrarSeguridadPerfiles);
        if (string.IsNullOrWhiteSpace(perfil.Nombre))
        {
            throw new ArgumentException("El nombre del perfil es obligatorio.");
        }

        if (perfil.Permisos.Count == 0)
        {
            throw new ArgumentException("Debe asignar al menos un permiso al perfil.");
        }

        if (perfil.Id > 0)
        {
            PerfilUsuario? existing = await _repository.GetPerfilByIdAsync(perfil.Id, ct).ConfigureAwait(false);
            if (existing is { EsSistema: true } && !perfil.Permisos.Contains(PermisoSistema.AdministrarSeguridadPerfiles))
            {
                throw new InvalidOperationException("El perfil principal Administrador debe conservar el permiso de administración de seguridad y perfiles.");
            }
        }

        return await _repository.SavePerfilAsync(perfil, Actor, ct).ConfigureAwait(false);
    }

    public async Task DeletePerfilAsync(long id, CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.AdministrarSeguridadPerfiles);
        await _repository.DeletePerfilAsync(id, Actor, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Usuario>> GetUsuariosAsync(CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.AdministrarSeguridadPerfiles);
        return await _repository.GetUsuariosAsync(ct).ConfigureAwait(false);
    }

    public async Task SaveUsuarioAsync(Usuario usuario, string? plainNewPassword, CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.AdministrarSeguridadPerfiles);

        if (string.IsNullOrWhiteSpace(usuario.NombreUsuario) || string.IsNullOrWhiteSpace(usuario.NombreCompleto))
        {
            throw new ArgumentException("El nombre de usuario y el nombre completo son obligatorios.");
        }

        string hash = usuario.PasswordHash;
        string salt = usuario.PasswordSalt;

        if (!string.IsNullOrWhiteSpace(plainNewPassword))
        {
            (bool valid, string msg) = PasswordSecurity.ValidateComplexity(plainNewPassword);
            if (!valid)
            {
                throw new ArgumentException(msg, nameof(plainNewPassword));
            }

            (hash, salt) = PasswordSecurity.HashPassword(plainNewPassword);
        }
        else if (string.IsNullOrWhiteSpace(hash) || string.IsNullOrWhiteSpace(salt))
        {
            throw new ArgumentException("Debe asignar una contraseña inicial para el nuevo usuario.");
        }

        Usuario toSave = new()
        {
            Id = usuario.Id,
            NombreUsuario = usuario.NombreUsuario.Trim(),
            NombreCompleto = usuario.NombreCompleto.Trim(),
            PerfilId = usuario.PerfilId,
            NombrePerfil = usuario.NombrePerfil,
            PasswordHash = hash,
            PasswordSalt = salt,
            Activo = usuario.Activo,
            IntentosFallidos = usuario.IntentosFallidos,
            BloqueadoHastaUtc = usuario.BloqueadoHastaUtc,
            PermisosPersonalizados = usuario.PermisosPersonalizados,
            CreadoEnUtc = usuario.CreadoEnUtc
        };

        await _repository.SaveUsuarioAsync(toSave, Actor, ct).ConfigureAwait(false);
    }

    public async Task DeleteUsuarioAsync(long id, CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.AdministrarSeguridadPerfiles);
        if (_auth.CurrentUser?.Id == id)
        {
            throw new InvalidOperationException("No puede eliminar su propio usuario autenticado.");
        }

        await _repository.DeleteUsuarioAsync(id, Actor, ct).ConfigureAwait(false);
    }

    public async Task<string> BackupDatabaseAsync(string destinationPath, CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.MantenimientoBaseDatos);
        return await _repository.BackupDatabaseAsync(destinationPath, ct).ConfigureAwait(false);
    }

    public async Task<int> PurgeAllPesajesAsync(string confirmationPhrase, CancellationToken ct = default)
    {
        SqliteCleanResult res = await CleanSqliteDatabaseAsync(SqliteCleanScope.TodosLosPesajes, null, confirmationPhrase, ct).ConfigureAwait(false);
        return res.PesajesDeleted;
    }

    public async Task<SqliteCleanResult> CleanSqliteDatabaseAsync(
        SqliteCleanScope scope,
        Planta? planta,
        string confirmationPhrase,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.MantenimientoBaseDatos);
        ValidateCleanConfirmation(confirmationPhrase);
        return await _repository.CleanDatabaseAsync(scope, planta, Actor, ct).ConfigureAwait(false);
    }

    private static void ValidateCleanConfirmation(string? confirmationPhrase)
    {
        if (!string.Equals(confirmationPhrase?.Trim(), "ELIMINAR", StringComparison.Ordinal))
        {
            throw new ArgumentException("Debe escribir exactamente la palabra ELIMINAR para confirmar la limpieza de SQLite.");
        }
    }

    public IExcelExportService ExcelExporter
    {
        get
        {
            _auth.EnsurePermission(PermisoSistema.ExportarExcel);
            return _excel;
        }
    }

    public IPdfTicketExportService PdfTicketExporter
    {
        get
        {
            EnsureTicketReadAccess();
            return _pdfTicketExporter ?? throw new InvalidOperationException("El servicio de exportación PDF de tickets no fue inicializado en este entorno.");
        }
    }

    public bool HasPdfTicketExporter => _pdfTicketExporter is not null;

    public bool HasPdfAvanceExporter => _pdfAvanceExporter is not null;

    public string ExportAvanceRecepcionScrapPdf(string filePath, AvanceRecepcionScrapDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        _auth.EnsurePermission(PermisoSistema.ExportarExcel);
        if (_pdfAvanceExporter is null)
        {
            throw new InvalidOperationException("El servicio de exportación PDF del Avance no fue inicializado en este entorno.");
        }

        AvanceRecepcionExportPayload payload = BuildAvanceExportPayload(dto);
        string exported = _pdfAvanceExporter.ExportAvancePdf(filePath, payload);
        _logger.Log(
            DiagnosticLogLevel.Info,
            "ExportAvancePdf",
            $"Avance de Recepción PDF exportado en '{exported}' ({dto.FechaDesde:dd-MM-yyyy} al {dto.FechaHasta:dd-MM-yyyy}).",
            context: dto.PlantaLabel);
        return exported;
    }

    public async Task<PesajeIntegrityAuditDto> GetAvanceIntegrityAuditAsync(
        Planta? planta,
        TipoPesaje? tipoPesaje,
        DateOnly desde,
        DateOnly hasta,
        CancellationToken ct = default)
    {
        _auth.EnsurePermission(PermisoSistema.VerInformeResumen);
        IReadOnlyList<Pesaje> allPesajes = await _repository.GetPesajesAsync(planta, ct: ct).ConfigureAwait(false);
        return BusinessRules.AuditPesajesIntegrity(allPesajes, desde, hasta, planta, tipoPesaje ?? TipoPesaje.RecepcionCarga);
    }

    public async Task<IReadOnlyList<Pesaje>> SearchPesajesByFolioAsync(
        string? folioQuery,
        Planta? planta = null,
        int limit = 60,
        CancellationToken ct = default)
    {
        EnsureTicketReadAccess();
        return await _repository.SearchPesajesByFolioAsync(folioQuery ?? string.Empty, planta, limit, ct).ConfigureAwait(false);
    }

    public Task<TicketPesajePdfModel> BuildTicketPdfModelAsync(Pesaje pesaje, CancellationToken ct = default) =>
        BuildTicketPdfModelAsync(pesaje, displayOptions: null, ct);

    public async Task<TicketPesajePdfModel> BuildTicketPdfModelAsync(
        Pesaje pesaje,
        TicketDisplayOptions? displayOptions,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pesaje);
        EnsureTicketReadAccess();

        IReadOnlyList<Cliente> clientes = await _repository.GetClientesAsync(null, ct).ConfigureAwait(false);
        IReadOnlyList<Producto> productos = await _repository.GetProductosAsync(ct).ConfigureAwait(false);

        Cliente? cli = string.IsNullOrWhiteSpace(pesaje.RutCliente)
            ? null
            : clientes.FirstOrDefault(c => RutChileno.Matches(c.Rut, pesaje.RutCliente) || RutChileno.Matches(c.RutNormalizado, pesaje.RutCliente));
        Producto? prod = string.IsNullOrWhiteSpace(pesaje.CodProducto)
            ? null
            : productos.FirstOrDefault(pr => string.Equals(pr.Codigo, pesaje.CodProducto, StringComparison.OrdinalIgnoreCase));

        string folioTexto = !string.IsNullOrWhiteSpace(pesaje.FolioCodigo)
            ? pesaje.FolioCodigo.Trim()
            : pesaje.Folio > 0
                ? pesaje.Folio.ToString("D6", CultureInfo.InvariantCulture)
                : "S/F";

        string plantaHeader = pesaje.Planta switch
        {
            Planta.Placilla => $"VIRGINIA BRAVO 655 · PLACILLA | RUT: {AppMetadata.CompanyRut}",
            Planta.Santiago => $"VIRGINIA BRAVO 655 BOD. VICKY (PLACILLA 2) | RUT: {AppMetadata.CompanyRut}",
            Planta.Talcahuano => $"PLANTA TALCAHUANO | RUT: {AppMetadata.CompanyRut}",
            _ => $"PLANTA {pesaje.Planta.ToDisplayName()} | RUT: {AppMetadata.CompanyRut}"
        };

        string patDisp = string.IsNullOrWhiteSpace(pesaje.Patente)
            ? "S/P"
            : pesaje.Patente.Trim().ToUpperInvariant();
        string patenteAcoplado = string.IsNullOrWhiteSpace(pesaje.Acoplado)
            ? patDisp
            : $"{patDisp} / {pesaje.Acoplado.Trim().ToUpperInvariant()}";

        string rutCli = cli is not null && !string.IsNullOrWhiteSpace(cli.Rut)
            ? (!string.IsNullOrWhiteSpace(cli.Digito) ? $"{cli.Rut.Trim()}-{cli.Digito.Trim()}" : cli.Rut.Trim())
            : pesaje.RutCliente.Trim();
        string nomCli = cli is not null && !string.IsNullOrWhiteSpace(cli.RazonSocial)
            ? cli.RazonSocial.Trim()
            : (!string.IsNullOrWhiteSpace(pesaje.NomCliente) ? pesaje.NomCliente.Trim() : "Entidad no especificada");
        string clienteTexto = string.IsNullOrWhiteSpace(rutCli) ? nomCli : $"{rutCli} - {nomCli}";

        string nomProd = !string.IsNullOrWhiteSpace(pesaje.NomProducto)
            ? pesaje.NomProducto.Trim()
            : (prod?.Descripcion ?? "Producto no especificado");
        string codProd = !string.IsNullOrWhiteSpace(pesaje.CodProducto) ? pesaje.CodProducto.Trim() : (prod?.Codigo ?? string.Empty);
        string productoTexto = string.IsNullOrWhiteSpace(codProd) ? nomProd : $"{codProd} - {nomProd}";

        string choferTexto = string.IsNullOrWhiteSpace(pesaje.Chofer) ? "-" : pesaje.Chofer.Trim();

        string obs = pesaje.Observacion.Trim();
        Match fardosMatch = FardosRegex().Match(obs);
        string fardosTexto = fardosMatch.Success ? fardosMatch.Groups[1].Value : "-";

        string guia = pesaje.GuiaDespacho.Trim();
        if (string.IsNullOrEmpty(guia))
        {
            Match guiaMatch = GuiaRegex().Match(obs);
            if (guiaMatch.Success)
            {
                guia = guiaMatch.Groups[1].Value;
            }
        }
        string guiaTexto = string.IsNullOrWhiteSpace(guia) ? "-" : guia;

        string orig = pesaje.Origen.Trim();
        string dest = pesaje.Destino.Trim();
        string origDest = (string.IsNullOrEmpty(orig), string.IsNullOrEmpty(dest)) switch
        {
            (false, false) => $"{orig} -> {dest}",
            (false, true) => orig,
            (true, false) => dest,
            (true, true) => pesaje.Planta.ToShortTitle()
        };

        string opBase = string.IsNullOrWhiteSpace(pesaje.Operador) ? "OPERADOR BÁSCULA" : pesaje.Operador.Trim().ToUpperInvariant();
        string entradaDt = pesaje.FechaIngreso.Year > 1900
            ? $"{pesaje.FechaIngreso:dd-MM-yyyy} {pesaje.HoraIngreso:HH:mm}"
            : "-";
        string salidaDt = pesaje.Estado == EstadoPesaje.PendienteSegundaMedicion
            ? "Pendiente 2ª medición"
            : pesaje.FechaSalida.Year > 1900
                ? $"{pesaje.FechaSalida:dd-MM-yyyy} {pesaje.HoraSalida:HH:mm}"
                : entradaDt;

        string emitido = DateTime.Now.ToString("dd-MM-yyyy HH:mm", CultureInfo.InvariantCulture);
        string footerSoftware = $"{AppMetadata.ProductName} {AppMetadata.ShortVersion} - N° Folio: {folioTexto} - Emitido {emitido}";

        TicketDisplayOptions effectiveOpts = (displayOptions ?? _settings?.TicketOptions ?? TicketDisplayOptions.CreateAllVisible()).Clone();

        return new TicketPesajePdfModel(
            pesaje.Id,
            pesaje.Folio,
            folioTexto,
            pesaje.TipoPesajeDisplay.ToUpperInvariant(),
            AppMetadata.CompanyName.ToUpperInvariant(),
            plantaHeader,
            pesaje.EstadoDisplay,
            pesaje.Estado == EstadoPesaje.Anulado,
            pesaje.Estado == EstadoPesaje.PendienteSegundaMedicion,
            patenteAcoplado,
            clienteTexto,
            productoTexto,
            choferTexto,
            fardosTexto,
            guiaTexto,
            origDest,
            string.IsNullOrWhiteSpace(pesaje.Bascula) ? "Báscula Principal" : pesaje.Bascula.Trim(),
            pesaje.OperacionId.HasValue ? $"Orden #{pesaje.OperacionId.Value}" : "-",
            pesaje.PesoBruto,
            pesaje.PesoTara,
            pesaje.PesoNeto,
            string.IsNullOrWhiteSpace(pesaje.UnidadMedida) ? (prod?.UnidadMedida ?? "KG") : pesaje.UnidadMedida.Trim().ToUpperInvariant(),
            pesaje.PrimeraMedicionKg,
            entradaDt,
            opBase,
            salidaDt,
            opBase,
            string.IsNullOrWhiteSpace(obs) ? "Sin observaciones registradas." : obs,
            emitido,
            footerSoftware,
            effectiveOpts);
    }

    public async Task<byte[]> GenerateTicketPdfBytesAsync(Pesaje pesaje, CancellationToken ct = default)
    {
        TicketPesajePdfModel model = await BuildTicketPdfModelAsync(pesaje, ct).ConfigureAwait(false);
        return PdfTicketExporter.GenerateTicketPdfBytes(model);
    }

    public async Task<string> ExportTicketPdfAsync(string filePath, Pesaje pesaje, CancellationToken ct = default)
    {
        TicketPesajePdfModel model = await BuildTicketPdfModelAsync(pesaje, ct).ConfigureAwait(false);
        string saved = PdfTicketExporter.ExportTicketPdf(filePath, model);
        await _repository.AddAuditLogAsync(new AuditLogEntry
        {
            Usuario = Actor,
            Accion = "TICKET_PDF_EXPORTADO",
            Entidad = "PESAJES",
            RegistroId = model.FolioTexto,
            Detalle = $"Ticket de Pesaje Folio {model.FolioTexto} ({pesaje.Planta.ToShortTitle()}) exportado a PDF: {Path.GetFileName(saved)}."
        }, ct).ConfigureAwait(false);
        return saved;
    }

    private void EnsureTicketReadAccess()
    {
        if (_auth.HasPermission(PermisoSistema.VerInformeResumen)
            || _auth.HasPermission(PermisoSistema.VerAnalisisProveedores)
            || _auth.HasPermission(PermisoSistema.GestionarPesajesOperaciones)
            || _auth.HasPermission(PermisoSistema.ExportarExcel)
            || _auth.HasPermission(PermisoSistema.VerAuditoria))
        {
            return;
        }

        _auth.EnsurePermission(PermisoSistema.VerInformeResumen);
    }

    [GeneratedRegex(@"(?:^|\W)(\d+)\s*FARDOS?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FardosRegex();

    [GeneratedRegex(@"\bGU[IÍ]A\s*(?:N[°º]?\s*)?[:#-]?\s*([A-Z0-9-]{3,20})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GuiaRegex();

    private static void ValidateDateRange(DateOnly desde, DateOnly hasta)
    {
        if (desde > hasta)
        {
            throw new ArgumentException("La fecha 'Desde' no puede ser posterior a la fecha 'Hasta'.");
        }
    }
}
