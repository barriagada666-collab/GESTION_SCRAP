namespace GestionScrap.Domain.Entities;

/// <summary>
/// Modelo estandarizado para renderizado, previsualización e impresión/exportación PDF de Tickets de Pesaje Comercial.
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
    string TransportistaTexto,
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
    string FooterSistemaTexto);
