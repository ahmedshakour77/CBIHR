using System.ComponentModel.DataAnnotations;

namespace API.HR.Node.Data;

/// <summary>
/// Server-side record of one issued mobile/API refresh token (P0-04).
/// Only a SHA-256 hash of the token is stored, never the token itself.
/// Every login starts a token FAMILY (one session on one device); each refresh
/// consumes the presented token and issues its successor in the same family.
/// Presenting an already-consumed token is a replay: the whole family is revoked.
/// </summary>
public sealed class UserRefreshToken
{
    public long Id { get; set; }

    [MaxLength(450)]
    public required string UserId { get; set; }

    /// <summary>The session. Also embedded in access tokens as the <c>hr_sid</c> claim.</summary>
    public Guid FamilyId { get; set; }

    /// <summary>Lower-case hex SHA-256 of the opaque token (64 chars). Unique.</summary>
    [MaxLength(64)]
    public required string TokenHash { get; set; }

    /// <summary>Device the session is bound to (matches <see cref="UserDevice.DeviceId"/>), when known.</summary>
    [MaxLength(256)]
    public string? DeviceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Idle limit: this token is unusable after this instant.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Absolute session limit, inherited by every token of the family.</summary>
    public DateTimeOffset FamilyExpiresAt { get; set; }

    public DateTimeOffset? ConsumedAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    [MaxLength(64)]
    public string? RevocationReason { get; set; }

    /// <summary>SHA-256 of the user's security stamp at issue time; a stamp change ends the session.</summary>
    [MaxLength(64)]
    public required string SecurityStampHash { get; set; }

    [MaxLength(64)]
    public string? CreatedByIp { get; set; }

    /// <summary>Optimistic concurrency: two concurrent refreshes of one token cannot both win.</summary>
    [ConcurrencyCheck]
    public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();
}
