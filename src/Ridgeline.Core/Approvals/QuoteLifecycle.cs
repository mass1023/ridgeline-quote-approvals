using Ridgeline.Core.Domain;
using Ridgeline.Core.Routing;
using Ridgeline.Core.Rules;

namespace Ridgeline.Core.Approvals;

/// <summary>
/// pending_specialist -> (pending_approver, if one is required) -> approved. Either step can go to
/// rejected instead. Duplicates never enter the approval steps.
/// </summary>
public static class QuoteLifecycle
{
    public static string InitialStatus(RoutingStatus outcome) =>
        outcome == RoutingStatus.Duplicate ? QuoteStatus.Duplicate : QuoteStatus.PendingSpecialist;

    public static bool IsPending(Quote quote) =>
        quote.Status is QuoteStatus.PendingSpecialist or QuoteStatus.PendingApprover;

    /// <summary>Whether this user may approve or reject the quote at its current step.</summary>
    public static bool CanAct(Quote quote, Approver user, ApprovalRules rules) => quote.Status switch
    {
        QuoteStatus.PendingSpecialist => user.Role == rules.Roles.QuoteSpecialist,
        QuoteStatus.PendingApprover => user.ApproverId == quote.ApproverId,
        _ => false,
    };

    public static string StatusAfterApproval(Quote quote) => quote switch
    {
        { Status: QuoteStatus.PendingSpecialist, ApproverId: not null } => QuoteStatus.PendingApprover,
        { Status: QuoteStatus.PendingSpecialist or QuoteStatus.PendingApprover } => QuoteStatus.Approved,
        _ => throw new InvalidOperationException($"{quote.DraftId} is {quote.Status} and can't be approved."),
    };
}
