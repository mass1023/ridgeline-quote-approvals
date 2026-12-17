namespace Ridgeline.Core.Domain;

/// <summary>A row of products.csv.</summary>
public sealed record Product(
    string PartNumber,
    string Description,
    string Category,
    string Unit,
    decimal ListPrice,
    string Status,
    string? ReplacedBy,
    string PrimaryWarehouse);
