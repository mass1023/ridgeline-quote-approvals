namespace Ridgeline.Core.Stock;

/// <summary>
/// Either <see cref="Available"/> or <see cref="Unavailable"/>, so callers can't mistake
/// "the API was down" for "no parts were found".
/// </summary>
public abstract record StockResult
{
    private StockResult() { }

    public sealed record Available(
        IReadOnlyList<StockReading> Readings,
        IReadOnlyList<string> NotFound) : StockResult;

    public sealed record Unavailable : StockResult;
}
