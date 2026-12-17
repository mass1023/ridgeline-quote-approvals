using Ridgeline.Core.Domain;

namespace Ridgeline.Core.Reporting;

/// <summary>Read-only view of the nightly reporting database export.</summary>
public interface IReportingData
{
    /// <summary>When the export was taken, used to judge how stale the data is.</summary>
    DateTimeOffset ExportedAt { get; }

    Product? GetProduct(string partNumber);

    Customer? GetCustomer(string customerId);

    /// <summary>Every contract price for the pair, including expired ones; empty when there is none.</summary>
    IReadOnlyList<ContractPrice> GetContractPrices(string customerId, string partNumber);

    IReadOnlyList<Approver> GetApprovers();
}
