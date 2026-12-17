namespace Ridgeline.Core.Routing;

/// <summary>The outcome of pricing and routing one draft.</summary>
public sealed record RoutingResult(
    string DraftId,
    RoutingStatus Status,
    decimal NetTotal,
    decimal EffectiveDiscountPct,
    string? ApproverId,
    IReadOnlyList<RoutingFlag> Flags,
    string? DuplicateOf);

/// <summary>Something a specialist must check. A null <c>Line</c> means the whole quote.</summary>
public sealed record RoutingFlag(int? Line, string Reason);
