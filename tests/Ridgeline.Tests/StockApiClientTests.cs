using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Ridgeline.Api.Stock;
using Ridgeline.Core.Stock;

namespace Ridgeline.Tests;

/// <summary>Runs the real client and retry pipeline against a fake server; nothing goes over the network.</summary>
public class StockApiClientTests
{
    private const string EmptyBody = """{"items": [], "not_found": []}""";

    // No retry delay, so that the tests don't have to wait for the backoff.
    private static HttpResponseMessage Busy() =>
        Json("""{"error": "service_unavailable", "retry_after_seconds": 0}""", HttpStatusCode.ServiceUnavailable);

    [Fact]
    public async Task Readings_and_not_found_parts_are_returned()
    {
        var server = new FakeServer((_, _) => Json("""
            {
              "items": [{"part_number": "A", "warehouses": {"DAL": 3, "PHX": 0}, "as_of": "2026-10-12T08:00:00-05:00"}],
              "not_found": ["B"]
            }
            """));

        var stock = Assert.IsType<StockResult.Available>(await server.Client().GetStockAsync(["A", "B", "A"]));

        Assert.Equal("http://stock.test/v1/stock?part_numbers=A,B", Assert.Single(server.Requests));
        var reading = Assert.Single(stock.Readings);
        Assert.Equal("A", reading.PartNumber);
        Assert.Equal(new Dictionary<string, int> { ["DAL"] = 3, ["PHX"] = 0 }, reading.Warehouses);
        Assert.Equal(DateTimeOffset.Parse("2026-10-12T08:00:00-05:00"), reading.AsOf);
        Assert.Equal(["B"], stock.NotFound);
    }

    [Fact]
    public async Task More_than_50_parts_are_split_into_batches()
    {
        var server = new FakeServer((_, _) => Json(EmptyBody));

        await server.Client().GetStockAsync(Enumerable.Range(1, 51).Select(i => $"P{i}").ToList());

        Assert.Equal([50, 1], server.Requests.Select(url => url.Split(',').Length));
    }

    [Fact]
    public async Task No_parts_means_no_request()
    {
        var server = new FakeServer((_, _) => Json(EmptyBody));

        Assert.IsType<StockResult.Available>(await server.Client().GetStockAsync([]));
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task A_503_is_retried_and_each_retry_is_logged()
    {
        var server = new FakeServer((attempt, _) => attempt <= 2 ? Busy() : Json(EmptyBody));

        Assert.IsType<StockResult.Available>(await server.Client().GetStockAsync(["A"]));
        Assert.Equal(3, server.Requests.Count);
        Assert.Equal(2, server.Logs.Count(m => m.Contains("failed (503); retrying in 0 ms")));
    }

    [Fact]
    public async Task Retry_after_seconds_is_honored()
    {
        var server = new FakeServer((attempt, _) => attempt == 1
            ? Json("""{"retry_after_seconds": 1.25}""", HttpStatusCode.ServiceUnavailable)
            : Json(EmptyBody));

        await server.Client().GetStockAsync(["A"]);

        Assert.Contains(server.Logs, m => m.Contains("retrying in 1250 ms"));
    }

    [Fact]
    public async Task Network_errors_and_timeouts_are_retried()
    {
        var server = new FakeServer((attempt, _) => attempt switch
        {
            1 => throw new HttpRequestException("connection refused"),
            2 => null, // never answers
            _ => Json(EmptyBody),
        });

        Assert.IsType<StockResult.Available>(await server.Client().GetStockAsync(["A"]));
        Assert.Equal(3, server.Requests.Count);
    }

    [Fact]
    public async Task Exhausted_retries_return_unavailable_after_4_attempts()
    {
        var server = new FakeServer((_, _) => Busy());

        Assert.IsType<StockResult.Unavailable>(await server.Client().GetStockAsync(["A"]));
        Assert.Equal(4, server.Requests.Count);
    }

    [Fact]
    public async Task One_failed_batch_makes_the_whole_result_unavailable()
    {
        var server = new FakeServer((_, url) => url.Contains("P51") ? Busy() : Json(EmptyBody));

        var stock = await server.Client().GetStockAsync(Enumerable.Range(1, 51).Select(i => $"P{i}").ToList());

        Assert.IsType<StockResult.Unavailable>(stock);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"items": []}""")]
    [InlineData("""{"items": [{"part_number": "A"}], "not_found": []}""")]
    public async Task Unreadable_response_returns_unavailable(string body)
    {
        var server = new FakeServer((_, _) => Json(body));

        Assert.IsType<StockResult.Unavailable>(await server.Client().GetStockAsync(["A"]));
    }

    [Fact]
    public async Task Cancellation_by_the_caller_is_not_reported_as_unavailable()
    {
        var server = new FakeServer((_, _) => null);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => server.Client().GetStockAsync(["A"], cancellation.Token));
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>Answers each request with <c>respond(attempt, url)</c>; a null response hangs until cancelled.</summary>
    private sealed class FakeServer(Func<int, string, HttpResponseMessage?> respond)
        : HttpMessageHandler, ILoggerProvider, ILogger
    {
        public List<string> Requests { get; } = [];
        public ConcurrentQueue<string> Logs { get; } = [];

        public IStockService Client()
        {
            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection([new("STOCK_API_URL", "http://stock.test")])
                .Build());
            services.AddSingleton(TestData.Clock); // the same kind of fixed clock that the app registers
            services.AddLogging(logging => logging.AddProvider(this));
            services.AddStockApiClient().ConfigurePrimaryHttpMessageHandler(() => this);
            return services.BuildServiceProvider().GetRequiredService<IStockService>();
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Requests.Add(url);
            if (respond(Requests.Count, url) is { } response)
            {
                return response;
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("Unreachable.");
        }

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Logs.Enqueue(formatter(state, exception));
    }
}
