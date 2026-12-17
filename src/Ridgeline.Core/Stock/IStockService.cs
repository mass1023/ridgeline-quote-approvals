namespace Ridgeline.Core.Stock;

public interface IStockService
{
    /// <summary>
    /// Gets current readings for the given parts. An unreachable API is reported as
    /// <see cref="StockResult.Unavailable"/>, not as an exception.
    /// </summary>
    Task<StockResult> GetStockAsync(
        IReadOnlyCollection<string> partNumbers,
        CancellationToken cancellationToken = default);
}
