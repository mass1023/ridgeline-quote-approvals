using Ridgeline.Core.Domain;
using Ridgeline.Core.Pricing;
using Ridgeline.Core.Routing;
using static Ridgeline.Tests.TestData;

namespace Ridgeline.Tests;

public class ApprovalRouterTests
{
    private const string WestManager = "WEST";
    private const string CentralManager = "CENTRAL";
    private const string EastManager = "EAST";
    private const string Director = "DIRECTOR";
    private const string Vp = "VP";

    [Fact]
    public void Discount_of_15_00_and_net_24999_99_needs_the_specialist_only() =>
        AssertSpecialistOnly(Route(15.00m, 24_999.99m));

    [Theory]
    [InlineData("West", WestManager)]
    [InlineData("Central", CentralManager)]
    [InlineData("East", EastManager)]
    public void Discount_of_15_01_goes_to_the_regional_manager_of_the_customers_region(
        string region, string expectedApprover) =>
        AssertApprover(expectedApprover, Route(15.01m, 100m, region: region));

    [Fact]
    public void Discount_of_10_with_net_exactly_25000_goes_to_the_regional_manager() =>
        AssertApprover(CentralManager, Route(10m, 25_000.00m));

    [Fact]
    public void Discount_of_25_00_goes_to_the_regional_manager() =>
        AssertApprover(CentralManager, Route(25.00m, 100m));

    [Fact]
    public void Discount_of_25_01_goes_to_the_vp_of_sales() =>
        AssertApprover(Vp, Route(25.01m, 100m));

    [Fact]
    public void Manager_out_of_office_today_routes_to_their_backup() =>
        AssertApprover(Director, Route(20m, 100m, Absent(CentralManager, "2026-10-10", "2026-10-14")));

    [Fact]
    public void Backup_also_out_of_office_routes_to_the_backups_backup() =>
        AssertApprover(Vp, Route(20m, 100m,
            Absent(Director, "2026-10-10", "2026-10-14", Absent(CentralManager, "2026-10-10", "2026-10-14"))));

    [Theory]
    [InlineData("2026-10-12", "2026-10-16", Director)] // today is the first day
    [InlineData("2026-10-08", "2026-10-12", Director)] // today is the last day
    [InlineData("2026-10-13", "2026-10-16", CentralManager)] // starts tomorrow
    [InlineData("2026-10-08", "2026-10-11", CentralManager)] // ended yesterday
    public void Out_of_office_dates_are_inclusive(string from, string to, string expectedApprover) =>
        AssertApprover(expectedApprover, Route(20m, 100m, Absent(CentralManager, from, to)));

    [Theory]
    [InlineData(0.84, true)]
    [InlineData(0.85, false)]
    public void Extraction_confidence_below_0_85_flags_the_line(decimal confidence, bool flagged)
    {
        var draft = Draft(0m, Line(1, "A"), Line(2, "B", confidence: confidence));

        var result = Route(0m, 100m, draft: draft);

        int?[] expectedLines = flagged ? [2] : [];
        Assert.Equal(expectedLines, result.Flags.Select(f => f.Line));
    }

    private static RoutingResult Route(
        decimal effectiveDiscountPct,
        decimal netTotal,
        List<Approver>? approvers = null,
        string region = "Central",
        DraftQuote? draft = null)
    {
        var reporting = new FakeReportingData
        {
            Customers = [Customer(region)],
            Approvers = approvers ?? Everyone(),
        };

        return new ApprovalRouter(reporting, Rules, Clock).Route(
            draft ?? Draft(0m, Line(1, "A")),
            new PricedQuote(netTotal, effectiveDiscountPct, []));
    }

    // Backups: every manager -> director -> VP, as in approvers.csv.
    private static List<Approver> Everyone() =>
    [
        new(WestManager, "West manager", "regional_manager", "West", Director, null, null),
        new(CentralManager, "Central manager", "regional_manager", "Central", Director, null, null),
        new(EastManager, "East manager", "regional_manager", "East", Director, null, null),
        new(Director, "Director", "sales_operations_director", "ALL", Vp, null, null),
        new(Vp, "VP", "vp_sales", "ALL", null, null, null),
    ];

    private static List<Approver> Absent(string approverId, string from, string to, List<Approver>? approvers = null) =>
        (approvers ?? Everyone())
            .Select(a => a.ApproverId == approverId
                ? a with { OutOfOfficeFrom = DateOnly.Parse(from), OutOfOfficeTo = DateOnly.Parse(to) }
                : a)
            .ToList();

    private static void AssertSpecialistOnly(RoutingResult result)
    {
        Assert.Equal(RoutingStatus.SpecialistOnly, result.Status);
        Assert.Null(result.ApproverId);
    }

    private static void AssertApprover(string expectedApproverId, RoutingResult result)
    {
        Assert.Equal(RoutingStatus.ApproverRequired, result.Status);
        Assert.Equal(expectedApproverId, result.ApproverId);
    }
}
