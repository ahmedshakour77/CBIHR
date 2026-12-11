using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace API.HR.Node.Data.Notifications;

public enum NotificationType
{
    Info = 0,
    Success = 1,
    Warning = 2,
    Error = 3,
    Workflow = 4,
    Security = 5
}

[Table("UserNotifications")]
public sealed class UserNotification
{
    public long Id { get; set; }

    [MaxLength(450)]
    public required string UserId { get; set; }

    [MaxLength(200)]
    public required string Title { get; set; }

    [MaxLength(1000)]
    public required string Message { get; set; }

    public NotificationType Type { get; set; } = NotificationType.Info;

    [MaxLength(500)]
    public string? LinkUrl { get; set; }

    public bool IsRead { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? ReadAt { get; set; }

    public string? MetadataJson { get; set; }

    /// <summary>
    /// P0-Final (FC-10): optional transaction-scoped deduplication key. When set, a
    /// filtered unique index guarantees the notification is stored exactly once —
    /// concurrent or replayed submissions of the same business event return the
    /// original row instead of notifying twice.
    /// </summary>
    [MaxLength(128)]
    public string? DedupKey { get; set; }
}
