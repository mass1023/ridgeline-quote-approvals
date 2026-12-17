using Ridgeline.Api.Infrastructure;
using Ridgeline.Api.Persistence;
using Ridgeline.Core.Approvals;
using Ridgeline.Core.Domain;
using Ridgeline.Core.Rules;

namespace Ridgeline.Api.Quotes;

public static class QuoteEndpoints
{
    public sealed record RejectRequest(string? Reason);

    public static void MapQuoteEndpoints(this WebApplication app)
    {
        var quotes = app.MapGroup("/quotes");
        quotes.MapGet("/", List);
        quotes.MapGet("/{id}", Get);
        quotes.MapGet("/{id}/audit", GetAudit);
        quotes.MapPost("/{id}/approve", Approve);
        quotes.MapPost("/{id}/reject", Reject);
    }

    private static IResult List(QuoteRepository repository, string? status = null) =>
        status is null || QuoteStatus.All.Contains(status)
            ? Results.Ok(repository.List(status))
            : Results.Problem(
                $"Unknown status '{status}'. Use one of: {string.Join(", ", QuoteStatus.All)}.",
                statusCode: StatusCodes.Status400BadRequest);

    private static IResult Get(string id, QuoteRepository repository) =>
        repository.Find(id) is { } quote ? Results.Ok(quote) : NotFound(id);

    private static IResult GetAudit(string id, QuoteRepository repository) =>
        repository.Find(id) is null ? NotFound(id) : Results.Ok(repository.ListAudit(id));

    private static IResult Approve(
        string id, HttpContext context, QuoteRepository repository, ApprovalRules rules, TimeProvider clock) =>
        Act(id, context.GetCurrentUser(), repository, rules, (quote, user) => repository.TryChangeStatus(
            quote, QuoteLifecycle.StatusAfterApproval(quote), AuditAction.Approved, user.ApproverId,
            new { }, clock.GetUtcNow()));

    private static IResult Reject(
        string id, RejectRequest request, HttpContext context, QuoteRepository repository, ApprovalRules rules,
        TimeProvider clock)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Results.Problem("A reason is required.", statusCode: StatusCodes.Status400BadRequest);
        }

        return Act(id, context.GetCurrentUser(), repository, rules, (quote, user) => repository.TryChangeStatus(
            quote, QuoteStatus.Rejected, AuditAction.Rejected, user.ApproverId,
            new { Reason = request.Reason.Trim() }, clock.GetUtcNow()));
    }

    /// <summary>Runs an approve or reject after checking that the quote is pending and it's this user's turn.</summary>
    private static IResult Act(
        string id, Approver user, QuoteRepository repository, ApprovalRules rules,
        Func<Quote, Approver, Quote?> changeStatus)
    {
        if (repository.Find(id) is not { } quote)
        {
            return NotFound(id);
        }

        if (!QuoteLifecycle.IsPending(quote))
        {
            return Results.Problem(
                $"Quote {id} is {quote.Status}, so it can't be approved or rejected.",
                statusCode: StatusCodes.Status409Conflict);
        }

        if (!QuoteLifecycle.CanAct(quote, user, rules))
        {
            return Results.Problem(
                $"{user.ApproverId} can't act on quote {id} while it is {quote.Status}.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        return changeStatus(quote, user) is { } updated
            ? Results.Ok(updated)
            : Results.Problem(
                $"Quote {id} was changed by another request. Reload it and try again.",
                statusCode: StatusCodes.Status409Conflict);
    }

    private static IResult NotFound(string id) =>
        Results.Problem($"There is no quote {id}.", statusCode: StatusCodes.Status404NotFound);
}
