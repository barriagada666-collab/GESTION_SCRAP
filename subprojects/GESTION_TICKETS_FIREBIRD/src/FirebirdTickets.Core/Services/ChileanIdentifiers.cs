using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FirebirdTickets.Core.Models;

namespace FirebirdTickets.Core.Services;

/// <summary>Utilidades de normalización y validación para patentes chilenas, RUT, observaciones y truncado UTF-8 Firebird.</summary>
public static partial class ChileanIdentifiers
{
    [GeneratedRegex(@"[^A-Z0-9]", RegexOptions.Compiled)]
    private static partial Regex AlphanumericOnlyRegex();

    [GeneratedRegex(@"[^0-9K]", RegexOptions.Compiled)]
    private static partial Regex RutCharsRegex();

    [GeneratedRegex(@"GU[IÍ]A\s*[:#-]?\s*([0-9A-Z/-]{3,20})", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex GuiaRegex();

    [GeneratedRegex(@"(\d{1,5})\s*(?:FARDOS?|BULTOS?|SACOS?)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex FardosRegex();

    public static string NormalizePlate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        return AlphanumericOnlyRegex().Replace(raw.Trim().ToUpperInvariant(), string.Empty);
    }

    public static string FormatPlateDisplay(string? raw)
    {
        string norm = NormalizePlate(raw);
        if (norm.Length == 6)
        {
            return $"{norm[..2]}-{norm.Substring(2, 2)}-{norm[4..]}";
        }

        return norm;
    }

    public static string CleanRut(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        return RutCharsRegex().Replace(raw.Trim().ToUpperInvariant(), string.Empty);
    }

    public static string ExtractRutBody(string? raw)
    {
        string clean = CleanRut(raw);
        if (string.IsNullOrEmpty(clean))
        {
            return string.Empty;
        }

        // Si ya viene con guion explícito, tomamos exactamente lo anterior al guion
        int dash = raw!.LastIndexOf('-');
        if (dash > 0)
        {
            string beforeDash = RutCharsRegex().Replace(raw[..dash].ToUpperInvariant(), string.Empty);
            string bodyDigits = new([.. beforeDash.Where(char.IsDigit)]);
            return bodyDigits.TrimStart('0') is { Length: > 0 } nb ? nb : bodyDigits;
        }

        if (clean.Length >= 8)
        {
            string bodyCandidate = clean[..^1];
            string dvCandidate = clean[^1..];
            if (bodyCandidate.All(char.IsDigit) && ComputeRutDv(bodyCandidate) == dvCandidate)
            {
                return bodyCandidate.TrimStart('0') is { Length: > 0 } b ? b : bodyCandidate;
            }
        }

        string allDigits = new([.. clean.Where(char.IsDigit)]);
        return allDigits.TrimStart('0') is { Length: > 0 } res ? res : clean;
    }

    public static string ComputeRutDv(string bodyDigits)
    {
        string digits = new([.. (bodyDigits ?? string.Empty).Where(char.IsDigit)]);
        if (digits.Length == 0)
        {
            return string.Empty;
        }

        int sum = 0;
        int mult = 2;
        for (int i = digits.Length - 1; i >= 0; i--)
        {
            sum += (digits[i] - '0') * mult;
            mult = mult == 7 ? 2 : mult + 1;
        }

        int rem = 11 - (sum % 11);
        return rem switch
        {
            11 => "0",
            10 => "K",
            _ => rem.ToString(CultureInfo.InvariantCulture)
        };
    }

    public static string FormatRutWithDv(string? rawBodyOrFull, string? explicitDv = null)
    {
        string body = ExtractRutBody(rawBodyOrFull);
        if (string.IsNullOrEmpty(body))
        {
            return string.Empty;
        }

        string dv = !string.IsNullOrWhiteSpace(explicitDv)
            ? explicitDv.Trim().ToUpperInvariant()[..1]
            : ComputeRutDv(body);
        return $"{body}-{dv}";
    }

    /// <summary>Valida RUT chileno y retorna cuerpo numérico, dígito verificador esperado y texto formateado.</summary>
    public static (bool IsValid, string BodyDigits, string Dv, string Formatted, string ErrorMessage) ValidateRut(
        string? rawBodyOrFull,
        string? explicitDv = null)
    {
        string input = (rawBodyOrFull ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(input))
        {
            return (false, string.Empty, string.Empty, string.Empty, "El RUT es obligatorio.");
        }

        string body;
        string? suppliedDv = !string.IsNullOrWhiteSpace(explicitDv)
            ? RutCharsRegex().Replace(explicitDv.Trim().ToUpperInvariant(), string.Empty)
            : null;

        int dash = input.LastIndexOf('-');
        if (dash > 0)
        {
            string beforeDash = RutCharsRegex().Replace(input[..dash].ToUpperInvariant(), string.Empty);
            string afterDash = RutCharsRegex().Replace(input[(dash + 1)..].ToUpperInvariant(), string.Empty);
            body = new string([.. beforeDash.Where(char.IsDigit)]).TrimStart('0');
            if (string.IsNullOrWhiteSpace(suppliedDv) && afterDash.Length > 0)
            {
                suppliedDv = afterDash[..1];
            }
        }
        else if (!string.IsNullOrWhiteSpace(suppliedDv))
        {
            body = new string([.. CleanRut(input).Where(char.IsDigit)]).TrimStart('0');
        }
        else
        {
            body = ExtractRutBody(input);
            string clean = CleanRut(input);
            if (clean.Length > body.Length && clean.StartsWith(body, StringComparison.Ordinal))
            {
                suppliedDv = clean[^1..];
            }
        }

        if (string.IsNullOrEmpty(body) || body.Length < 5 || body.Length > 10 || !body.All(char.IsDigit))
        {
            return (false, string.Empty, string.Empty, string.Empty, "Ingrese un RUT numérico válido (5 a 10 dígitos).");
        }

        string expectedDv = ComputeRutDv(body);
        if (!string.IsNullOrWhiteSpace(suppliedDv) && !string.Equals(suppliedDv, expectedDv, StringComparison.OrdinalIgnoreCase))
        {
            return (false, body, expectedDv, $"{body}-{expectedDv}", $"El dígito verificador '{suppliedDv}' no corresponde al RUT {body} (esperado: {expectedDv}).");
        }

        return (true, body, expectedDv, $"{body}-{expectedDv}", string.Empty);
    }

    public static (string Guia, int Fardos) ParseObservationMetadata(string? obs1, string? obs2, string? explicitGuia, int netoinf)
    {
        string combined = $"{obs1} {obs2}".Trim();
        string guia = (explicitGuia ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(guia) && !string.IsNullOrEmpty(combined))
        {
            Match mGuia = GuiaRegex().Match(combined);
            if (mGuia.Success)
            {
                guia = mGuia.Groups[1].Value.Trim();
            }
        }

        int fardos = 0;
        if (!string.IsNullOrEmpty(combined))
        {
            Match mFardos = FardosRegex().Match(combined);
            if (mFardos.Success && int.TryParse(mFardos.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                fardos = parsed;
            }
        }

        if (fardos <= 0 && netoinf > 0 && netoinf <= 500)
        {
            fardos = netoinf;
        }

        return (guia, fardos);
    }

    public static string BuildObservacionWithFardos(string? baseObservacion, string? guia, int fardos)
    {
        string cleanObs = (baseObservacion ?? string.Empty).Trim();
        if (!string.IsNullOrEmpty(cleanObs))
        {
            if (fardos > 0)
            {
                if (FardosRegex().IsMatch(cleanObs))
                {
                    cleanObs = FardosRegex().Replace(cleanObs, $"{fardos} FARDOS");
                }
                else
                {
                    cleanObs = $"{cleanObs} / {fardos} FARDOS";
                }
            }

            if (!string.IsNullOrWhiteSpace(guia) && GuiaRegex().IsMatch(cleanObs))
            {
                cleanObs = GuiaRegex().Replace(cleanObs, $"GUIA {guia.Trim()}");
            }

            return cleanObs;
        }

        List<string> parts = [];
        if (!string.IsNullOrWhiteSpace(guia))
        {
            parts.Add($"GUIA {guia.Trim()}");
        }

        if (fardos > 0)
        {
            parts.Add($"{fardos} FARDOS");
        }

        return string.Join(" / ", parts);
    }

    public static string TruncateByUtf8Bytes(string? value, int maxBytes)
    {
        if (string.IsNullOrWhiteSpace(value) || maxBytes <= 0)
        {
            return string.Empty;
        }

        string trimmed = value.Trim();
        if (Encoding.UTF8.GetByteCount(trimmed) <= maxBytes)
        {
            return trimmed;
        }

        StringBuilder sb = new(trimmed.Length);
        int bytes = 0;
        foreach (Rune rune in trimmed.EnumerateRunes())
        {
            int runeBytes = rune.Utf8SequenceLength;
            if (bytes + runeBytes > maxBytes)
            {
                break;
            }

            sb.Append(rune);
            bytes += runeBytes;
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Normaliza texto a codificación Windows-1252 (usada por columnas heredadas CHARACTER SET NONE de WMDBSPC/BDE)
    /// reemplazando glifos fuera de CP1252 y truncando estrictamente a <paramref name="maxBytes"/> bytes (1 byte por carácter).
    /// </summary>
    public static string TruncateByWin1252Bytes(string? value, int maxBytes)
    {
        if (string.IsNullOrWhiteSpace(value) || maxBytes <= 0)
        {
            return string.Empty;
        }

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        string normalized = value.Trim()
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Replace('\u2013', '-')
            .Replace('\u2014', '-')
            .Replace('\u2018', '\'')
            .Replace('\u2019', '\'')
            .Replace('\u201C', '"')
            .Replace('\u201D', '"')
            .Replace('\u00A0', ' ');

        Encoding cp1252 = Encoding.GetEncoding(
            1252,
            new EncoderReplacementFallback(" "),
            new DecoderReplacementFallback(" "));

        byte[] encoded = cp1252.GetBytes(normalized);
        if (encoded.Length > maxBytes)
        {
            Array.Resize(ref encoded, maxBytes);
        }

        return cp1252.GetString(encoded).Trim();
    }
}

/// <summary>Construcción de borradores desde modelo, edición o blanco y validación previa a escritura en Firebird.</summary>
public static class TicketTemplateCloner
{
    public static TicketDraftInput BuildDraftFromModel(TicketPesajeRecord model, long nextFreeFolio, DateTime? nowOverride = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        DateTime now = nowOverride ?? DateTime.Now;
        TimeOnly nowTime = new(now.Hour, now.Minute);
        DateOnly today = DateOnly.FromDateTime(now);

        return new TicketDraftInput
        {
            Folio = Math.Max(1, nextFreeFolio),
            OriginalFolio = 0,
            OriginalLocation = model.SchemaKind == FirebirdSchemaKind.Pwarehouse
                ? TicketStorageLocation.Pwarehouse
                : TicketStorageLocation.DbPesajes,
            WriteMode = TicketWriteMode.CreateCompleted,
            AdvanceFolioCounterOnCreate = true,
            ModelSourceFolio = model.Folio,
            Patente = model.Patente,
            Acoplado = model.Acoplado,
            TipoPesajeCodigo = model.TipoPesajeCodigo > 0 ? model.TipoPesajeCodigo : 1,
            RutCliente = string.IsNullOrWhiteSpace(model.RutCliente) ? model.RutClienteFormateado : model.RutCliente,
            NombreCliente = model.NombreCliente,
            CodigoProducto = model.CodigoProducto,
            NombreProducto = model.NombreProducto,
            CodigoTransportista = model.CodigoTransportista,
            NombreTransportista = model.NombreTransportista,
            CodigoChofer = model.CodigoChofer,
            NombreChofer = model.NombreChofer,
            CodigoOrigen = model.CodigoOrigen,
            DescripcionOrigen = model.DescripcionOrigen,
            CodigoDestino = model.CodigoDestino,
            DescripcionDestino = model.DescripcionDestino,
            GuiaDespacho = model.GuiaDespacho,
            CantidadFardos = model.CantidadFardos,
            NetoInformadoKg = model.NetoInformadoKg,
            PesoBrutoKg = model.PesoBrutoKg,
            PesoTaraKg = model.PesoTaraKg,
            PesoNetoKg = Math.Abs(model.PesoBrutoKg - model.PesoTaraKg),
            FechaIngreso = today,
            HoraIngreso = nowTime,
            FechaSalida = today,
            HoraSalida = nowTime,
            UsuarioOperadorId = model.UsuarioSalidaId > 0 ? model.UsuarioSalidaId : model.UsuarioIngresoId,
            OperadorNombre = string.IsNullOrWhiteSpace(model.OperadorSalida) ? model.OperadorIngreso : model.OperadorSalida,
            Observacion1 = model.Observacion1,
            Observacion2 = string.Empty,
            Anulado = false,
            SyncCatalogsIfMissing = true
        };
    }

    public static TicketDraftInput BuildDraftForEdit(TicketPesajeRecord existing, bool completeTransit = false)
    {
        ArgumentNullException.ThrowIfNull(existing);
        bool isTransit = existing.StorageLocation == TicketStorageLocation.DbTransito;
        TicketWriteMode mode = completeTransit && isTransit
            ? TicketWriteMode.CompleteTransitToPesajes
            : TicketWriteMode.UpdateExisting;

        DateTime now = DateTime.Now;
        return new TicketDraftInput
        {
            Folio = existing.Folio,
            OriginalFolio = existing.Folio,
            OriginalLocation = existing.StorageLocation,
            WriteMode = mode,
            AdvanceFolioCounterOnCreate = false,
            ModelSourceFolio = null,
            Patente = existing.Patente,
            Acoplado = existing.Acoplado,
            TipoPesajeCodigo = existing.TipoPesajeCodigo > 0 ? existing.TipoPesajeCodigo : 1,
            RutCliente = string.IsNullOrWhiteSpace(existing.RutCliente) ? existing.RutClienteFormateado : existing.RutCliente,
            NombreCliente = existing.NombreCliente,
            CodigoProducto = existing.CodigoProducto,
            NombreProducto = existing.NombreProducto,
            CodigoTransportista = existing.CodigoTransportista,
            NombreTransportista = existing.NombreTransportista,
            CodigoChofer = existing.CodigoChofer,
            NombreChofer = existing.NombreChofer,
            CodigoOrigen = existing.CodigoOrigen,
            DescripcionOrigen = existing.DescripcionOrigen,
            CodigoDestino = existing.CodigoDestino,
            DescripcionDestino = existing.DescripcionDestino,
            GuiaDespacho = existing.GuiaDespacho,
            CantidadFardos = existing.CantidadFardos,
            NetoInformadoKg = existing.NetoInformadoKg,
            PesoBrutoKg = existing.PesoBrutoKg,
            PesoTaraKg = existing.PesoTaraKg,
            PesoNetoKg = completeTransit ? Math.Abs(existing.PesoBrutoKg - existing.PesoTaraKg) : existing.PesoNetoKg,
            FechaIngreso = existing.FechaIngreso,
            HoraIngreso = existing.HoraIngreso,
            FechaSalida = completeTransit ? DateOnly.FromDateTime(now) : existing.FechaSalida,
            HoraSalida = completeTransit ? new TimeOnly(now.Hour, now.Minute) : existing.HoraSalida,
            UsuarioOperadorId = existing.UsuarioSalidaId > 0 ? existing.UsuarioSalidaId : existing.UsuarioIngresoId,
            OperadorNombre = string.IsNullOrWhiteSpace(existing.OperadorSalida) ? existing.OperadorIngreso : existing.OperadorSalida,
            Observacion1 = existing.Observacion1,
            Observacion2 = existing.Observacion2,
            Anulado = existing.Anulado,
            SyncCatalogsIfMissing = true
        };
    }

    public static TicketDraftInput BuildBlankDraft(long nextFreeFolio, PlantCatalogBundle? catalogs = null, bool inTransit = false)
    {
        DateTime now = DateTime.Now;
        TimeOnly nowTime = new(now.Hour, now.Minute);
        DateOnly today = DateOnly.FromDateTime(now);
        CatalogUsuarioItem? firstUser = catalogs is { Usuarios.Count: > 0 } ? catalogs.Usuarios[0] : null;
        CatalogLugarItem? firstOrigin = catalogs is { Origenes.Count: > 0 } ? catalogs.Origenes[0] : null;
        CatalogLugarItem? firstDest = catalogs is { Destinos.Count: > 0 } ? catalogs.Destinos[0] : null;

        return new TicketDraftInput
        {
            Folio = Math.Max(1, nextFreeFolio),
            OriginalFolio = 0,
            WriteMode = inTransit ? TicketWriteMode.CreateInTransit : TicketWriteMode.CreateCompleted,
            AdvanceFolioCounterOnCreate = true,
            TipoPesajeCodigo = 1,
            FechaIngreso = today,
            HoraIngreso = nowTime,
            FechaSalida = today,
            HoraSalida = nowTime,
            UsuarioOperadorId = firstUser?.CodigoId ?? 0,
            OperadorNombre = firstUser?.Nombre ?? "OPERADOR",
            CodigoOrigen = firstOrigin?.Codigo ?? string.Empty,
            DescripcionOrigen = firstOrigin?.Descripcion ?? string.Empty,
            CodigoDestino = firstDest?.Codigo ?? string.Empty,
            DescripcionDestino = firstDest?.Descripcion ?? string.Empty,
            SyncCatalogsIfMissing = true
        };
    }

    public static List<string> ValidateDraft(TicketDraftInput draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        List<string> errors = [];

        if (draft.Folio <= 0)
        {
            errors.Add("El N° de Folio debe ser un entero positivo mayor a cero.");
        }

        if (string.IsNullOrWhiteSpace(ChileanIdentifiers.NormalizePlate(draft.Patente)))
        {
            errors.Add("La Patente del vehículo es obligatoria.");
        }

        if (string.IsNullOrWhiteSpace(draft.CodigoProducto))
        {
            errors.Add("Debe indicar o seleccionar un Producto / Material.");
        }

        if (draft.PesoBrutoKg < 0 || draft.PesoTaraKg < 0 || draft.PesoNetoKg < 0)
        {
            errors.Add("Los pesos Bruto, Tara y Neto no pueden ser negativos.");
        }

        bool isTransitOnly = draft.WriteMode == TicketWriteMode.CreateInTransit
            || (draft.WriteMode == TicketWriteMode.UpdateExisting && draft.OriginalLocation == TicketStorageLocation.DbTransito);

        if (!isTransitOnly && draft.PesoBrutoKg <= 0 && draft.PesoTaraKg <= 0 && draft.PesoNetoKg <= 0)
        {
            errors.Add("Un ticket completado debe registrar al menos el peso Bruto o Neto mayor a 0 kg.");
        }

        if (isTransitOnly && draft.PesoBrutoKg <= 0 && draft.PesoTaraKg <= 0)
        {
            errors.Add("Un ticket en tránsito (1ª medición) requiere Bruto o Tara inicial mayor a 0 kg.");
        }

        if (draft.FechaSalida < draft.FechaIngreso)
        {
            errors.Add("La fecha de salida no puede ser anterior a la fecha de ingreso.");
        }

        return errors;
    }

    public static TicketPesajeRecord ToPreviewRecord(
        TicketDraftInput draft,
        PlantKind plant,
        FirebirdSchemaKind schemaKind,
        BasculaHeaderInfo? bascula)
    {
        ArgumentNullException.ThrowIfNull(draft);
        TicketStorageLocation loc = draft.WriteMode == TicketWriteMode.CreateInTransit
            ? TicketStorageLocation.DbTransito
            : draft.WriteMode == TicketWriteMode.UpdateExisting
                ? draft.OriginalLocation
                : schemaKind == FirebirdSchemaKind.Pwarehouse
                    ? TicketStorageLocation.Pwarehouse
                    : TicketStorageLocation.DbPesajes;

        int calcNet = loc == TicketStorageLocation.DbTransito
            ? 0
            : (draft.PesoNetoKg > 0 ? draft.PesoNetoKg : Math.Abs(draft.PesoBrutoKg - draft.PesoTaraKg));

        string rutBody = ChileanIdentifiers.ExtractRutBody(draft.RutCliente);
        string rutFmt = ChileanIdentifiers.FormatRutWithDv(rutBody);
        string finalObs1 = ChileanIdentifiers.BuildObservacionWithFardos(draft.Observacion1, draft.GuiaDespacho, draft.CantidadFardos);

        return new TicketPesajeRecord
        {
            Planta = plant,
            SchemaKind = schemaKind,
            StorageLocation = loc,
            Folio = draft.Folio,
            TipoPesajeCodigo = draft.TipoPesajeCodigo,
            TipoPesajeTitulo = FirebirdDomainExtensions.ToTipoPesajeTitle(draft.TipoPesajeCodigo),
            Patente = ChileanIdentifiers.NormalizePlate(draft.Patente),
            Acoplado = ChileanIdentifiers.NormalizePlate(draft.Acoplado),
            RutCliente = rutBody,
            RutClienteFormateado = rutFmt,
            NombreCliente = draft.NombreCliente.Trim(),
            CodigoProducto = draft.CodigoProducto.Trim().ToUpperInvariant(),
            NombreProducto = draft.NombreProducto.Trim(),
            UnidadMedida = "KG",
            CodigoTransportista = draft.CodigoTransportista.Trim(),
            NombreTransportista = draft.NombreTransportista.Trim(),
            CodigoChofer = draft.CodigoChofer.Trim(),
            NombreChofer = draft.NombreChofer.Trim(),
            CodigoOrigen = draft.CodigoOrigen.Trim(),
            DescripcionOrigen = draft.DescripcionOrigen.Trim(),
            CodigoDestino = draft.CodigoDestino.Trim(),
            DescripcionDestino = draft.DescripcionDestino.Trim(),
            GuiaDespacho = draft.GuiaDespacho.Trim(),
            CantidadFardos = draft.CantidadFardos,
            NetoInformadoKg = draft.NetoInformadoKg,
            PesoBrutoKg = draft.PesoBrutoKg,
            PesoTaraKg = draft.PesoTaraKg,
            PesoNetoKg = calcNet,
            FechaIngreso = draft.FechaIngreso,
            HoraIngreso = draft.HoraIngreso,
            FechaSalida = draft.FechaSalida,
            HoraSalida = draft.HoraSalida,
            UsuarioIngresoId = draft.UsuarioOperadorId,
            OperadorIngreso = string.IsNullOrWhiteSpace(draft.OperadorNombre) ? "OPERADOR" : draft.OperadorNombre.Trim(),
            UsuarioSalidaId = draft.UsuarioOperadorId,
            OperadorSalida = string.IsNullOrWhiteSpace(draft.OperadorNombre) ? "OPERADOR" : draft.OperadorNombre.Trim(),
            BasculaNombre = bascula?.EmpresaNombre ?? "CAMBIASO HNOS S.A.C",
            BasculaDireccion = bascula?.DireccionBascula ?? string.Empty,
            BasculaRut = bascula?.RutEmpresa ?? "1",
            Observacion1 = finalObs1,
            Observacion2 = draft.Observacion2.Trim(),
            Anulado = draft.Anulado
        };
    }
}
