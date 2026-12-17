namespace Ridgeline.Core.Domain;

/// <summary>A row of contract_prices.csv. <c>Price</c> is the contract_price column; both dates are inclusive.</summary>
public sealed record ContractPrice(
    string CustomerId,
    string PartNumber,
    decimal Price,
    DateOnly ValidFrom,
    DateOnly ValidTo);
