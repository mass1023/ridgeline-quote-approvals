using System.Text.Json;

namespace Ridgeline.Api.Persistence;

/// <summary>Who did what to a quote, and when. <c>StatusBefore</c> is null for the first entry.</summary>
public sealed record AuditEntry(
    long Id,
    string QuoteId,
    string ActorId,
    string Action,
    string? StatusBefore,
    string StatusAfter,
    JsonElement Details,
    DateTimeOffset At);

public static class AuditAction
{
    public const string Processed = "processed";
    public const string Routed = "routed";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
}
