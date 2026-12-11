using System.Text;
using System.Text.RegularExpressions;

namespace API.HR.Node.Services.Logging;

/// <summary>
/// P0-09: neutralises values before they are written to logs or activity trails.
/// <list type="bullet">
/// <item><see cref="ForLog"/>: log-injection prevention (CR/LF and other control
/// characters cannot forge new log lines) and length bounding.</item>
/// <item><see cref="RedactIdentifiers"/>: masks national IDs, passport/account numbers,
/// phone numbers (6+ digit runs, Latin and Arabic-Indic), IBANs and e-mail addresses.</item>
/// </list>
/// </summary>
public static partial class LogSanitizer
{
    [GeneratedRegex(@"[0-9٠-٩۰-۹]{6,}", RegexOptions.CultureInvariant)]
    private static partial Regex LongDigitRun();

    [GeneratedRegex(@"\b[A-Z]{2}[0-9]{2}[A-Z0-9]{10,30}\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Iban();

    [GeneratedRegex(@"[^\s@]+@[^\s@]+\.[^\s@]+", RegexOptions.CultureInvariant)]
    private static partial Regex Email();

    private const char LineSeparator = (char)0x2028;
    private const char ParagraphSeparator = (char)0x2029;

    public static string? ForLog(string? value, int maxLength = 512)
    {
        if (value is null)
        {
            return null;
        }

        var builder = new StringBuilder(Math.Min(value.Length, maxLength) + 8);
        foreach (var ch in value)
        {
            if (builder.Length >= maxLength)
            {
                builder.Append('…');
                break;
            }

            switch (ch)
            {
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                case LineSeparator:
                case ParagraphSeparator:
                    builder.Append('?');
                    break;
                default:
                    builder.Append(char.IsControl(ch) ? '?' : ch);
                    break;
            }
        }

        return builder.ToString();
    }

    /// <summary>"ahmed@bank.example" becomes "a***@bank.example" (domain kept for investigation).</summary>
    public static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return "-";
        var at = email.IndexOf('@');
        return at <= 0 ? MaskTail(email) : email[0] + "***" + email[at..];
    }

    /// <summary>Keeps only the last <paramref name="visible"/> characters: "A60275642" becomes "*****5642".</summary>
    public static string MaskTail(string? value, int visible = 4)
    {
        if (string.IsNullOrWhiteSpace(value)) return "-";
        var v = value.Trim();
        return v.Length <= visible ? new string('*', v.Length) : new string('*', v.Length - visible) + v[^visible..];
    }

    /// <summary>Non-reversible short fingerprint of a secret (tokens, links), for correlation only.</summary>
    public static string Fingerprint(string? secret)
    {
        if (string.IsNullOrEmpty(secret)) return "-";
        var hash = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(secret));
        return "sha256:" + Convert.ToHexString(hash, 0, 6).ToLowerInvariant();
    }

    public static string? RedactIdentifiers(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        var redacted = Iban().Replace(value, "[REDACTED]");
        redacted = LongDigitRun().Replace(redacted, "[REDACTED]");
        redacted = Email().Replace(redacted, "[EMAIL]");
        return redacted;
    }
}
