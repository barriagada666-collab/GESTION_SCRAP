using GestionScrap.Domain.Entities;
using GestionScrap.Domain.Enums;

namespace GestionScrap.Application.DTOs;

public sealed record BarChartItemDto(string Label, long Value);

public sealed record GrupoKilosItem(string Grupo, long Kilos, int Viajes = 0, double Porcentaje = 0.0);

public sealed record WeekComparisonDto(string Periodo, long KilosActual, long KilosAnterior);

public sealed record PlantaResumenItem(Planta Planta, string NombrePlanta, int Viajes, long Kilos, double Porcentaje);

public sealed record TipoPesajeResumenItem(TipoPesaje Tipo, string NombreTipo, int Viajes, long Kilos, double Porcentaje);

/// <summary>Conteo diario de tickets/pesajes activos clasificados por Recepción, Movimiento Interno y Despacho.</summary>
public sealed record MovimientosHoyKpiDto(
    DateOnly Fecha,
    int RecepcionHoyCount,
    int MovimientoInternoHoyCount,
    int DespachoHoyCount,
    int PendienteSegundaMedicionHoyCount,
    int TotalActivosHoyCount,
    string AlcancePlantaLabel);

/// <summary>
/// Criterios avanzados de filtrado y segmentación del Módulo Informes.
/// </summary>
public sealed record InformeResumenFilterDto(
    Planta? Planta = null,
    TipoPesaje? TipoPesaje = null,
    DateOnly? Desde = null,
    DateOnly? Hasta = null,
    long? GrupoNodeId = null,
    string? ProveedorFiltro = null,
    string? ProductoFiltro = null,
    string? OrigenFiltro = null,
    SegmentacionDimension Segmentacion = SegmentacionDimension.GrupoMaterial,
    bool ExcluirTotalesCero = false,
    bool ExcluirTrasladosInternos = false);

/// <summary>
/// Ficha estadística cuantitativa del período analizado.
/// </summary>
public sealed record EstadisticaAvanzadaDto(
    double TotalToneladas,
    long PesoMinimoKg,
    long PesoMaximoKg,
    double MedianaKgViaje,
    double DesviacionEstandarKg,
    int DiasOperativos,
    double PromedioDiarioKg,
    int PatentesUnicas,
    long KilosMismoPeriodoAnioAnterior,
    double VariacionAnualYoYPct,
    string MejorMesLabel,
    long MejorMesKilos,
    string MejorAnioLabel,
    long MejorAnioKilos,
    int AnioComparativoActual = 0,
    long KilosAnioActualYtd = 0,
    long KilosAnioAnteriorYtd = 0,
    double VariacionAnioYtdPct = 0.0,
    string TopProveedorNombre = "Sin datos",
    long TopProveedorKilos = 0,
    double TopProveedorPct = 0.0,
    string TopMaterialNombre = "Sin datos",
    long TopMaterialKilos = 0,
    double TopMaterialPct = 0.0);

/// <summary>
/// Fila de análisis comparativo mes a mes (MoM) y contra el mismo mes del año anterior (YoY).
/// </summary>
public sealed record ComparativoMensualDto(
    int Anio,
    int Mes,
    string MesLabel,
    int Viajes,
    long KilosActual,
    long KilosMesAnterior,
    double VariacionMoMPct,
    long KilosAnioAnterior,
    double VariacionYoYPct,
    double PromedioKgViaje);

/// <summary>
/// Fila de análisis comparativo año a año (YoY).
/// </summary>
public sealed record ComparativoAnualDto(
    int Anio,
    int Viajes,
    long Kilos,
    double Toneladas,
    long KilosAnioAnterior,
    double VariacionAnualPct,
    double ParticipacionHistoricaPct,
    double PromedioKgViaje,
    int ProveedoresActivos);

/// <summary>
/// Fila de segmentación dinámica por planta, grupo, tipo, proveedor, producto, origen, mes o año.
/// </summary>
public sealed record SegmentacionItemDto(
    string Clave,
    string Segmento,
    int Viajes,
    long KilosActual,
    double ParticipacionPct,
    double PromedioKgViaje,
    long KilosPeriodoAnterior,
    double VariacionPct,
    int ProveedoresUnicos);

public sealed record InformeResumenDto(
    string PeriodoActualLabel,
    string PeriodoAnteriorLabel,
    long TotalKilos,
    int TotalViajes,
    double PromedioKilosViaje,
    long TotalKilosAnterior,
    double VariacionPorcentual,
    int ProveedoresActivos,
    int ProductosActivos,
    DateOnly UltimaFecha,
    long KilosUltimaFecha,
    int ViajesUltimaFecha,
    IReadOnlyList<PlantaResumenItem> PorPlanta,
    IReadOnlyList<TipoPesajeResumenItem> PorTipo,
    IReadOnlyList<GrupoKilosItem> PorGrupo,
    IReadOnlyList<WeekComparisonDto> Tendencia,
    IReadOnlyList<BarChartItemDto> TopProveedores,
    IReadOnlyList<Pesaje> UltimosFolios,
    EstadisticaAvanzadaDto Estadisticas,
    IReadOnlyList<ComparativoMensualDto> PorMes,
    IReadOnlyList<ComparativoAnualDto> PorAnio,
    IReadOnlyList<SegmentacionItemDto> Segmentacion,
    IReadOnlyList<Pesaje> MovimientosFiltrados,
    MovimientosHoyKpiDto? MovimientosHoy = null);

public sealed record MaterialTreeFlatRowDto(
    long NodeId,
    long? ParentId,
    int Nivel,
    string NombreConSangria,
    string Nombre,
    NodoGrupoTipo TipoNodo,
    string CodigoProducto,
    string ColorHex,
    int Viajes,
    long TotalKilos,
    double Porcentaje,
    double PromedioKgViaje);

public sealed record GrupoMaterialReportResultDto(
    string PeriodoLabel,
    long TotalKilos,
    int TotalViajes,
    int GruposPadreCount,
    int NodosTotalesCount,
    int ProductosSinClasificarCount,
    IReadOnlyList<MaterialTreeFlatRowDto> Filas,
    IReadOnlyList<GrupoKilosItem> ConsolidadoPadre,
    IReadOnlyList<BarChartItemDto> DetalleProductosSeleccionados);

public sealed record ProveedorRankingRowDto(
    string Rut,
    string Nombre,
    string Ciudad,
    string Giro,
    string Telefono,
    int Viajes,
    long TotalKilos,
    double PorcentajeParticipacion,
    double PorcentajeAcumulado,
    string ClaseAbc,
    double PromedioKgViaje,
    DateOnly PrimerEnvio,
    DateOnly UltimoEnvio,
    int DiasInactivo,
    long KilosPeriodoAnterior,
    double VariacionPorcentual,
    string ProductoPrincipal);

public sealed record AnalisisProveedoresResultDto(
    string PeriodoLabel,
    int TotalProveedoresActivos,
    long TotalKilos,
    int TotalViajes,
    double PromedioGeneralKgViaje,
    string ProveedorLiderNombre,
    double ProveedorLiderParticipacion,
    int ProveedoresClaseACount,
    double ConcentracionClaseAPorcentaje,
    IReadOnlyList<ProveedorRankingRowDto> Ranking,
    IReadOnlyList<BarChartItemDto> TopProveedoresPareto,
    IReadOnlyList<GrupoKilosItem> DistribucionPorClaseAbc);

public sealed record ProveedorDetalleResultDto(
    ProveedorRankingRowDto Resumen,
    IReadOnlyList<GrupoKilosItem> MixMateriales,
    IReadOnlyList<BarChartItemDto> ProductosPrincipales,
    IReadOnlyList<BarChartItemDto> EvolucionMensual,
    IReadOnlyList<BarChartItemDto> PatentesFrecuentes,
    IReadOnlyList<BarChartItemDto> OrigenesFrecuentes,
    IReadOnlyList<Pesaje> Entregas);

public sealed record DatabaseResumenStatsDto(
    long TotalPesajes,
    long TotalKilos,
    int TotalClientes,
    int TotalProductos,
    int TotalImportaciones,
    DateOnly? FechaMinima,
    DateOnly? FechaMaxima,
    DateTime? UltimaImportacionUtc,
    string UltimoOrigen,
    string DestinoSqlitePath);

/// <summary>
/// Fila del análisis de proveedores del informe Avance de Recepción de Scrap.
/// </summary>
public sealed record AvanceProveedorComparativoDto(
    string Bloque,
    string Ciudad,
    string Proveedor,
    long KilosMismoMesAnioAnt,
    long KilosMesAnterior,
    long KilosDiaAnterior,
    long KilosAcumuladoCorte,
    long DeltaUltimoDia,
    double VariacionVsMesAnteriorPct);

public sealed record AvanceMaterialResumenDto(
    string Material,
    long KilosBodegaVicky,
    long KilosTotalPlanta,
    long KilosMesAnterior,
    double ParticipacionPct,
    double VariacionVsMesAntPct);

public sealed record AvanceProductoProveedorDetalleDto(
    string Codigo,
    string Producto,
    string Proveedor,
    string TipoMovimiento,
    int Viajes,
    long Kilos,
    double ParticipacionPct);

public sealed record AvanceRecepcionScrapDto(
    DateOnly FechaDesde,
    DateOnly FechaHasta,
    DateOnly FechaDiaAnterior,
    string PlantaLabel,
    string MesAnioAntLabel,
    string MesAnteriorLabel,
    long TotalMismoMesAnioAnt,
    long TotalMesAnterior,
    long TotalDiaAnterior,
    long TotalCorteActual,
    long DeltaUltimoDia,
    double VariacionVsMesAntPct,
    long TotalGiaierKilos,
    int TotalGiaierViajes,
    IReadOnlyList<AvanceProveedorComparativoDto> ProveedoresPorBloque,
    IReadOnlyList<AvanceMaterialResumenDto> ResumenMateriales,
    IReadOnlyList<AvanceProductoProveedorDetalleDto> DetalleBodegaVicky,
    IReadOnlyList<AvanceProductoProveedorDetalleDto> DetalleGiaier,
    IReadOnlyList<BarChartItemDto> GraficoMateriales);

/// <summary>
/// Paquete unificado para cargar en una sola consulta SQLite el Informe Resumen y el Avance de Recepción de Scrap.
/// </summary>
public sealed record InformeResumenYAvanceBundleDto(
    InformeResumenDto Resumen,
    AvanceRecepcionScrapDto Avance,
    IReadOnlyList<MaterialGroupNode> MaterialNodes);

public sealed record ImportDiffRowDto(
    ImportDiffKind DiffKind,
    string Estado,
    Planta Planta,
    string PlantaNombre,
    long Folio,
    string TipoPesajeRaw,
    string Patente,
    int PesoBruto,
    int PesoTara,
    int PesoNeto,
    string CodProducto,
    string NomProducto,
    string RutCliente,
    string NomCliente,
    string Origen,
    string Destino,
    string Chofer,
    DateOnly FechaIngreso,
    TimeOnly HoraIngreso,
    string DetalleDiferencia);

public sealed record ImportDiffAnalysisDto(
    string OrigenDescripcion,
    int TotalOrigenPesajes,
    int NuevosPesajes,
    int DiferenciasPesajes,
    int IgualesPesajes,
    int SoloEnSqlitePesajes,
    int SqliteActualEnAlcance,
    int ClientesNuevos,
    int ClientesModificados,
    int ProductosNuevos,
    int ProductosModificados,
    long KilosOrigen,
    long KilosNuevos,
    long KilosDiferenciaDelta,
    bool HasDifferences,
    IReadOnlyList<ImportDiffRowDto> Rows,
    IReadOnlyList<string> Warnings);

public sealed record FirebirdDiffPreviewDto(
    FirebirdExtractPackage Package,
    ImportDiffAnalysisDto Analysis);

public sealed record AccessDiffPreviewDto(
    MdbExtractPackage Package,
    ImportDiffAnalysisDto Analysis);

public sealed record ImportExecutionResultDto(
    int ImportedPesajes,
    int UpdatedPesajes,
    int DuplicatesSkipped,
    int ClientesSynced,
    int ProductosSynced,
    long KilosProcesados,
    SqliteCleanResult? CleanResult,
    string SummaryMessage);

public sealed record PesajeAuditObservationDto(
    long Id,
    long Folio,
    Planta Planta,
    DateOnly FechaIngreso,
    string Entidad,
    string Producto,
    int PesoBruto,
    int PesoTara,
    int PesoNeto,
    EstadoPesaje Estado,
    string MotivoObservacion);

public sealed record PesajeIntegrityAuditDto(
    DateOnly FechaDesde,
    DateOnly FechaCorte,
    int TotalEvaluados,
    int RegistrosValidosConfirmados,
    int RegistrosPostCorteExcluidos,
    int RegistrosPendientes,
    int RegistrosAnulados,
    int RegistrosPesosInconsistentes,
    int FoliosDuplicados,
    int RegistrosIncompletos,
    IReadOnlyList<PesajeAuditObservationDto> Observaciones);
