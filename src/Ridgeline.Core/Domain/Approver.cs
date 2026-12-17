namespace Ridgeline.Core.Domain;

/// <summary>A row of approvers.csv. Both out-of-office dates are inclusive; null means no absence is planned.</summary>
public sealed record Approver(
    string ApproverId,
    string Name,
    string Role,
    string Region,
    string? BackupApproverId,
    DateOnly? OutOfOfficeFrom,
    DateOnly? OutOfOfficeTo);
