using Ridgeline.Core.Processing;
using Ridgeline.Core.Routing;
using Ridgeline.Core.Stock;
using static Ridgeline.Tests.TestData;

namespace Ridgeline.Tests;

public class QuoteProcessorTests
{
    [Fact]
    public async Task Pricing_routing_and_stock_flags_are_combined_in_line_order()
    {
        var results = await Process(new StockResult.Available([], ["A", "B"]));

        var result = Assert.Single(results);
        Assert.Equal("DQ-1", result.DraftId);
        Assert.Equal(28m, result.NetTotal);
        Assert.Equal([1, 1, 2, 2], result.Flags.Select(f => f.Line)); // A: expired, stock; B: confidence, stock
    }

    [Fact]
    public async Task Draft_is_still_routed_when_stock_is_unavailable()
    {
        var result = Assert.Single(await Process(new StockResult.Unavailable()));

        Assert.Equal(RoutingStatus.SpecialistOnly, result.Status);
        Assert.Equal(new RoutingFlag(null, "stock unavailable after retries"), result.Flags[^1]);
    }

    [Fact]
    public async Task Duplicate_keeps_its_figures_but_has_no_approver_and_no_flags()
    {
        var original = new ReceivedDraft(
            "DQ-0", "RFQ-1", LinesHash.Compute([Line(1, "A"), Line(2, "B")]), Now.AddHours(-1));

        var result = Assert.Single(await Process(new StockResult.Unavailable(), [original]));

        Assert.Equal(RoutingStatus.Duplicate, result.Status);
        Assert.Equal("DQ-0", result.DuplicateOf);
        Assert.Equal(28m, result.NetTotal);
        Assert.Null(result.ApproverId);
        Assert.Empty(result.Flags);
    }

    [Fact]
    public void Lines_hash_ignores_line_order_but_not_quantity()
    {
        var original = LinesHash.Compute([Line(1, "A", 2), Line(2, "B", 3)]);

        Assert.Equal(original, LinesHash.Compute([Line(1, "B", 3), Line(2, "A", 2)]));
        Assert.NotEqual(original, LinesHash.Compute([Line(1, "A", 3), Line(2, "B", 2)]));
    }

    private static Task<IReadOnlyList<RoutingResult>> Process(
        StockResult stock, IReadOnlyCollection<ReceivedDraft>? alreadyReceived = null)
    {
        var reporting = new FakeReportingData
        {
            Customers = [Customer()],
            Products = [Product("A", 10m), Product("B", 18m)],
            ContractPrices = [Contract("A", 8m, "2025-01-01", "2025-12-31")],
        };

        return new QuoteProcessor(reporting, new StubStock(stock), Clock, Rules)
            .ProcessAsync([Draft(0m, Line(1, "A"), Line(2, "B", confidence: 0.5m))], alreadyReceived ?? []);
    }

    private sealed class StubStock(StockResult result) : IStockService
    {
        public Task<StockResult> GetStockAsync(
            IReadOnlyCollection<string> partNumbers, CancellationToken cancellationToken = default) =>
            Task.FromResult(result);
    }
}
