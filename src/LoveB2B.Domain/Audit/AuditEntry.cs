namespace LoveB2B.Domain.Audit;

/// <summary>
/// One change made in the back office or by a buyer's account, kept so staff can see who
/// changed a price, sent an invite or moved an order. Entries are only ever added.
/// </summary>
public class AuditEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTimeOffset At { get; set; }

    /// <summary>Email of the person who made the change, or "system" for imports run from the command line.</summary>
    public required string Actor { get; set; }

    /// <summary>Short past-tense description, e.g. "Changed client price".</summary>
    public required string Action { get; set; }

    /// <summary>The customer the change concerns, so a customer's page can show its own history.</summary>
    public Guid? CompanyId { get; set; }

    /// <summary>Plain-English detail, e.g. "KR-50-50 from 1: £3.10 → £2.95".</summary>
    public string? Detail { get; set; }
}
