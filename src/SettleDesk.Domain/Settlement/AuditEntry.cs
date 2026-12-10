using SettleDesk.Domain.Common;

namespace SettleDesk.Domain.Settlement;

/// <summary>One line of the audit trail. Append-only: it has no methods that change it.</summary>
public sealed class AuditEntry
{
    public const int ActorMaxLength = 200;
    public const int ActionMaxLength = 64;
    public const int EntityTypeMaxLength = 32;
    public const int DetailMaxLength = 1000;

    /// <summary>Actor recorded for changes made by the match worker.</summary>
    public const string MatchWorker = "worker-match";

    private AuditEntry()
    {
        Actor = null!;
        Action = null!;
        EntityType = null!;
        Detail = null!;
    }

    public AuditEntry(Guid id, DateTimeOffset at, string actor, string action, string entityType, Guid entityId, string detail)
    {
        Id = Guard.NotEmpty(id, nameof(Id));
        At = at;
        Actor = Guard.NotBlank(actor, nameof(Actor), ActorMaxLength);
        Action = Guard.NotBlank(action, nameof(Action), ActionMaxLength);
        EntityType = Guard.NotBlank(entityType, nameof(EntityType), EntityTypeMaxLength);
        EntityId = Guard.NotEmpty(entityId, nameof(EntityId));
        Detail = detail is { Length: > DetailMaxLength } ? detail[..DetailMaxLength] : detail ?? string.Empty;
    }

    public Guid Id { get; private set; }

    public DateTimeOffset At { get; private set; }

    /// <summary>The user's email, or the name of the worker.</summary>
    public string Actor { get; private set; }

    /// <summary>For example InvoiceMatched, InvoiceHeld, DeliveryRealized, DiscrepancyResolved, InvoiceReleased.</summary>
    public string Action { get; private set; }

    public string EntityType { get; private set; }

    public Guid EntityId { get; private set; }

    public string Detail { get; private set; }

    public static AuditEntry For(DateTimeOffset at, string actor, string action, string entityType, Guid entityId, string detail) =>
        new(Guid.CreateVersion7(), at, actor, action, entityType, entityId, detail);
}
