using Ridgeline.Api.Infrastructure;
using Ridgeline.Api.Persistence;
using Ridgeline.Core.Approvals;
using Ridgeline.Core.Domain;
using Ridgeline.Core.Processing;
using Ridgeline.Core.Routing;

namespace Ridgeline.Api.Drafts;

public static class DraftEndpoints
{
    /// <param name="Created">Quotes saved by this call.</param>
    /// <param name="AlreadyStored">Quotes left as they were because an earlier call saved them.</param>
    public sealed record ProcessResponse(
        int Created, int AlreadyStored, IReadOnlyList<RoutingResultOutput> Results);

    public static void MapDraftEndpoints(this WebApplication app) => app.MapPost("/drafts/process", ProcessAsync);

    private static async Task<ProcessResponse> ProcessAsync(
        HttpContext context,
        QuoteProcessor processor,
        QuoteRepository repository,
        AppPaths paths,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var drafts = await DraftQuotesFile.LoadAsync(paths.Drafts, cancellationToken);
        var alreadyReceived = repository.List(status: null)
            .Select(quote => new ReceivedDraft(quote.DraftId, quote.RfqId, quote.LinesHash, quote.ReceivedAt))
            .ToList();
        var results = await processor.ProcessAsync(drafts, alreadyReceived, cancellationToken);

        var created = repository.AddNew(
            drafts.Zip(results, ToQuote).ToList(), context.GetCurrentUser().ApproverId, clock.GetUtcNow());

        var output = results.Select(RoutingResultOutput.From).ToList();
        await RoutingResultsFile.WriteAsync(paths.RoutingResults, output, cancellationToken);

        return new ProcessResponse(created, drafts.Count - created, output);
    }

    private static Quote ToQuote(DraftQuote draft, RoutingResult result) => new(
        draft.DraftId,
        draft.RfqId,
        draft.CustomerId,
        QuoteLifecycle.InitialStatus(result.Status),
        result.NetTotal,
        result.EffectiveDiscountPct,
        result.ApproverId,
        result.Flags,
        result.DuplicateOf,
        LinesHash.Compute(draft.Lines),
        draft.CreatedAt,
        Version: 1);
}
