namespace Ridgeline.Core.Stock;

/// <summary>Units on hand per warehouse code, as of the time the reading was taken.</summary>
public sealed record StockReading(
    string PartNumber,
    IReadOnlyDictionary<string, int> Warehouses,
    DateTimeOffset AsOf);
