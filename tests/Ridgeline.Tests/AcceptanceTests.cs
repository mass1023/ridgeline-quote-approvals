using System.Text.Json;
using Ridgeline.Api.Drafts;
using Ridgeline.Api.Infrastructure;
using Ridgeline.Api.Reporting;
using Ridgeline.Core.Processing;
using Ridgeline.Core.Routing;

namespace Ridgeline.Tests;

public class AcceptanceTests
{
    [Fact]
    public async Task Sample_drafts_are_routed_as_expected()
    {
        var expected = JsonSerializer.Deserialize<List<ExpectedResult>>(
            File.ReadAllText(RepoPaths.Resolve("tests/expected_routing_results.json")), JsonDefaults.SnakeCase)!;
        var drafts = await DraftQuotesFile.LoadAsync(RepoPaths.Resolve("data/draft_quotes.json"));
        var processor = new QuoteProcessor(
            new CsvReportingData(RepoPaths.Resolve("data/reporting_db")),
            new FixtureStockService(),
            TestData.Clock,
            TestData.Rules);

        var results = await processor.ProcessAsync(drafts, alreadyReceived: []);

        Assert.Equal(10, expected.Count);
        Assert.Equal(Describe(expected), Describe(results.Select(result => new ExpectedResult(
            result.DraftId,
            result.Status,
            result.NetTotal,
            result.EffectiveDiscountPct,
            result.ApproverId,
            result.Flags.Select(flag => flag.Line).ToList(),
            result.DuplicateOf))));
    }

    // Compared as text, one line per draft, so that a failure points at the exact value that differs.
    private static string Describe(IEnumerable<ExpectedResult> results) => string.Join('\n', results.Select(Describe));

    private static string Describe(ExpectedResult result) => FormattableString.Invariant(
        $"{result.DraftId} {result.Status} net={result.NetTotal:F4} discount={result.EffectiveDiscountPct:F4} approver={result.ApproverId ?? "-"} flags=[{string.Join(",", result.FlagLines.Select(line => line?.ToString() ?? "quote"))}] duplicate_of={result.DuplicateOf ?? "-"}");

    private sealed record ExpectedResult(
        string DraftId,
        RoutingStatus Status,
        decimal NetTotal,
        decimal EffectiveDiscountPct,
        string? ApproverId,
        IReadOnlyList<int?> FlagLines,
        string? DuplicateOf);
}
