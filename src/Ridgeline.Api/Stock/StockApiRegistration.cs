using System.Text.Json;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using Ridgeline.Core.Stock;

namespace Ridgeline.Api.Stock;

public static class StockApiRegistration
{
    private const string DefaultBaseUrl = "http://127.0.0.1:8080";
    private const int MaxRetries = 3; // 4 attempts in total

    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan BaseDelay = TimeSpan.FromMilliseconds(500);

    // Keeps a wrong or extreme retry_after_seconds from holding up a quote for minutes.
    private static readonly TimeSpan MaxServerDelay = TimeSpan.FromSeconds(10);

    /// <summary>Registers <see cref="IStockService"/>, using STOCK_API_URL when it is set.</summary>
    public static IHttpClientBuilder AddStockApiClient(this IServiceCollection services)
    {
        var client = services.AddHttpClient<IStockService, StockApiClient>((provider, http) =>
        {
            var url = provider.GetRequiredService<IConfiguration>()["STOCK_API_URL"];
            http.BaseAddress = new Uri((string.IsNullOrWhiteSpace(url) ? DefaultBaseUrl : url).TrimEnd('/') + "/");
        });

        client.AddResilienceHandler("stock-api", (pipeline, context) =>
        {
            var logger = context.ServiceProvider.GetRequiredService<ILogger<StockApiClient>>();

            // The default ShouldHandle covers 5xx, 408, 429, network errors and attempt timeouts.
            pipeline.AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = MaxRetries,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = BaseDelay,
                DelayGenerator = async args => await GetServerDelayAsync(args.Outcome.Result, args.Context.CancellationToken),
                OnRetry = args =>
                {
                    logger.LogWarning(
                        args.Outcome.Exception,
                        "Stock API attempt {Attempt} of {MaxAttempts} failed ({Status}); retrying in {DelayMs:F0} ms",
                        args.AttemptNumber + 1,
                        MaxRetries + 1,
                        args.Outcome.Result is { } response ? (int)response.StatusCode : "no response",
                        args.RetryDelay.TotalMilliseconds);
                    return ValueTask.CompletedTask;
                },
            });

            pipeline.AddTimeout(AttemptTimeout); // inside the retry, so it applies to each attempt
        });

        return client;
    }

    /// <summary>The body's retry_after_seconds, or null to use the exponential backoff.</summary>
    private static async Task<TimeSpan?> GetServerDelayAsync(
        HttpResponseMessage? response, CancellationToken cancellationToken)
    {
        if (response is null)
        {
            return null;
        }

        try
        {
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            return body.RootElement.ValueKind == JsonValueKind.Object
                && body.RootElement.TryGetProperty("retry_after_seconds", out var value)
                && value.ValueKind == JsonValueKind.Number
                && value.GetDouble() is >= 0 and var seconds
                    ? TimeSpan.FromSeconds(Math.Min(seconds, MaxServerDelay.TotalSeconds))
                    : null;
        }
        catch (Exception ex) when (ex is JsonException or HttpRequestException or IOException)
        {
            return null;
        }
    }
}
