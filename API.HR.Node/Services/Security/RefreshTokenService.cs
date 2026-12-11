using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using API.HR.Node.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace API.HR.Node.Services.Security;

/// <summary>Session/refresh-token lifetimes (section "Authentication:Sessions").</summary>
public sealed class ApiSessionOptions
{
    public const string SectionName = "Authentication:Sessions";

    /// <summary>Idle limit: a refresh token not used within this period expires.</summary>
    public TimeSpan RefreshTokenIdleLifetime { get; set; } = TimeSpan.FromDays(7);

    /// <summary>Absolute limit: a session (token family) ends after this, however often it refreshes.</summary>
    public TimeSpan SessionAbsoluteLifetime { get; set; } = TimeSpan.FromDays(30);

    /// <summary>How long an "is this session still active" answer may be cached.</summary>
    public TimeSpan SessionCheckCacheDuration { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Consumed/revoked token rows are kept this long for forensics, then pruned.</summary>
    public TimeSpan RetainUsedTokensFor { get; set; } = TimeSpan.FromDays(90);

    /// <summary>Validation used with ValidateOnStart.</summary>
    public bool IsValid(out string? error)
    {
        error = null;
        if (RefreshTokenIdleLifetime <= TimeSpan.Zero) error = "RefreshTokenIdleLifetime must be positive.";
        else if (SessionAbsoluteLifetime < RefreshTokenIdleLifetime) error = "SessionAbsoluteLifetime must be >= RefreshTokenIdleLifetime.";
        else if (SessionAbsoluteLifetime > TimeSpan.FromDays(90)) error = "SessionAbsoluteLifetime must not exceed 90 days.";
        return error is null;
    }
}

public static class SessionClaimTypes
{
    /// <summary>Session (token family) id carried by access tokens issued through the token API.</summary>
    public const string SessionId = "hr_sid";
}

public enum RefreshOutcome
{
    Success,
    /// <summary>Unknown, malformed, expired or otherwise unusable token.</summary>
    Invalid,
    /// <summary>An already-used token was presented again: the family has been revoked.</summary>
    ReplayDetected,
    /// <summary>The session was revoked (logout, force-logout, device unbound, stamp change, lockout).</summary>
    Revoked
}

public sealed record RefreshRotationResult(
    RefreshOutcome Outcome,
    ApplicationUser? User = null,
    string? NewRefreshToken = null,
    Guid? FamilyId = null,
    string? DeviceId = null,
    string? FailureReason = null);

public sealed record IssuedRefreshToken(string Token, Guid FamilyId, DateTimeOffset ExpiresAt);

public interface IRefreshTokenService
{
    /// <summary>Starts a new session (token family) for a fresh login.</summary>
    Task<IssuedRefreshToken> IssueNewSessionAsync(ApplicationUser user, string? deviceId, string? ipAddress, CancellationToken ct = default);

    /// <summary>
    /// Consumes <paramref name="presentedToken"/> and issues its successor (rotation).
    /// Detects replay and revokes the whole family when an already-consumed token is reused.
    /// </summary>
    Task<RefreshRotationResult> RotateAsync(string presentedToken, string? ipAddress, CancellationToken ct = default);

    /// <summary>
    /// Accepts a pre-P0 (DataProtection) refresh token exactly once: its hash is recorded
    /// as consumed (so a second use is detected as replay) and a tracked session is started.
    /// The caller must already have validated the legacy token (signature, expiry, stamp).
    /// </summary>
    Task<RefreshRotationResult> ExchangeLegacyTokenAsync(ApplicationUser user, string legacyToken, string? deviceId, string? ipAddress, CancellationToken ct = default);

    /// <summary>Revokes the session that <paramref name="presentedToken"/> belongs to (logout on one device).</summary>
    Task<bool> RevokeByTokenAsync(string presentedToken, string reason, CancellationToken ct = default);

    Task<int> RevokeFamilyAsync(Guid familyId, string reason, CancellationToken ct = default);

    /// <summary>Global logout: every session of the user.</summary>
    Task<int> RevokeAllForUserAsync(string userId, string reason, CancellationToken ct = default);

    /// <summary>Sessions bound to one device (device unbound / lost).</summary>
    Task<int> RevokeDeviceSessionsAsync(string userId, string deviceId, string reason, CancellationToken ct = default);

    /// <summary>True while the session can still be used (checked for every bearer request).</summary>
    Task<bool> IsSessionActiveAsync(Guid familyId, CancellationToken ct = default);

    /// <summary>
    /// P0-Final (FC-07): authoritative session check that BYPASSES the short-lived
    /// in-memory cache. Reserved for sensitive operations (bulk imports, data exports,
    /// permission changes) where a cached "active" answer must never accept a session
    /// that was just revoked. Costs one indexed DB query per call.
    /// </summary>
    Task<bool> IsSessionActiveUncachedAsync(Guid familyId, CancellationToken ct = default);

    /// <summary>Deletes expired and long-used token rows (retention).</summary>
    Task<int> PruneAsync(CancellationToken ct = default);
}

/// <summary>
/// P0-04: server-side refresh tokens with rotation, replay detection, family
/// revocation, hashing at rest, device binding and absolute/idle lifetimes.
/// Tokens are 256-bit random values (base64url); only their SHA-256 is stored.
/// </summary>
public sealed class RefreshTokenService(
    ApplicationDbContext db,
    TimeProvider timeProvider,
    IMemoryCache cache,
    IOptions<ApiSessionOptions> options,
    ILogger<RefreshTokenService> logger) : IRefreshTokenService
{
    private const int TokenBytes = 32;
    private readonly ApiSessionOptions _options = options.Value;

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    public static string HashStamp(string? securityStamp) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(securityStamp ?? string.Empty))).ToLowerInvariant();

    private static string NewToken() =>
        Base64UrlEncode(RandomNumberGenerator.GetBytes(TokenBytes));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string CacheKey(Guid familyId) => $"hr-session-active:{familyId:N}";

    public async Task<IssuedRefreshToken> IssueNewSessionAsync(ApplicationUser user, string? deviceId, string? ipAddress, CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow();
        var familyId = Guid.NewGuid();
        var token = NewToken();
        var record = new UserRefreshToken
        {
            UserId = user.Id,
            FamilyId = familyId,
            TokenHash = HashToken(token),
            DeviceId = Truncate(deviceId, 256),
            CreatedAt = now,
            ExpiresAt = now.Add(_options.RefreshTokenIdleLifetime),
            FamilyExpiresAt = now.Add(_options.SessionAbsoluteLifetime),
            SecurityStampHash = HashStamp(user.SecurityStamp),
            CreatedByIp = Truncate(ipAddress, 64)
        };

        db.UserRefreshTokens.Add(record);
        await db.SaveChangesAsync(ct);
        return new IssuedRefreshToken(token, familyId, record.ExpiresAt);
    }

    public async Task<RefreshRotationResult> RotateAsync(string presentedToken, string? ipAddress, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(presentedToken) || presentedToken.Length > 512)
        {
            return new RefreshRotationResult(RefreshOutcome.Invalid, FailureReason: "Malformed");
        }

        var now = timeProvider.GetUtcNow();
        var hash = HashToken(presentedToken.Trim());
        var record = await db.UserRefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (record is null)
        {
            return new RefreshRotationResult(RefreshOutcome.Invalid, FailureReason: "UnknownToken");
        }

        if (record.RevokedAt is not null)
        {
            return new RefreshRotationResult(RefreshOutcome.Revoked, FamilyId: record.FamilyId, FailureReason: record.RevocationReason ?? "Revoked");
        }

        if (record.ConsumedAt is not null)
        {
            // Reuse of a rotated token: either the legitimate client or an attacker holds
            // a stolen copy. We cannot tell which, so the whole session ends (OWASP / RFC 9700).
            var revoked = await RevokeFamilyAsync(record.FamilyId, "ReplayDetected", ct);
            logger.LogWarning(
                "Refresh token replay detected for user {UserId}, session {FamilyId}; {Count} token(s) revoked.",
                record.UserId, record.FamilyId, revoked);
            return new RefreshRotationResult(RefreshOutcome.ReplayDetected, FamilyId: record.FamilyId, FailureReason: "ReplayDetected");
        }

        if (now >= record.ExpiresAt || now >= record.FamilyExpiresAt)
        {
            return new RefreshRotationResult(RefreshOutcome.Invalid, FamilyId: record.FamilyId, FailureReason: "Expired");
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == record.UserId, ct);
        var sessionProblem = user is null ? "UserNotFound" : await GetSessionProblemAsync(user, record, now, ct);
        if (sessionProblem is not null)
        {
            await RevokeFamilyAsync(record.FamilyId, sessionProblem, ct);
            return new RefreshRotationResult(RefreshOutcome.Revoked, FamilyId: record.FamilyId, FailureReason: sessionProblem);
        }

        // Consume atomically: the ConcurrencyStamp check makes exactly one of two
        // simultaneous refreshes win; the loser sees a concurrency failure = replay.
        record.ConsumedAt = now;
        record.ConcurrencyStamp = Guid.NewGuid();

        var successorToken = NewToken();
        var successor = new UserRefreshToken
        {
            UserId = record.UserId,
            FamilyId = record.FamilyId,
            TokenHash = HashToken(successorToken),
            DeviceId = record.DeviceId,
            CreatedAt = now,
            ExpiresAt = Min(now.Add(_options.RefreshTokenIdleLifetime), record.FamilyExpiresAt),
            FamilyExpiresAt = record.FamilyExpiresAt,
            SecurityStampHash = record.SecurityStampHash,
            CreatedByIp = Truncate(ipAddress, 64)
        };
        db.UserRefreshTokens.Add(successor);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            var revoked = await RevokeFamilyAsync(record.FamilyId, "ConcurrentReuse", ct);
            logger.LogWarning(
                "Concurrent use of one refresh token for user {UserId}, session {FamilyId}; treated as replay, {Count} token(s) revoked.",
                record.UserId, record.FamilyId, revoked);
            return new RefreshRotationResult(RefreshOutcome.ReplayDetected, FamilyId: record.FamilyId, FailureReason: "ConcurrentReuse");
        }

        return new RefreshRotationResult(RefreshOutcome.Success, user, successorToken, record.FamilyId, record.DeviceId);
    }

    public async Task<RefreshRotationResult> ExchangeLegacyTokenAsync(ApplicationUser user, string legacyToken, string? deviceId, string? ipAddress, CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow();

        // Explicit single-use check (the unique TokenHash index is the race-time backstop).
        var legacyHash = HashToken(legacyToken.Trim());
        var previousFamily = await db.UserRefreshTokens
            .Where(t => t.TokenHash == legacyHash)
            .Select(t => (Guid?)t.FamilyId)
            .FirstOrDefaultAsync(ct);
        if (previousFamily is { } usedFamily)
        {
            await RevokeFamilyAsync(usedFamily, "ReplayDetected", ct);
            logger.LogWarning("Legacy refresh token reused for user {UserId}; session {FamilyId} revoked.", user.Id, usedFamily);
            return new RefreshRotationResult(RefreshOutcome.ReplayDetected, FamilyId: usedFamily, FailureReason: "ReplayDetected");
        }

        var familyId = Guid.NewGuid();
        var legacy = new UserRefreshToken
        {
            UserId = user.Id,
            FamilyId = familyId,
            TokenHash = HashToken(legacyToken.Trim()),
            DeviceId = Truncate(deviceId, 256),
            CreatedAt = now,
            ExpiresAt = now,
            FamilyExpiresAt = now.Add(_options.SessionAbsoluteLifetime),
            ConsumedAt = now,
            SecurityStampHash = HashStamp(user.SecurityStamp),
            CreatedByIp = Truncate(ipAddress, 64)
        };

        var successorToken = NewToken();
        var successor = new UserRefreshToken
        {
            UserId = user.Id,
            FamilyId = familyId,
            TokenHash = HashToken(successorToken),
            DeviceId = legacy.DeviceId,
            CreatedAt = now,
            ExpiresAt = now.Add(_options.RefreshTokenIdleLifetime),
            FamilyExpiresAt = legacy.FamilyExpiresAt,
            SecurityStampHash = legacy.SecurityStampHash,
            CreatedByIp = legacy.CreatedByIp
        };

        db.UserRefreshTokens.AddRange(legacy, successor);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Unique TokenHash: the same legacy token was exchanged concurrently = replay.
            db.ChangeTracker.Clear();
            var hash = HashToken(legacyToken.Trim());
            var winnerFamily = await db.UserRefreshTokens.Where(t => t.TokenHash == hash).Select(t => (Guid?)t.FamilyId).FirstOrDefaultAsync(ct);
            if (winnerFamily is { } wf)
            {
                await RevokeFamilyAsync(wf, "ReplayDetected", ct);
            }
            return new RefreshRotationResult(RefreshOutcome.ReplayDetected, FamilyId: winnerFamily, FailureReason: "ReplayDetected");
        }

        logger.LogInformation("Legacy refresh token exchanged for tracked session {FamilyId} (user {UserId}).", familyId, user.Id);
        return new RefreshRotationResult(RefreshOutcome.Success, user, successorToken, familyId, legacy.DeviceId);
    }

    /// <summary>Why the session can no longer be used, or null when it is fine.</summary>
    private async Task<string?> GetSessionProblemAsync(ApplicationUser user, UserRefreshToken record, DateTimeOffset now, CancellationToken ct)
    {
        if (!string.Equals(HashStamp(user.SecurityStamp), record.SecurityStampHash, StringComparison.Ordinal))
        {
            return "SecurityStampChanged";
        }

        if (user.LockoutEnabled && user.LockoutEnd is { } lockoutEnd && lockoutEnd > now)
        {
            return "AccountLocked";
        }

        if (!string.IsNullOrWhiteSpace(record.DeviceId))
        {
            var deviceActive = await db.UserDevices.AnyAsync(
                d => d.UserId == user.Id && d.DeviceId == record.DeviceId && d.IsActive, ct);
            if (!deviceActive)
            {
                return "DeviceUnbound";
            }
        }

        return null;
    }

    public async Task<bool> RevokeByTokenAsync(string presentedToken, string reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(presentedToken) || presentedToken.Length > 512)
        {
            return false;
        }

        var hash = HashToken(presentedToken.Trim());
        var familyId = await db.UserRefreshTokens
            .Where(t => t.TokenHash == hash)
            .Select(t => (Guid?)t.FamilyId)
            .FirstOrDefaultAsync(ct);

        if (familyId is null)
        {
            return false;
        }

        await RevokeFamilyAsync(familyId.Value, reason, ct);
        return true;
    }

    public async Task<int> RevokeFamilyAsync(Guid familyId, string reason, CancellationToken ct = default)
    {
        var tokens = await db.UserRefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ToListAsync(ct);
        return await RevokeAsync(tokens, reason, ct);
    }

    public async Task<int> RevokeAllForUserAsync(string userId, string reason, CancellationToken ct = default)
    {
        var tokens = await db.UserRefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(ct);
        return await RevokeAsync(tokens, reason, ct);
    }

    public async Task<int> RevokeDeviceSessionsAsync(string userId, string deviceId, string reason, CancellationToken ct = default)
    {
        var tokens = await db.UserRefreshTokens
            .Where(t => t.UserId == userId && t.DeviceId == deviceId && t.RevokedAt == null)
            .ToListAsync(ct);
        return await RevokeAsync(tokens, reason, ct);
    }

    private async Task<int> RevokeAsync(List<UserRefreshToken> tokens, string reason, CancellationToken ct)
    {
        if (tokens.Count == 0)
        {
            return 0;
        }

        var now = timeProvider.GetUtcNow();
        foreach (var token in tokens)
        {
            token.RevokedAt = now;
            token.RevocationReason = Truncate(reason, 64);
            token.ConcurrencyStamp = Guid.NewGuid();
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A row changed underneath (concurrent rotation). Reload and revoke what is left:
            // revocation must never be lost.
            db.ChangeTracker.Clear();
            var ids = tokens.Select(t => t.Id).ToList();
            var fresh = await db.UserRefreshTokens.Where(t => ids.Contains(t.Id) && t.RevokedAt == null).ToListAsync(ct);
            foreach (var token in fresh)
            {
                token.RevokedAt = now;
                token.RevocationReason = Truncate(reason, 64);
                token.ConcurrencyStamp = Guid.NewGuid();
            }
            await db.SaveChangesAsync(ct);
        }

        foreach (var familyId in tokens.Select(t => t.FamilyId).Distinct())
        {
            cache.Remove(CacheKey(familyId));
        }

        return tokens.Count;
    }

    public async Task<bool> IsSessionActiveAsync(Guid familyId, CancellationToken ct = default)
    {
        if (cache.TryGetValue(CacheKey(familyId), out bool cached))
        {
            return cached;
        }

        var active = await CheckSessionInDatabaseAsync(familyId, ct);
        cache.Set(CacheKey(familyId), active, _options.SessionCheckCacheDuration);
        return active;
    }

    public Task<bool> IsSessionActiveUncachedAsync(Guid familyId, CancellationToken ct = default) =>
        CheckSessionInDatabaseAsync(familyId, ct);

    private async Task<bool> CheckSessionInDatabaseAsync(Guid familyId, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        return await db.UserRefreshTokens.AsNoTracking().AnyAsync(t =>
            t.FamilyId == familyId &&
            t.RevokedAt == null &&
            t.FamilyExpiresAt > now, ct);
    }

    public async Task<int> PruneAsync(CancellationToken ct = default)
    {
        var cutoff = timeProvider.GetUtcNow().Subtract(_options.RetainUsedTokensFor);
        var stale = await db.UserRefreshTokens
            .Where(t => t.FamilyExpiresAt < cutoff || (t.ExpiresAt < cutoff && (t.ConsumedAt != null || t.RevokedAt != null)))
            .Take(5000)
            .ToListAsync(ct);
        db.UserRefreshTokens.RemoveRange(stale);
        await db.SaveChangesAsync(ct);
        return stale.Count;
    }

    /// <summary>Reads the session id from an access-token principal.</summary>
    public static Guid? GetSessionId(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(SessionClaimTypes.SessionId), out var sid) ? sid : null;

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrEmpty(value) ? value : (value.Length <= max ? value : value[..max]);
}
