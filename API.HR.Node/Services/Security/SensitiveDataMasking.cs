namespace API.HR.Node.Services.Security;

/// <summary>
/// P0-Final (FC-03): response-level masking for Restricted-class personal data.
/// Complements <see cref="Logging.LogSanitizer"/> (which protects LOGS): these helpers
/// protect API RESPONSES shown to humans. Pure functions — deterministic and unit-tested.
/// </summary>
public static class SensitiveDataMasking
{
    /// <summary>
    /// National ID / unified number: reveal only the last 4 characters.
    /// </summary>
    public static string? MaskNationalId(string? nationalId)
    {
        if (string.IsNullOrWhiteSpace(nationalId))
        {
            return nationalId;
        }

        var value = nationalId.Trim();
        return value.Length <= 4
            ? new string('*', value.Length)
            : new string('*', value.Length - 4) + value[^4..];
    }

    /// <summary>Phone: reveal only the last 3 digits (Arabic-Indic digits are kept as-is).</summary>
    public static string? MaskPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return phone;
        }

        var value = phone.Trim();
        return value.Length <= 3
            ? new string('*', value.Length)
            : new string('*', value.Length - 3) + value[^3..];
    }

    /// <summary>IBAN / account number: reveal only the last 4 characters.</summary>
    public static string? MaskIban(string? iban)
    {
        if (string.IsNullOrWhiteSpace(iban))
        {
            return iban;
        }

        var value = iban.Trim();
        return value.Length <= 4
            ? new string('*', value.Length)
            : new string('*', value.Length - 4) + value[^4..];
    }

    /// <summary>
    /// MRZ (machine readable zone): contains name, document number and check digits —
    /// never return any of it to a caller that is not explicitly authorized for
    /// full document data.
    /// </summary>
    public static string? MaskMrz(string? mrz) =>
        string.IsNullOrWhiteSpace(mrz) ? mrz : "[REDACTED]";
}
