using Ridgeline.Core.Domain;
using Ridgeline.Core.Reporting;

namespace Ridgeline.Tests;

internal sealed class FakeReportingData : IReportingData
{
    public List<Product> Products { get; init; } = [];
    public List<Customer> Customers { get; init; } = [];
    public List<ContractPrice> ContractPrices { get; init; } = [];
    public List<Approver> Approvers { get; init; } = [];
    public DateTimeOffset ExportedAt { get; init; } = TestData.Now;

    public Product? GetProduct(string partNumber) =>
        Products.SingleOrDefault(p => p.PartNumber == partNumber);

    public Customer? GetCustomer(string customerId) =>
        Customers.SingleOrDefault(c => c.CustomerId == customerId);

    public IReadOnlyList<ContractPrice> GetContractPrices(string customerId, string partNumber) =>
        ContractPrices.Where(p => p.CustomerId == customerId && p.PartNumber == partNumber).ToList();

    public IReadOnlyList<Approver> GetApprovers() => Approvers;
}
