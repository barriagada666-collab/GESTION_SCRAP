namespace GestionScrap.Domain.ValueObjects;

/// <summary>
/// Utilidades de normalización y comparación segura de RUT chilenos
/// considerando variantes históricas con o sin dígito verificador y ceros iniciales.
/// </summary>
public static class RutChileno
{
    public static string Clean(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        Span<char> buffer = stackalloc char[raw.Length];
        int idx = 0;
        foreach (char ch in raw)
        {
            char upper = char.ToUpperInvariant(ch);
            if (char.IsAsciiDigit(upper) || upper == 'K')
            {
                buffer[idx++] = upper;
            }
        }
        return new string(buffer[..idx]);
    }

    /// <summary>
    /// Normaliza el cuerpo numérico sin ceros a la izquierda para comparaciones consistentes.
    /// Extrae el cuerpo antes del guión o separa el dígito verificador concatenado en RUT históricos.
    /// </summary>
    public static string NormalizeBody(string? raw) => ExtractBodyAndDv(raw).Body;

    public static bool Matches(string? left, string? right)
    {
        (string lBody, string lDv) = ExtractBodyAndDv(left);
        (string rBody, string rDv) = ExtractBodyAndDv(right);
        if (string.IsNullOrEmpty(lBody) || string.IsNullOrEmpty(rBody))
        {
            return false;
        }

        if (string.Equals(lBody, rBody, StringComparison.OrdinalIgnoreCase))
        {
            // Si ambos entregaron dígito verificador, deben coincidir exactamente
            return string.IsNullOrEmpty(lDv) || string.IsNullOrEmpty(rDv)
                || string.Equals(lDv, rDv, StringComparison.OrdinalIgnoreCase);
        }

        // Compatibilidad histórica cuando un sistema almacenó cuerpo+DV concatenados y el otro solo cuerpo
        string lFull = Clean(left).TrimStart('0');
        string rFull = Clean(right).TrimStart('0');
        if (lFull.Length == rFull.Length + 1 && lFull.StartsWith(rFull, StringComparison.Ordinal))
        {
            return string.Equals(lFull[^1..], ComputeDv(rFull), StringComparison.OrdinalIgnoreCase);
        }

        if (rFull.Length == lFull.Length + 1 && rFull.StartsWith(lFull, StringComparison.Ordinal))
        {
            return string.Equals(rFull[^1..], ComputeDv(lFull), StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    private static (string Body, string Dv) ExtractBodyAndDv(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (string.Empty, string.Empty);
        }

        string trimmed = raw.Trim().ToUpperInvariant();
        int dashIdx = trimmed.IndexOf('-');
        if (dashIdx > 0)
        {
            string b = Clean(trimmed[..dashIdx]).TrimStart('0');
            string d = Clean(trimmed[(dashIdx + 1)..]);
            return (b, d);
        }

        string cleaned = Clean(trimmed).TrimStart('0');
        if (cleaned.Length >= 8)
        {
            string candidateBody = cleaned[..^1];
            string candidateDv = cleaned[^1..];
            if (candidateDv == "K" || (cleaned.Length == 9 && string.Equals(candidateDv, ComputeDv(candidateBody), StringComparison.OrdinalIgnoreCase)))
            {
                return (candidateBody, candidateDv);
            }
        }

        return (cleaned, string.Empty);
    }

    /// <summary>
    /// Calcula el dígito verificador chileno (Módulo 11) para un cuerpo numérico válido.
    /// </summary>
    public static string ComputeDv(string? bodyDigits)
    {
        string body = Clean(bodyDigits).TrimStart('0');
        if (string.IsNullOrEmpty(body) || !body.All(char.IsAsciiDigit))
        {
            return string.Empty;
        }

        int sum = 0;
        int multiplier = 2;
        for (int i = body.Length - 1; i >= 0; i--)
        {
            sum += (body[i] - '0') * multiplier;
            multiplier = multiplier == 7 ? 2 : multiplier + 1;
        }

        int rem = 11 - (sum % 11);
        return rem switch
        {
            11 => "0",
            10 => "K",
            _ => rem.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
    }

    /// <summary>
    /// Valida sintaxis y dígito verificador chileno cuando se proporciona con guión o formato completo.
    /// </summary>
    public static (bool IsValid, string Body, string Dv, string Formatted, string Message) ValidateAndFormat(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (false, string.Empty, string.Empty, string.Empty, "El RUT es obligatorio.");
        }

        string trimmed = raw.Trim().ToUpperInvariant();
        string body;
        string? providedDv = null;

        int dashIdx = trimmed.IndexOf('-');
        if (dashIdx >= 0)
        {
            if (dashIdx == 0)
            {
                return (false, string.Empty, string.Empty, string.Empty, "Falta el cuerpo numérico del RUT antes del guión.");
            }

            body = Clean(trimmed[..dashIdx]).TrimStart('0');
            providedDv = Clean(trimmed[(dashIdx + 1)..]);
            if (string.IsNullOrEmpty(providedDv))
            {
                return (false, body, string.Empty, string.Empty, "Debe ingresar el dígito verificador después del guión.");
            }
        }
        else
        {
            string cleaned = Clean(trimmed).TrimStart('0');
            if (cleaned.Length < 2)
            {
                return (false, string.Empty, string.Empty, string.Empty, "El RUT ingresado es demasiado corto.");
            }

            body = cleaned[..^1];
            providedDv = cleaned[^1..];
        }

        if (body.Length < 6 || body.Length > 9 || !body.All(char.IsAsciiDigit))
        {
            return (false, string.Empty, string.Empty, string.Empty, "El cuerpo numérico del RUT debe tener entre 6 y 9 dígitos.");
        }

        string expectedDv = ComputeDv(body);
        if (!string.IsNullOrEmpty(providedDv) && !string.Equals(providedDv, expectedDv, StringComparison.OrdinalIgnoreCase))
        {
            return (false, body, expectedDv, $"{body}-{expectedDv}", $"Dígito verificador inválido para el RUT {body} (esperado: {expectedDv}).");
        }

        return (true, body, expectedDv, $"{body}-{expectedDv}", "RUT válido.");
    }
}
