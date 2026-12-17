namespace Ridgeline.Core.Rules;

/// <summary>
/// The approval policy, loaded from rules/approval-rules.json. Every value is required so that a
/// missing one fails at load time instead of silently becoming zero.
/// </summary>
public sealed record ApprovalRules
{
    public required decimal SpecialistOnlyMaxDiscountPct { get; init; }
    public required decimal ManagerMaxDiscountPct { get; init; }
    public required decimal LargeQuoteThresholdUsd { get; init; }
    public required DiscountBasis DiscountBasis { get; init; }
    public required decimal MinExtractionConfidence { get; init; }
    public required int MaxStockAgeHours { get; init; }
    public required int MaxReportingAgeHours { get; init; }
    public required int DuplicateWindowHours { get; init; }
    public required ApprovalRoles Roles { get; init; }
}

/// <summary>Role names as they appear in the role column of approvers.csv.</summary>
public sealed record ApprovalRoles
{
    public required string QuoteSpecialist { get; init; }
    public required string RegionalManager { get; init; }
    public required string VpSales { get; init; }
}

/// <summary>The price that the effective discount is measured against.</summary>
public enum DiscountBasis
{
    /// <summary>The list price, as the policy says.</summary>
    List,

    /// <summary>The line price before the proposed discount: contract if valid, otherwise list.</summary>
    Contract,
}
