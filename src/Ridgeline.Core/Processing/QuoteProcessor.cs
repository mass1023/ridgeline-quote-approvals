using Ridgeline.Core.Domain;
using Ridgeline.Core.Pricing;
using Ridgeline.Core.Reporting;
using Ridgeline.Core.Routing;
using Ridgeline.Core.Rules;
using Ridgeline.Core.Stock;

namespace Ridgeline.Core.Processing;

/// <summary>Prices, routes and flags drafts. Saves nothing; that is up to the caller.</summary>
public sealed class QuoteProcessor(
    IReportingData reporting, IStockService stock, TimeProvider clock, ApprovalRules rules)
{
    private readonly QuotePricer _pricer = new(reporting, rules, clock);
    private readonly ApprovalRouter _router = new(reporting, rules, clock);
    private readonly StockFlagger _stockFlagger = new(rules, clock);

    /// <summary>Returns one result per draft, in the same order.</summary>
    public async Task<IReadOnlyList<RoutingResult>> ProcessAsync(
        IReadOnlyList<DraftQuote> drafts, CancellationToken cancellationToken = default)
    {
        var results = new List<RoutingResult>(drafts.Count);
        foreach (var draft in drafts)
        {
            results.Add(await ProcessAsync(draft, cancellationToken));
        }

        return results;
    }

    private async Task<RoutingResult> ProcessAsync(DraftQuote draft, CancellationToken cancellationToken)
    {
        var routed = _router.Route(draft, _pricer.Price(draft));

        var partNumbers = draft.Lines.Select(line => line.PartNumber).Distinct().ToList();
        var stockResult = await stock.GetStockAsync(partNumbers, cancellationToken);
        var stockFlags = _stockFlagger.Flag(draft, stockResult, reporting.ExportedAt);

        // By line, with whole-quote flags last.
        var flags = routed.Flags.Concat(stockFlags).OrderBy(flag => flag.Line ?? int.MaxValue).ToList();
        return routed with { Flags = flags };
    }
}
