using Ridgeline.Api.Infrastructure;
using Ridgeline.Api.Reporting;
using Ridgeline.Core.Domain;

namespace Ridgeline.Tests;

public class CsvReportingDataTests
{
    private readonly CsvReportingData _data = new(RepoPaths.Resolve("data/reporting_db"));

    [Fact]
    public void Product_with_a_quoted_description_is_read_in_full() =>
        Assert.Equal(
            new Product("RL183810", "Deep groove ball bearing 6201-2RS, rubber sealed both sides",
                "Bearings", "EA", 6.10m, "active", null, "DAL"),
            _data.GetProduct("RL183810"));

    [Fact]
    public void Discontinued_product_names_its_replacement() =>
        Assert.Equal("RL120374", _data.GetProduct("RL150432")!.ReplacedBy);

    [Fact]
    public void Customer_is_read() =>
        Assert.Equal(new Customer("C1003", "Mesa Fabrication", "West", "contract"), _data.GetCustomer("C1003"));

    [Fact]
    public void Expired_contract_price_is_still_returned() =>
        Assert.Equal(
            [new ContractPrice("C1003", "RL171482", 6.89m, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31))],
            _data.GetContractPrices("C1003", "RL171482"));

    [Fact]
    public void Unknown_keys_return_null_or_empty()
    {
        Assert.Null(_data.GetProduct("nope"));
        Assert.Null(_data.GetCustomer("nope"));
        Assert.Empty(_data.GetContractPrices("C1002", "RL171482"));
    }

    [Fact]
    public void Approvers_are_read_with_optional_fields()
    {
        var approvers = _data.GetApprovers();

        Assert.Equal(8, approvers.Count);
        Assert.Contains(
            new Approver("U02", "Tom Becker", "regional_manager", "Central", "U04",
                new DateOnly(2026, 10, 12), new DateOnly(2026, 10, 16)),
            approvers);
        Assert.Contains(new Approver("U05", "Dana Whitfield", "vp_sales", "ALL", null, null, null), approvers);
    }

    [Fact]
    public void Export_time_comes_from_the_metadata_file() =>
        Assert.Equal(DateTimeOffset.Parse("2026-10-11T02:00:00-05:00"), _data.ExportedAt);
}
