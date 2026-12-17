using Ridgeline.Core.Routing;

namespace Ridgeline.Core.Approvals;

/// <summary>A processed draft on its way through approval.</summary>
/// <param name="Status">One of <see cref="QuoteStatus"/>.</param>
/// <param name="ApproverId">Who must approve after the specialist; null when the specialist is enough.</param>
/// <param name="Version">Goes up with every status change, to detect concurrent ones.</param>
public sealed record Quote(
    string DraftId,
    string RfqId,
    string CustomerId,
    string Status,
    decimal NetTotal,
    decimal EffectiveDiscountPct,
    string? ApproverId,
    IReadOnlyList<RoutingFlag> Flags,
    string? DuplicateOf,
    string LinesHash,
    DateTimeOffset ReceivedAt,
    int Version);
