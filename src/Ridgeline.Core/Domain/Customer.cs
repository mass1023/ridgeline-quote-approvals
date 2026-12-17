namespace Ridgeline.Core.Domain;

/// <summary>A row of customers.csv.</summary>
public sealed record Customer(
    string CustomerId,
    string Name,
    string Region,
    string PricingTier);
