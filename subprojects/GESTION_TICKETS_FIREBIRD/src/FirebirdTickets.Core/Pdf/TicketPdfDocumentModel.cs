using System.Globalization;
using FirebirdTickets.Core.Models;

namespace FirebirdTickets.Core.Pdf;

/// <summary>
/// Modelo normalizado para el renderizado 1:1 en pantalla, impresión y exportación PDF del Ticket,
/// aplicando siempre RUT institucional Cambiaso 91.438.000-6 y opciones visibles configurables.
/// </summary>
public sealed record TicketPdfDocumentModel(
    long FolioNumero,
    string FolioTexto,
    string TipoPesajeTitulo,
    string EmpresaNombre,
    string BasculaEncabezado,
    string EstadoTexto,
    bool EsAnulado,
    bool EsEnTransito,
    string PatenteAcoplado,
    string ClienteTexto,
    string ProductoTexto,
    string ChoferTexto,
    string CantidadFardosTexto,
    string GuiaDespachoTexto,
    string OrigenDestinoTexto,
    string TablaFirebirdTexto,
    int PesoBrutoKg,
    int PesoTaraKg,
    int PesoNetoKg,
    string UnidadMedida,
    string EntradaFechaHora,
    string OperadorEntrada,
    string SalidaFechaHora,
    string OperadorSalida,
    string Observaciones,
    string EmitidoFechaHora,
    string FooterSistemaTexto,
    TicketDisplayOptions DisplayOptions)
{
    public static TicketPdfDocumentModel FromRecord(
        TicketPesajeRecord t,
        string? footerPrefix = null,
        TicketDisplayOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(t);

        string patenteFmt = string.IsNullOrWhiteSpace(t.Acoplado)
            ? t.Patente
            : $"{t.Patente} / {t.Acoplado}";
        if (string.IsNullOrWhiteSpace(patenteFmt))
        {
            patenteFmt = "-";
        }

        string cli = string.IsNullOrWhiteSpace(t.NombreCliente)
            ? (string.IsNullOrWhiteSpace(t.RutCliente) ? "-" : t.RutCliente)
            : $"{(string.IsNullOrWhiteSpace(t.RutCliente) ? t.RutClienteFormateado : t.RutCliente)} - {t.NombreCliente}";

        string prod = string.IsNullOrWhiteSpace(t.NombreProducto)
            ? (string.IsNullOrWhiteSpace(t.CodigoProducto) ? "-" : t.CodigoProducto)
            : $"{t.CodigoProducto} - {t.NombreProducto}";

        string chofer = string.IsNullOrWhiteSpace(t.NombreChofer)
            ? (string.IsNullOrWhiteSpace(t.CodigoChofer) ? "-" : t.CodigoChofer)
            : string.IsNullOrWhiteSpace(t.CodigoChofer)
                ? t.NombreChofer
                : $"{t.CodigoChofer} - {t.NombreChofer}";

        string ori = string.IsNullOrWhiteSpace(t.DescripcionOrigen) ? t.CodigoOrigen : t.DescripcionOrigen;
        string des = string.IsNullOrWhiteSpace(t.DescripcionDestino) ? t.CodigoDestino : t.DescripcionDestino;
        string ruta = string.IsNullOrWhiteSpace(ori) && string.IsNullOrWhiteSpace(des)
            ? "-"
            : $"{(string.IsNullOrWhiteSpace(ori) ? "-" : ori)} -> {(string.IsNullOrWhiteSpace(des) ? "-" : des)}";

        string fardosTxt = t.CantidadFardos > 0
            ? t.CantidadFardos.ToString("N0", CultureInfo.GetCultureInfo("es-CL"))
            : "-";

        string guiaTxt = string.IsNullOrWhiteSpace(t.GuiaDespacho) ? "-" : t.GuiaDespacho.Trim();
        string dirOrPlant = string.IsNullOrWhiteSpace(t.BasculaDireccion)
            ? t.Planta.ToShortTitle()
            : t.BasculaDireccion.Trim();
        string basculaEnc = $"{dirOrPlant} | RUT: {CorporateConstants.CompanyRut}";

        string emitido = DateTime.Now.ToString("dd-MM-yyyy HH:mm", CultureInfo.InvariantCulture);
        string sysTag = string.IsNullOrWhiteSpace(footerPrefix) ? "FirebirdDirecto" : footerPrefix.Trim();

        return new TicketPdfDocumentModel(
            t.Folio,
            t.FolioFormateado,
            FirebirdDomainExtensions.ToTipoPesajeTitle(t.TipoPesajeCodigo, t.TipoPesajeTitulo),
            CorporateConstants.CompanyName,
            basculaEnc,
            t.EstadoTexto,
            t.Anulado,
            t.StorageLocation == TicketStorageLocation.DbTransito,
            patenteFmt,
            cli,
            prod,
            chofer,
            fardosTxt,
            guiaTxt,
            ruta,
            t.TablaFirebirdTexto,
            t.PesoBrutoKg,
            t.PesoTaraKg,
            t.PesoNetoKg,
            string.IsNullOrWhiteSpace(t.UnidadMedida) ? "KG" : t.UnidadMedida.Trim(),
            t.FechaHoraIngresoTexto,
            string.IsNullOrWhiteSpace(t.OperadorIngreso) ? "-" : t.OperadorIngreso.Trim(),
            t.StorageLocation == TicketStorageLocation.DbTransito ? "Pendiente 2ª" : t.FechaHoraSalidaTexto,
            string.IsNullOrWhiteSpace(t.OperadorSalida) ? (string.IsNullOrWhiteSpace(t.OperadorIngreso) ? "-" : t.OperadorIngreso.Trim()) : t.OperadorSalida.Trim(),
            string.IsNullOrWhiteSpace(t.ObservacionCompleta) ? "-" : t.ObservacionCompleta,
            emitido,
            $"{sysTag} - N° Folio: {t.FolioFormateado} - Emitido {emitido}",
            (options ?? new TicketDisplayOptions()).Clone());
    }
}
