using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace API.HR.Node.Services.Audit;

/// <summary>
/// P0-Final (FC-08): tamper-evident hash chaining for the user-activity audit trail.
///
/// Every event written to an activity-<day>.jsonl file is wrapped as
/// <c>{"v":1,"seq":n,"prevHash":…,"entryHash":…,"event":{…}}</c> where
/// <c>entryHash = SHA-256(prevHash ‖ canonical(event-json))</c> and the first entry of
/// each day chains from a public genesis value. Any later modification, deletion,
/// reordering or insertion of a line breaks the chain and is detected by
/// <see cref="VerifyDay"/> — the log becomes tamper-EVIDENT (detection), which is what
/// an append-only trail on a server filesystem can honestly guarantee; prevention
/// additionally relies on filesystem ACLs (documented in the P0-Final audit doc).
///
/// Historical lines written before chaining (bare event JSON, no wrapper) are never
/// rewritten or deleted; the verifier reports them as <see cref="LegacyLines"/>.
/// </summary>
public static class ActivityLogChain
{
    public const int WrapperVersion = 1;
    public const string GenesisPrefix = "API.HR.Node.ActivityLog.v1:";

    public static string GenesisHash(string day) => Sha256Hex(GenesisPrefix + day);

    public static string ComputeEntryHash(string prevHash, string canonicalEventJson) =>
        Sha256Hex(prevHash + "\n" + canonicalEventJson);

    public static string Sha256Hex(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    /// <summary>Chains one event on top of the given state and returns the new state.</summary>
    public static DayChainState Append(DayChainState state, string canonicalEventJson)
    {
        var seq = state.LastSequence + 1;
        var entryHash = ComputeEntryHash(state.LastHash, canonicalEventJson);
        return new DayChainState(seq, entryHash);
    }

    public static string WrapLine(long seq, string prevHash, string entryHash, string canonicalEventJson) =>
        $"{{\"v\":{WrapperVersion},\"seq\":{seq},\"prevHash\":\"{prevHash}\",\"entryHash\":\"{entryHash}\",\"event\":{canonicalEventJson}}}";

    public static bool TryUnwrap(string line, JsonSerializerOptions jsonOptions, out ChainedLine? chained)
    {
        chained = null;
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(line);
            if (!doc.RootElement.TryGetProperty("v", out var v) ||
                v.GetInt32() != WrapperVersion ||
                !doc.RootElement.TryGetProperty("seq", out _) ||
                !doc.RootElement.TryGetProperty("prevHash", out _) ||
                !doc.RootElement.TryGetProperty("entryHash", out _) ||
                !doc.RootElement.TryGetProperty("event", out var evt))
            {
                return false; // legacy bare-event line
            }

            chained = new ChainedLine(
                doc.RootElement.GetProperty("seq").GetInt64(),
                doc.RootElement.GetProperty("prevHash").GetString() ?? string.Empty,
                doc.RootElement.GetProperty("entryHash").GetString() ?? string.Empty,
                evt.GetRawText());
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Verifies every chained line of one day's file. Legacy (pre-chaining) lines are
    /// counted but cannot be validated. Fails at the first broken link.
    /// </summary>
    public static AuditLogDayVerification VerifyDay(string day, IEnumerable<string> lines, JsonSerializerOptions jsonOptions)
    {
        var state = new DayChainState(0, GenesisHash(day));
        long chained = 0;
        long legacy = 0;
        long? firstBrokenSequence = null;

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (!TryUnwrap(line, jsonOptions, out var wrapped) || wrapped is null)
            {
                legacy++;
                continue;
            }

            chained++;
            if (firstBrokenSequence is not null)
            {
                continue; // chain already broken; keep counting
            }

            var expectedSeq = state.LastSequence + 1;
            var expectedHash = ComputeEntryHash(state.LastHash, wrapped.EventJson);
            if (wrapped.Sequence != expectedSeq ||
                !string.Equals(wrapped.PrevHash, state.LastHash, StringComparison.Ordinal) ||
                !string.Equals(wrapped.EntryHash, expectedHash, StringComparison.Ordinal))
            {
                firstBrokenSequence = wrapped.Sequence;
                continue;
            }

            state = new DayChainState(wrapped.Sequence, wrapped.EntryHash);
        }

        return new AuditLogDayVerification(day, chained, legacy, firstBrokenSequence);
    }
}

public sealed record DayChainState(long LastSequence, string LastHash);

public sealed record ChainedLine(long Sequence, string PrevHash, string EntryHash, string EventJson);

public sealed record AuditLogDayVerification(
    string Day,
    long ChainedLines,
    long LegacyLines,
    long? FirstBrokenSequence)
{
    public bool IsValid => FirstBrokenSequence is null && ChainedLines > 0;
}
