namespace Ridgeline.Core.Approvals;

/// <summary>
/// Where a quote is in its approval lifecycle, as stored and shown. Not to be confused with
/// <see cref="Routing.RoutingStatus"/>, the routing outcome.
/// </summary>
public static class QuoteStatus
{
    public const string PendingSpecialist = "pending_specialist";
    public const string PendingApprover = "pending_approver";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
    public const string Duplicate = "duplicate";

    public static readonly IReadOnlyList<string> All =
        [PendingSpecialist, PendingApprover, Approved, Rejected, Duplicate];
}
