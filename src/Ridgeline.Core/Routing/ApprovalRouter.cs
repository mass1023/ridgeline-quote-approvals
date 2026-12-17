using Ridgeline.Core.Domain;
using Ridgeline.Core.Pricing;
using Ridgeline.Core.Reporting;
using Ridgeline.Core.Rules;

namespace Ridgeline.Core.Routing;

/// <summary>Decides who must approve a quote after the specialist has signed off.</summary>
public sealed class ApprovalRouter(IReportingData reporting, ApprovalRules rules, TimeProvider clock)
{
    public RoutingResult Route(DraftQuote draft, PricedQuote priced)
    {
        var flags = new List<RoutingFlag>(priced.Flags);
        flags.AddRange(draft.Lines
            .Where(line => line.ExtractionConfidence < rules.MinExtractionConfidence)
            .Select(line => new RoutingFlag(
                line.Line,
                FormattableString.Invariant(
                    $"extraction confidence {line.ExtractionConfidence} is below {rules.MinExtractionConfidence}"))));

        var approver = FindRequiredApprover(draft, priced);
        if (approver is not null)
        {
            approver = FollowBackups(approver, flags);
        }

        return new RoutingResult(
            draft.DraftId,
            approver is null ? RoutingStatus.SpecialistOnly : RoutingStatus.ApproverRequired,
            priced.NetTotal,
            priced.EffectiveDiscountPct,
            approver?.ApproverId,
            flags,
            DuplicateOf: null);
    }

    /// <summary>The approver the policy asks for, ignoring absences; null when the specialist is enough.</summary>
    private Approver? FindRequiredApprover(DraftQuote draft, PricedQuote priced)
    {
        if (priced.EffectiveDiscountPct > rules.ManagerMaxDiscountPct)
        {
            return reporting.GetApprovers().FirstOrDefault(a => a.Role == rules.Roles.VpSales)
                ?? throw new InvalidOperationException($"No approver has the role '{rules.Roles.VpSales}'.");
        }

        if (priced.EffectiveDiscountPct > rules.SpecialistOnlyMaxDiscountPct
            || priced.NetTotal >= rules.LargeQuoteThresholdUsd)
        {
            var customer = reporting.GetCustomer(draft.CustomerId)
                ?? throw new InvalidOperationException(
                    $"{draft.DraftId}: customer {draft.CustomerId} is not in the reporting data.");

            return reporting.GetApprovers().FirstOrDefault(
                    a => a.Role == rules.Roles.RegionalManager && a.Region == customer.Region)
                ?? throw new InvalidOperationException(
                    $"No approver has the role '{rules.Roles.RegionalManager}' for region '{customer.Region}'.");
        }

        return null;
    }

    /// <summary>
    /// Follows backups until someone is in the office. If nobody is, keeps the last person in the chain
    /// and flags the quote, so that it still has an approver.
    /// </summary>
    private Approver FollowBackups(Approver approver, List<RoutingFlag> flags)
    {
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var visited = new HashSet<string>();

        while (IsOutOfOffice(approver, today))
        {
            visited.Add(approver.ApproverId);

            // Backups can point back at each other, so stop at anyone already tried.
            if (approver.BackupApproverId is not { } backupId || visited.Contains(backupId))
            {
                flags.Add(new RoutingFlag(
                    null, $"approver {approver.ApproverId} is out of office and no backup is available"));
                break;
            }

            approver = reporting.GetApprovers().FirstOrDefault(a => a.ApproverId == backupId)
                ?? throw new InvalidOperationException(
                    $"Backup approver {backupId} of {approver.ApproverId} is not in the reporting data.");
        }

        return approver;
    }

    private static bool IsOutOfOffice(Approver approver, DateOnly today) =>
        approver.OutOfOfficeFrom <= today && today <= approver.OutOfOfficeTo;
}
