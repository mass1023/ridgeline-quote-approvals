namespace Ridgeline.Core.Domain;

/// <summary>A draft in draft_quotes.json, as produced by the extraction team.</summary>
public sealed record DraftQuote(
    string DraftId,
    string RfqId,
    string CustomerId,
    DateTimeOffset CreatedAt,
    string PreparedBy,
    decimal ProposedDiscountPct,
    IReadOnlyList<DraftLine> Lines,
    string? Note = null);
