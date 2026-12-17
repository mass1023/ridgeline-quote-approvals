using System.Text.Json;
using Polly.Timeout;
using Ridgeline.Core.Stock;

namespace Ridgeline.Api.Stock;

/// <summary>
/// Reads stock from the Ridgeline Stock API. Retries happen in the HttpClient pipeline (see
/// <see cref="StockApiRegistration"/>); whatever still fails here is reported as unavailable.
/// </summary>
public sealed class StockApiClient(HttpClient http, ILogger<StockApiClient> logger) : IStockService
{
    private const int MaxPartsPerRequest = 50;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public async Task<StockResult> GetStockAsync(
        IReadOnlyCollection<string> partNumbers, CancellationToken cancellationToken = default)
    {
        var readings = new List<StockReading>();
        var notFound = new List<string>();

        foreach (var batch in partNumbers.Distinct().Chunk(MaxPartsPerRequest))
        {
            if (await GetBatchAsync(batch, cancellationToken) is not { } response)
            {
                // Part of the answer isn't enough to judge the quote, so the whole result is unavailable.
                return new StockResult.Unavailable();
            }

            readings.AddRange(response.Items);
            notFound.AddRange(response.NotFound);
        }

        return new StockResult.Available(readings, notFound);
    }

    private async Task<StockBatchResponse?> GetBatchAsync(string[] partNumbers, CancellationToken cancellationToken)
    {
        var query = string.Join(',', partNumbers.Select(Uri.EscapeDataString));
        try
        {
            return await http.GetFromJsonAsync<StockBatchResponse>(
                    $"v1/stock?part_numbers={query}", JsonOptions, cancellationToken)
                ?? throw new JsonException("The stock API returned null.");
        }
        catch (Exception ex) when (
            ex is HttpRequestException or TimeoutRejectedException or JsonException or IOException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogError(ex, "Stock is unavailable for {PartCount} parts", partNumbers.Length);
            return null;
        }
    }

    private sealed record StockBatchResponse(
        IReadOnlyList<StockReading> Items,
        IReadOnlyList<string> NotFound);
}
