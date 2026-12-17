using Ridgeline.Core.Routing;
using Ridgeline.Core.Stock;
using static Ridgeline.Tests.TestData;

namespace Ridgeline.Tests;

public class StockFlaggerTests
{
    [Fact]
    public void Fresh_reading_with_stock_in_one_warehouse_is_not_flagged() =>
        Assert.Empty(Flag(Available(Reading("A"), Reading("B", dal: 0, atl: 1))));

    [Fact]
    public void Part_in_not_found_flags_the_line() =>
        Assert.Equal(
            [new RoutingFlag(2, "not found in stock API")],
            Flag(new StockResult.Available([Reading("A")], ["B"])));

    [Fact]
    public void Part_out_of_stock_in_all_warehouses_flags_the_line() =>
        Assert.Equal(
            [new RoutingFlag(2, "out of stock in all warehouses")],
            Flag(Available(Reading("A"), Reading("B", dal: 0))));

    [Theory]
    [InlineData(24 * 60, null)] // exactly the limit is still acceptable
    [InlineData(24 * 60 + 1, "stock reading is 24 h old")]
    [InlineData(49 * 60 + 30, "stock reading is 49 h old")]
    public void Stock_reading_older_than_the_limit_flags_the_line(int ageMinutes, string? expectedReason) =>
        Assert.Equal(
            expectedReason is null ? [] : [new RoutingFlag(2, expectedReason)],
            Flag(Available(Reading("A"), Reading("B", ageMinutes: ageMinutes))));

    [Fact]
    public void Line_that_is_both_out_of_stock_and_stale_gets_both_flags() =>
        Assert.Equal(
            [
                new RoutingFlag(2, "out of stock in all warehouses"),
                new RoutingFlag(2, "stock reading is 30 h old"),
            ],
            Flag(Available(Reading("A"), Reading("B", dal: 0, ageMinutes: 30 * 60))));

    [Fact]
    public void Part_missing_from_the_response_flags_the_line() =>
        Assert.Equal(
            [new RoutingFlag(2, "no reading returned by stock API")],
            Flag(Available(Reading("A"))));

    [Fact]
    public void Unavailable_stock_flags_the_whole_quote() =>
        Assert.Equal(
            [new RoutingFlag(null, "stock unavailable after retries")],
            Flag(new StockResult.Unavailable()));

    [Theory]
    [InlineData(36 * 60, null)]
    [InlineData(36 * 60 + 1, "reporting data is 36 h old")]
    [InlineData(50 * 60, "reporting data is 50 h old")]
    public void Reporting_export_older_than_the_limit_flags_the_whole_quote(int ageMinutes, string? expectedReason) =>
        Assert.Equal(
            expectedReason is null ? [] : [new RoutingFlag(null, expectedReason)],
            Flag(Available(Reading("A"), Reading("B")), exportAgeMinutes: ageMinutes));

    private static IReadOnlyList<RoutingFlag> Flag(StockResult stock, int exportAgeMinutes = 0) =>
        new StockFlagger(Rules, Clock).Flag(
            Draft(0m, Line(1, "A"), Line(2, "B")), stock, Now.AddMinutes(-exportAgeMinutes));

    private static StockResult Available(params StockReading[] readings) => new StockResult.Available(readings, []);

    private static StockReading Reading(string partNumber, int dal = 5, int atl = 0, int ageMinutes = 60) =>
        new(partNumber, new Dictionary<string, int> { ["DAL"] = dal, ["ATL"] = atl }, Now.AddMinutes(-ageMinutes));
}
