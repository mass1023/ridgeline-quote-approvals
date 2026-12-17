using Ridgeline.Core.Domain;
using Ridgeline.Core.Reporting;
using Ridgeline.Core.Routing;
using Ridgeline.Core.Rules;

namespace Ridgeline.Core.Pricing;

public sealed class QuotePricer(IReportingData reporting, ApprovalRules rules, TimeProvider clock)
{
    public PricedQuote Price(DraftQuote draft)
    {
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var flags = new List<RoutingFlag>();
        var listTotal = 0m;
        var lineTotal = 0m; // at contract or list price, before the proposed discount

        foreach (var line in draft.Lines)
        {
            var product = reporting.GetProduct(line.PartNumber)
                ?? throw new InvalidOperationException(
                    $"{draft.DraftId} line {line.Line}: part {line.PartNumber} is not in the reporting data, so it has no price.");

            var contracts = reporting.GetContractPrices(draft.CustomerId, line.PartNumber);
            var validContract = contracts
                .Where(c => c.ValidFrom <= today && today <= c.ValidTo)
                .MaxBy(c => c.ValidFrom);

            if (validContract is null && contracts.Where(c => c.ValidTo < today).MaxBy(c => c.ValidTo) is { } expired)
            {
                flags.Add(new RoutingFlag(
                    line.Line, $"contract price expired on {expired.ValidTo:yyyy-MM-dd}; list price used"));
            }

            listTotal += line.Quantity * product.ListPrice;
            lineTotal += line.Quantity * (validContract?.Price ?? product.ListPrice);
        }

        // Everything stays exact until here; only the two reported figures are rounded.
        var net = lineTotal * (1 - draft.ProposedDiscountPct / 100);
        var basisTotal = rules.DiscountBasis switch
        {
            DiscountBasis.List => listTotal,
            DiscountBasis.Contract => lineTotal,
            _ => throw new InvalidOperationException($"Unknown discount basis '{rules.DiscountBasis}'."),
        };
        var effectiveDiscountPct = basisTotal == 0 ? 0 : (basisTotal - net) * 100 / basisTotal;

        return new PricedQuote(Round(net), Round(effectiveDiscountPct), flags);
    }

    // Adding 0.00 keeps two decimals in the output: 30.00 instead of 30.0.
    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero) + 0.00m;
}
