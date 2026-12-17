using Ridgeline.Core.Domain;
using Ridgeline.Core.Routing;
using Ridgeline.Core.Rules;

namespace Ridgeline.Core.Stock;

/// <summary>Flags missing, out-of-stock and outdated data that a specialist must confirm.</summary>
public sealed class StockFlagger(ApprovalRules rules, TimeProvider clock)
{
    public IReadOnlyList<RoutingFlag> Flag(DraftQuote draft, StockResult stock, DateTimeOffset reportingExportedAt)
    {
        var now = clock.GetUtcNow();
        var flags = new List<RoutingFlag>();

        if (stock is StockResult.Available available)
        {
            var readings = available.Readings.ToLookup(r => r.PartNumber);
            foreach (var line in draft.Lines)
            {
                flags.AddRange(
                    LineReasons(line.PartNumber, readings[line.PartNumber].FirstOrDefault(), available.NotFound, now)
                        .Select(reason => new RoutingFlag(line.Line, reason)));
            }
        }
        else
        {
            flags.Add(new RoutingFlag(null, "stock unavailable after retries"));
        }

        var exportAge = now - reportingExportedAt;
        if (exportAge > TimeSpan.FromHours(rules.MaxReportingAgeHours))
        {
            flags.Add(new RoutingFlag(null, $"reporting data is {WholeHours(exportAge)} h old"));
        }

        return flags;
    }

    private IEnumerable<string> LineReasons(
        string partNumber, StockReading? reading, IReadOnlyList<string> notFound, DateTimeOffset now)
    {
        if (reading is null)
        {
            yield return notFound.Contains(partNumber)
                ? "not found in stock API"
                : "no reading returned by stock API";
            yield break;
        }

        if (reading.Warehouses.Values.All(quantity => quantity <= 0))
        {
            yield return "out of stock in all warehouses";
        }

        var age = now - reading.AsOf;
        if (age > TimeSpan.FromHours(rules.MaxStockAgeHours))
        {
            yield return $"stock reading is {WholeHours(age)} h old";
        }
    }

    private static int WholeHours(TimeSpan age) => (int)age.TotalHours;
}
