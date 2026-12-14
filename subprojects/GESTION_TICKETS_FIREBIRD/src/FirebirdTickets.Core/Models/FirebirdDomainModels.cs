namespace FirebirdTickets.Core.Models;

/// <summary>Planta operativa de destino en Firebird.</summary>
public enum PlantKind
{
    Santiago = 1,
    Placilla = 2,
    Talcahuano = 3,
    Personalizada = 99
}

/// <summary>Motor y esquema de tablas Firebird utilizado.</summary>
public enum FirebirdSchemaKind
{
    Wmdbspc = 1,
    Pwarehouse = 2
}

/// <summary>Ubicación física del ticket en Firebird.</summary>
public enum TicketStorageLocation
{
    DbPesajes = 1,
    DbTransito = 2,
    Pwarehouse = 3
}

/// <summary>Operación de escritura al guardar un ticket en Firebird.</summary>
public enum TicketWriteMode
{
    CreateCompleted = 1,
    CreateInTransit = 2,
    UpdateExisting = 3,
    CompleteTransitToPesajes = 4
}

/// <summary>Filtro por estado para búsqueda de tickets en Firebird.</summary>
public enum TicketStatusFilter
{
    All = 0,
    Completed = 1,
    InTransit = 2,
    Annulled = 3
}

/// <summary>Identidad corporativa fija para emisión oficial de tickets Cambiaso.</summary>
public static class CorporateConstants
{
    public const string CompanyName = "CAMBIASO HNOS S.A.C";
    public const string CompanyRut = "91.438.000-6";
    public const string DefaultEndpointId = "santiago-placilla2";
}

/// <summary>Opciones universales configurables por checkboxes sobre qué campos se incluyen en el Ticket e impresión PDF.</summary>
public sealed class TicketDisplayOptions
{
    public bool MostrarPatenteAcoplado { get; set; } = true;
    public bool MostrarCliente { get; set; } = true;
    public bool MostrarProducto { get; set; } = true;
    public bool MostrarFardos { get; set; } = true;
    public bool MostrarGuia { get; set; } = true;
    public bool MostrarRuta { get; set; } = true;
    public bool MostrarChofer { get; set; }
    public bool MostrarBascula { get; set; }
    public bool MostrarEstadoReferencia { get; set; } = true;
    public bool MostrarPesosColumna { get; set; } = true;
    public bool MostrarEntradaSalida { get; set; } = true;
    public bool MostrarOperadores { get; set; } = true;
    public bool MostrarObservaciones { get; set; } = true;
    public bool MostrarFirmas { get; set; } = true;

    public TicketDisplayOptions Clone() => new()
    {
        MostrarPatenteAcoplado = MostrarPatenteAcoplado,
        MostrarCliente = MostrarCliente,
        MostrarProducto = MostrarProducto,
        MostrarFardos = MostrarFardos,
        MostrarGuia = MostrarGuia,
        MostrarRuta = MostrarRuta,
        MostrarChofer = MostrarChofer,
        MostrarBascula = MostrarBascula,
        MostrarEstadoReferencia = MostrarEstadoReferencia,
        MostrarPesosColumna = MostrarPesosColumna,
        MostrarEntradaSalida = MostrarEntradaSalida,
        MostrarOperadores = MostrarOperadores,
        MostrarObservaciones = MostrarObservaciones,
        MostrarFirmas = MostrarFirmas
    };

    public static TicketDisplayOptions CreateAllVisible() => new()
    {
        MostrarPatenteAcoplado = true,
        MostrarCliente = true,
        MostrarProducto = true,
        MostrarFardos = true,
        MostrarGuia = true,
        MostrarRuta = true,
        MostrarChofer = true,
        MostrarBascula = true,
        MostrarEstadoReferencia = true,
        MostrarPesosColumna = true,
        MostrarEntradaSalida = true,
        MostrarOperadores = true,
        MostrarObservaciones = true,
        MostrarFirmas = true
    };

    public static TicketDisplayOptions CreateMinimal() => new()
    {
        MostrarPatenteAcoplado = true,
        MostrarCliente = true,
        MostrarProducto = true,
        MostrarFardos = true,
        MostrarGuia = true,
        MostrarRuta = false,
        MostrarChofer = false,
        MostrarBascula = false,
        MostrarEstadoReferencia = false,
        MostrarPesosColumna = true,
        MostrarEntradaSalida = true,
        MostrarOperadores = false,
        MostrarObservaciones = true,
        MostrarFirmas = false
    };
}

/// <summary>Extensiones de presentación y clasificación para enumeraciones de dominio.</summary>
public static class FirebirdDomainExtensions
{
    public static string ToShortTitle(this PlantKind plant) => plant switch
    {
        PlantKind.Santiago => "Santiago / Bod. Vicky (placilla2)",
        PlantKind.Placilla => "Placilla (Planta 1)",
        PlantKind.Talcahuano => "Talcahuano",
        _ => "Base Firebird Personalizada"
    };

    public static string ToTipoPesajeTitle(int codigo, string? rawCatalogTitle = null)
    {
        if (!string.IsNullOrWhiteSpace(rawCatalogTitle))
        {
            return rawCatalogTitle.Trim().ToUpperInvariant();
        }

        return codigo switch
        {
            2 => "DESPACHO DE CARGA",
            3 => "MOVIMIENTO INTERNO",
            _ => "RECEPCIÓN DE CARGA"
        };
    }
}

/// <summary>Configuración de endpoint remoto o local hacia Firebird.</summary>
public sealed class FirebirdEndpointConfig
{
    public string Id { get; set; } = string.Empty;
    public PlantKind Plant { get; set; } = PlantKind.Santiago;
    public FirebirdSchemaKind SchemaKind { get; set; } = FirebirdSchemaKind.Wmdbspc;
    public string Nombre { get; set; } = string.Empty;
    public string ServidorIp { get; set; } = "192.168.2.56";
    public int Puerto { get; set; } = 3050;
    public string RutaArchivo { get; set; } = string.Empty;
    public string Usuario { get; set; } = "SYSDBA";
    public string Password { get; set; } = string.Empty;
    public bool EsPorDefecto { get; set; }

    public string EndpointSummary => $"{Nombre} ({ServidorIp}:{Puerto})";

    /// <summary>Nombre del archivo de base de datos Firebird (.GDB/.FDB) asociado al endpoint.</summary>
    public string DatabaseFileName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(RutaArchivo))
            {
                string trimmed = RutaArchivo.Trim();
                int idx = trimmed.LastIndexOfAny(['\\', '/']);
                string tail = idx >= 0 ? trimmed[(idx + 1)..] : trimmed;
                if (!string.IsNullOrWhiteSpace(tail))
                {
                    return tail;
                }
            }

            return SchemaKind == FirebirdSchemaKind.Pwarehouse ? "PWAREHOUSE.FDB" : "WMDBSPC.GDB";
        }
    }

    /// <summary>Resumen legible de planta, archivo BD y servidor TCP Firebird.</summary>
    public string DatabaseSummary => string.IsNullOrWhiteSpace(Nombre)
        ? $"{DatabaseFileName} @ {ServidorIp}:{Puerto}"
        : $"{Nombre} [{DatabaseFileName} @ {ServidorIp}:{Puerto}]";
}

/// <summary>Ticket de pesaje leído directamente desde Firebird.</summary>
public sealed class TicketPesajeRecord
{
    public PlantKind Planta { get; set; }
    public FirebirdSchemaKind SchemaKind { get; set; }
    public TicketStorageLocation StorageLocation { get; set; } = TicketStorageLocation.DbPesajes;
    public long Folio { get; set; }
    public int TipoPesajeCodigo { get; set; } = 1;
    public string TipoPesajeTitulo { get; set; } = "RECEPCIÓN DE CARGA";
    public string Patente { get; set; } = string.Empty;
    public string Acoplado { get; set; } = string.Empty;
    public string RutCliente { get; set; } = string.Empty;
    public string RutClienteFormateado { get; set; } = string.Empty;
    public string NombreCliente { get; set; } = string.Empty;
    public string DireccionCliente { get; set; } = string.Empty;
    public string CiudadCliente { get; set; } = string.Empty;
    public string CodigoProducto { get; set; } = string.Empty;
    public string NombreProducto { get; set; } = string.Empty;
    public string UnidadMedida { get; set; } = "KG";
    public string CodigoTransportista { get; set; } = string.Empty;
    public string NombreTransportista { get; set; } = string.Empty;
    public string CodigoChofer { get; set; } = string.Empty;
    public string NombreChofer { get; set; } = string.Empty;
    public string CodigoOrigen { get; set; } = string.Empty;
    public string DescripcionOrigen { get; set; } = string.Empty;
    public string CodigoDestino { get; set; } = string.Empty;
    public string DescripcionDestino { get; set; } = string.Empty;
    public string GuiaDespacho { get; set; } = string.Empty;
    public int CantidadFardos { get; set; }
    public int NetoInformadoKg { get; set; }
    public int PesoBrutoKg { get; set; }
    public int PesoTaraKg { get; set; }
    public int PesoNetoKg { get; set; }
    public DateOnly FechaIngreso { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public TimeOnly HoraIngreso { get; set; } = new(8, 0);
    public DateOnly FechaSalida { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public TimeOnly HoraSalida { get; set; } = new(8, 30);
    public DateOnly? FechaModificacion { get; set; }
    public string HoraModificacion { get; set; } = string.Empty;
    public short UsuarioIngresoId { get; set; }
    public string OperadorIngreso { get; set; } = string.Empty;
    public short UsuarioSalidaId { get; set; }
    public string OperadorSalida { get; set; } = string.Empty;
    public short UsuarioModId { get; set; }
    public short UsuarioDelId { get; set; }
    public string BasculaNombre { get; set; } = CorporateConstants.CompanyName;
    public string BasculaDireccion { get; set; } = string.Empty;
    public string BasculaRut { get; set; } = CorporateConstants.CompanyRut;
    public string Observacion1 { get; set; } = string.Empty;
    public string Observacion2 { get; set; } = string.Empty;
    public bool Anulado { get; set; }

    public string FolioFormateado => Folio.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);

    public string EstadoTexto => Anulado
        ? "ANULADO"
        : StorageLocation == TicketStorageLocation.DbTransito
            ? "EN TRÁNSITO (1ª)"
            : "COMPLETADO";

    public string TablaFirebirdTexto => StorageLocation switch
    {
        TicketStorageLocation.DbTransito => "DBTRANSITO",
        TicketStorageLocation.Pwarehouse => "PESAJES + PESAJES_ITEMS",
        _ => "DBPESAJES"
    };

    public string PatenteConAcoplado => string.IsNullOrWhiteSpace(Acoplado)
        ? Patente
        : $"{Patente} / {Acoplado}";

    public string ClienteResumen => string.IsNullOrWhiteSpace(NombreCliente)
        ? (string.IsNullOrWhiteSpace(RutClienteFormateado) ? RutCliente : RutClienteFormateado)
        : $"{(string.IsNullOrWhiteSpace(RutClienteFormateado) ? RutCliente : RutClienteFormateado)} - {NombreCliente}".Trim(' ', '-');

    public string ProductoResumen => string.IsNullOrWhiteSpace(NombreProducto)
        ? CodigoProducto
        : $"{CodigoProducto} - {NombreProducto}".Trim(' ', '-');

    public string FechaHoraIngresoTexto => $"{FechaIngreso:dd-MM-yyyy} {HoraIngreso:HH:mm}";
    public string FechaHoraSalidaTexto => $"{FechaSalida:dd-MM-yyyy} {HoraSalida:HH:mm}";

    public string ObservacionCompleta
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Observacion2))
            {
                return Observacion1.Trim();
            }

            if (string.IsNullOrWhiteSpace(Observacion1))
            {
                return Observacion2.Trim();
            }

            return $"{Observacion1.Trim()} | {Observacion2.Trim()}";
        }
    }
}

/// <summary>Borrador editable utilizado para crear, clonar desde modelo o modificar un ticket en Firebird.</summary>
public sealed class TicketDraftInput
{
    public long Folio { get; set; }
    public long OriginalFolio { get; set; }
    public TicketStorageLocation OriginalLocation { get; set; } = TicketStorageLocation.DbPesajes;
    public TicketWriteMode WriteMode { get; set; } = TicketWriteMode.CreateCompleted;
    public bool AdvanceFolioCounterOnCreate { get; set; } = true;
    public long? ModelSourceFolio { get; set; }
    public string Patente { get; set; } = string.Empty;
    public string Acoplado { get; set; } = string.Empty;
    public int TipoPesajeCodigo { get; set; } = 1;
    public string RutCliente { get; set; } = string.Empty;
    public string NombreCliente { get; set; } = string.Empty;
    public string CodigoProducto { get; set; } = string.Empty;
    public string NombreProducto { get; set; } = string.Empty;
    public string CodigoTransportista { get; set; } = string.Empty;
    public string NombreTransportista { get; set; } = string.Empty;
    public string CodigoChofer { get; set; } = string.Empty;
    public string NombreChofer { get; set; } = string.Empty;
    public string CodigoOrigen { get; set; } = string.Empty;
    public string DescripcionOrigen { get; set; } = string.Empty;
    public string CodigoDestino { get; set; } = string.Empty;
    public string DescripcionDestino { get; set; } = string.Empty;
    public string GuiaDespacho { get; set; } = string.Empty;
    public int CantidadFardos { get; set; }
    public int NetoInformadoKg { get; set; }
    public int PesoBrutoKg { get; set; }
    public int PesoTaraKg { get; set; }
    public int PesoNetoKg { get; set; }
    public DateOnly FechaIngreso { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public TimeOnly HoraIngreso { get; set; } = TimeOnly.FromDateTime(DateTime.Now);
    public DateOnly FechaSalida { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public TimeOnly HoraSalida { get; set; } = TimeOnly.FromDateTime(DateTime.Now);
    public short UsuarioOperadorId { get; set; }
    public string OperadorNombre { get; set; } = string.Empty;
    public string Observacion1 { get; set; } = string.Empty;
    public string Observacion2 { get; set; } = string.Empty;
    public bool Anulado { get; set; }
    public bool SyncCatalogsIfMissing { get; set; } = true;
}

/// <summary>Criterios de filtro para consultar tickets directos de Firebird.</summary>
public sealed class TicketFilterCriteria
{
    public string SearchText { get; set; } = string.Empty;
    public TicketStatusFilter Status { get; set; } = TicketStatusFilter.All;
    public bool UseDateRange { get; set; }
    public DateOnly FechaDesde { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddDays(-30));
    public DateOnly FechaHasta { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public int MaxRows { get; set; } = 250;
}

/// <summary>Estado actual de correlativos y folios leídos directamente desde Firebird.</summary>
public sealed record FolioSnapshot(
    bool Reachable,
    string EndpointSummary,
    string SchemaName,
    long MaxPesajeFolio,
    long MaxTransitoFolio,
    long CounterRawValue,
    long NextAvailableFolio,
    string Message);

/// <summary>Conteo diario de tickets en Firebird clasificados por tipo de movimiento.</summary>
public sealed record DailyTicketKpiSummary(
    DateOnly Fecha,
    int HoyRecepcionCount,
    int HoyMovimientoInternoCount,
    int HoyDespachoCount,
    int EnTransitoActivosCount,
    int AnuladosHoyCount,
    int TotalHoyCount);

/// <summary>Encabezado corporativo de báscula con RUT institucional fijo de Cambiaso Hnos.</summary>
public sealed record BasculaHeaderInfo(
    string EmpresaNombre,
    string DireccionBascula,
    string RutEmpresa,
    string NombreBascula)
{
    public string EncabezadoLinea => string.IsNullOrWhiteSpace(DireccionBascula)
        ? $"RUT: {CorporateConstants.CompanyRut}"
        : $"{DireccionBascula} | RUT: {CorporateConstants.CompanyRut}";
}

/// <summary>Elemento de catálogo Cliente/Proveedor completo en Firebird (`DBCLIENTES` / `CLI_PROV`).</summary>
public sealed record CatalogClienteItem(
    string RutSinDv,
    string Digito,
    string RutCompleto,
    string Nombre,
    string Direccion,
    string Ciudad,
    string Giro = "",
    string Comuna = "",
    string Telefono = "",
    string Fax = "",
    string Casilla = "",
    short UsuaIng = 0,
    short UsuaMod = 0,
    string IngresadoPorNombre = "",
    string ModificadoPorNombre = "")
{
    public string DisplayLabel => string.IsNullOrWhiteSpace(RutCompleto)
        ? Nombre
        : $"{RutCompleto} - {Nombre}";
}

/// <summary>Elemento de catálogo Producto/Material en Firebird.</summary>
public sealed record CatalogProductoItem(string Codigo, string Descripcion, string Unidad)
{
    public string DisplayLabel => string.IsNullOrWhiteSpace(Descripcion)
        ? Codigo
        : $"{Codigo} - {Descripcion}";
}

/// <summary>Elemento de catálogo Transportista en Firebird.</summary>
public sealed record CatalogTransportistaItem(string Codigo, string Nombre)
{
    public string DisplayLabel => string.IsNullOrWhiteSpace(Nombre) ? Codigo : $"{Codigo} - {Nombre}";
}

/// <summary>Elemento de catálogo Chofer en Firebird.</summary>
public sealed record CatalogChoferItem(string Codigo, string Digito, string Nombre)
{
    public string DisplayLabel => string.IsNullOrWhiteSpace(Nombre) ? Codigo : $"{Codigo} - {Nombre}";
}

/// <summary>Camión registrado en DBCAMIONES o PESAJES históricos.</summary>
public sealed record CatalogCamionItem(
    string Patente,
    string Acoplado,
    string CodigoTransportista,
    string CodigoChofer,
    int TaraRegistrada);

/// <summary>Catálogo de Origen o Destino.</summary>
public sealed record CatalogLugarItem(string Codigo, string Descripcion)
{
    public string DisplayLabel => string.IsNullOrWhiteSpace(Descripcion) ? Codigo : $"{Codigo} - {Descripcion}";
}

/// <summary>Tipo de pesaje de Firebird.</summary>
public sealed record CatalogTipoPesajeItem(int Codigo, string Descripcion)
{
    public string DisplayLabel => $"{Codigo} - {Descripcion}";
}

/// <summary>Operador/Usuario registrado en DBUSUARIOS o USUARIOS.</summary>
public sealed record CatalogUsuarioItem(short CodigoId, string CodigoTexto, string Nombre, string Cargo)
{
    public string DisplayLabel => CodigoId > 0
        ? $"{CodigoId} - {Nombre}"
        : $"{CodigoTexto} - {Nombre}".Trim(' ', '-');
}

/// <summary>Paquete completo de catálogos cargados desde la planta Firebird activa.</summary>
public sealed class PlantCatalogBundle
{
    public BasculaHeaderInfo BasculaHeader { get; init; } = new(CorporateConstants.CompanyName, string.Empty, CorporateConstants.CompanyRut, "Báscula Principal");
    public IReadOnlyList<CatalogClienteItem> Clientes { get; init; } = [];
    public IReadOnlyList<CatalogProductoItem> Productos { get; init; } = [];
    public IReadOnlyList<CatalogTransportistaItem> Transportistas { get; init; } = [];
    public IReadOnlyList<CatalogChoferItem> Choferes { get; init; } = [];
    public IReadOnlyList<CatalogCamionItem> Camiones { get; init; } = [];
    public IReadOnlyList<CatalogLugarItem> Origenes { get; init; } = [];
    public IReadOnlyList<CatalogLugarItem> Destinos { get; init; } = [];
    public IReadOnlyList<CatalogTipoPesajeItem> TiposPesaje { get; init; } =
    [
        new(1, "Recepción de carga"),
        new(2, "Despacho de Carga"),
        new(3, "Movimiento Interno")
    ];
    public IReadOnlyList<CatalogUsuarioItem> Usuarios { get; init; } = [];
}

/// <summary>Resultado de prueba de conexión contra una base Firebird.</summary>
public sealed record ConnectionProbeResult(
    bool Success,
    int PingMs,
    int TablesCount,
    long PesajesCount,
    long TransitoCount,
    long NextFolio,
    string DateBounds,
    string Message);

/// <summary>Ítem individual de verificación previa (Dry-Run).</summary>
public sealed record DryRunCheckItem(
    string Paso,
    string Objetivo,
    bool Ok,
    bool Advertencia,
    string Detalle);

/// <summary>Resultado completo de prueba previa transaccional (ROLLBACK) en Firebird.</summary>
public sealed record DryRunExecutionResult(
    bool Passed,
    bool Reachable,
    string SchemaName,
    string TargetTable,
    long FolioEvaluado,
    long CounterActual,
    long CounterSiguienteProyectado,
    bool FolioYaExiste,
    bool ClienteExisteEnCatalogo,
    bool ProductoExisteEnCatalogo,
    IReadOnlyList<DryRunCheckItem> Checks,
    string SummaryMessage);

/// <summary>Resultado de una operación CRUD confirmada sobre Firebird.</summary>
public sealed record TicketOperationResult(
    bool Success,
    long FolioAfectado,
    long NuevoCounterFolio,
    string TargetTable,
    TicketPesajeRecord? SavedTicket,
    string SummaryMessage,
    long? ModelSourceFolio = null,
    string DatabaseSummary = "");
