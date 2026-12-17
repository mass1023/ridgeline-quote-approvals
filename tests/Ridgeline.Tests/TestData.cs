using Ridgeline.Api.Infrastructure;
using Ridgeline.Api.Rules;
using Ridgeline.Core.Domain;
using Ridgeline.Core.Rules;

namespace Ridgeline.Tests;

internal static class TestData
{
    public const string CustomerId = "C1";

    public static readonly DateTimeOffset Now = new(2026, 10, 12, 9, 30, 0, TimeSpan.FromHours(-5));
    public static readonly TimeProvider Clock = new FixedTimeProvider(Now);
    public static readonly ApprovalRules Rules = ApprovalRulesFile.Load(ApprovalRulesFile.DefaultPath);

    public static Customer Customer(string region = "Central") => new(CustomerId, "Test customer", region, "contract");

    public static Product Product(string partNumber, decimal listPrice) =>
        new(partNumber, "Test part", "Bearings", "EA", listPrice, "active", null, "DAL");

    public static ContractPrice Contract(
        string partNumber, decimal price, string validFrom = "2026-01-01", string validTo = "2026-12-31") =>
        new(CustomerId, partNumber, price, DateOnly.Parse(validFrom), DateOnly.Parse(validTo));

    public static DraftQuote Draft(decimal discountPct, params DraftLine[] lines) =>
        new("DQ-1", "RFQ-1", CustomerId, Now, "S01", discountPct, lines);

    public static DraftLine Line(int line, string partNumber, int quantity = 1, decimal confidence = 0.97m) =>
        new(line, partNumber, "Test part", quantity, "EA", confidence);
}
