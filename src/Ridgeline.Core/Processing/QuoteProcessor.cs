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
    private readonly DuplicateDetector _duplicateDetector = new(rules);

    /// <summary>Returns one result per draft, in the same order.</summary>
    /// <param name="drafts">The drafts to process.</param>
    /// <param name="alreadyReceived">Drafts from earlier runs, which new ones may duplicate.</param>
    /// <param name="cancellationToken">Cancels the stock requests.</param>
    public async Task<IReadOnlyList<RoutingResult>> ProcessAsync(
        IReadOnlyList<DraftQuote> drafts,
        IReadOnlyCollection<ReceivedDraft> alreadyReceived,
        CancellationToken cancellationToken = default)
    {
        var originals = _duplicateDetector.FindOriginals(drafts.Select(ReceivedDraft.From).Concat(alreadyReceived));

        var results = new List<RoutingResult>(drafts.Count);
        foreach (var draft in drafts)
        {
            results.Add(originals.TryGetValue(draft.DraftId, out var originalId)
                ? DuplicateResult(draft, originalId)
                : await RouteAsync(draft, cancellationToken));
        }

        return results;
    }

    /// <summary>Priced for information only: no approver, no flags and no stock request.</summary>
    private RoutingResult DuplicateResult(DraftQuote draft, string originalId)
    {
        var priced = _pricer.Price(draft);
        return new RoutingResult(
            draft.DraftId,
            RoutingStatus.Duplicate,
            priced.NetTotal,
            priced.EffectiveDiscountPct,
            ApproverId: null,
            Flags: [],
            DuplicateOf: originalId);
    }

    private async Task<RoutingResult> RouteAsync(DraftQuote draft, CancellationToken cancellationToken)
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
