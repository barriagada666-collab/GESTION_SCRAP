namespace GestionScrap.Domain.Entities;

/// <summary>
/// Configuración persistente de secciones y campos visibles al previsualizar, imprimir y exportar Tickets PDF.
/// </summary>
public sealed class TicketDisplayOptions
{
    public bool MostrarPatenteAcoplado { get; set; } = true;
    public bool MostrarCliente { get; set; } = true;
    public bool MostrarProducto { get; set; } = true;
    public bool MostrarFardos { get; set; } = true;
    public bool MostrarGuia { get; set; } = true;
    public bool MostrarRuta { get; set; } = true;
    public bool MostrarChofer { get; set; } = true;
    public bool MostrarBascula { get; set; } = true;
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

    public static TicketDisplayOptions CreateAllVisible() => new();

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
        MostrarObservaciones = false,
        MostrarFirmas = true
    };
}

/// <summary>
/// Modelo estandarizado para renderizado, previsualización e impresión/exportación PDF de Tickets de Pesaje Comercial
/// (sin campo Transportista, con Fardos/Guía lado a lado, pesos en columna y RUT corporativo 91.438.000-6).
/// </summary>
public sealed record TicketPesajePdfModel(
    long PesajeId,
    long FolioNumero,
    string FolioTexto,
    string TipoPesajeTitulo,
    string EmpresaNombre,
    string PlantaEncabezado,
    string EstadoTexto,
    bool EsAnulado,
    bool EsPendienteSegunda,
    string PatenteAcoplado,
    string ClienteTexto,
    string ProductoTexto,
    string ChoferTexto,
    string CantidadFardosTexto,
    string GuiaDespachoTexto,
    string OrigenDestinoTexto,
    string BasculaTexto,
    string OrdenErpTexto,
    int PesoBrutoKg,
    int PesoTaraKg,
    int PesoNetoKg,
    string UnidadMedida,
    int? PrimeraMedicionKg,
    string EntradaFechaHora,
    string OperadorEntrada,
    string SalidaFechaHora,
    string OperadorSalida,
    string Observaciones,
    string EmitidoFechaHora,
    string FooterSistemaTexto,
    TicketDisplayOptions? DisplayOptions = null)
{
    public TicketDisplayOptions EffectiveDisplayOptions => DisplayOptions ?? TicketDisplayOptions.CreateAllVisible();
}
