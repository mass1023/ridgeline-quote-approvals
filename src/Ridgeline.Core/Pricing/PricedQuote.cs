using Ridgeline.Core.Routing;

namespace Ridgeline.Core.Pricing;

/// <summary>A priced draft. Both figures are rounded to 2 decimals; flags cover pricing problems only.</summary>
public sealed record PricedQuote(
    decimal NetTotal,
    decimal EffectiveDiscountPct,
    IReadOnlyList<RoutingFlag> Flags);
