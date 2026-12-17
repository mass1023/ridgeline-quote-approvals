using Ridgeline.Core.Domain;
using Ridgeline.Core.Pricing;
using Ridgeline.Core.Rules;
using static Ridgeline.Tests.TestData;

namespace Ridgeline.Tests;

public class QuotePricerTests
{
    [Theory]
    [InlineData("2026-01-01", "2026-12-31")]
    [InlineData("2026-10-12", "2026-12-31")] // first day
    [InlineData("2026-01-01", "2026-10-12")] // last day
    public void Valid_contract_price_is_used_instead_of_list_price(string validFrom, string validTo)
    {
        var priced = Price(
            Draft(0m, Line(1, "A")),
            [Product("A", 10m)],
            [Contract("A", 8m, validFrom, validTo)]);

        Assert.Equal(8m, priced.NetTotal);
        Assert.Empty(priced.Flags);
    }

    [Fact]
    public void Expired_contract_uses_list_price_and_flags_the_line()
    {
        var priced = Price(
            Draft(0m, Line(1, "A"), Line(2, "B")),
            [Product("A", 10m), Product("B", 20m)],
            [Contract("A", 8m), Contract("B", 15m, "2025-01-01", "2026-10-11")]);

        Assert.Equal(28m, priced.NetTotal); // 8 contract + 20 list
        Assert.Equal(2, Assert.Single(priced.Flags).Line);
    }

    [Theory]
    [InlineData(true, 7.20)]
    [InlineData(false, 9.00)]
    public void Proposed_discount_is_applied_on_top_of_the_line_price(bool hasContract, decimal expectedNet)
    {
        var priced = Price(
            Draft(10m, Line(1, "A")),
            [Product("A", 10m)],
            hasContract ? [Contract("A", 8m)] : []);

        Assert.Equal(expectedNet, priced.NetTotal);
    }

    [Fact]
    public void Effective_discount_compares_net_with_total_at_list_price_to_2_decimals()
    {
        var priced = Price(Draft(5m, Line(1, "A")), [Product("A", 7m)], [Contract("A", 6m)]);

        Assert.Equal(18.57m, priced.EffectiveDiscountPct); // 1 - 5.70 / 7.00 = 18.5714...%
    }

    [Theory]
    [InlineData(DiscountBasis.List, 16.00)] // 1 - 25.20 / 30
    [InlineData(DiscountBasis.Contract, 10.00)] // 1 - 25.20 / 28
    public void Effective_discount_follows_the_discount_basis(DiscountBasis basis, decimal expectedPct)
    {
        // A has a valid contract; B has none, so its line price is the list price on either basis.
        var priced = Price(
            Draft(10m, Line(1, "A"), Line(2, "B")),
            [Product("A", 10m), Product("B", 20m)],
            [Contract("A", 8m)],
            Rules with { DiscountBasis = basis });

        Assert.Equal(expectedPct, priced.EffectiveDiscountPct);
    }

    [Fact]
    public void Discounted_unit_price_is_not_rounded()
    {
        var priced = Price(Draft(5m, Line(1, "A", quantity: 100)), [Product("A", 1.01m)]);

        Assert.Equal(95.95m, priced.NetTotal); // a unit price rounded to 0.96 would give 96.00
    }

    [Fact]
    public void Net_total_is_rounded_away_from_zero()
    {
        var priced = Price(Draft(50m, Line(1, "A")), [Product("A", 0.25m)]);

        Assert.Equal(0.13m, priced.NetTotal); // banker's rounding would give 0.12
    }

    [Fact]
    public void Net_total_is_rounded_once_at_the_end()
    {
        var priced = Price(Draft(50m, Line(1, "A"), Line(2, "A")), [Product("A", 0.25m)]);

        Assert.Equal(0.25m, priced.NetTotal); // rounding each line would give 0.26
    }

    private static PricedQuote Price(
        DraftQuote draft, List<Product> products, List<ContractPrice>? contracts = null, ApprovalRules? rules = null)
    {
        var reporting = new FakeReportingData
        {
            Customers = [Customer()],
            Products = products,
            ContractPrices = contracts ?? [],
        };

        return new QuotePricer(reporting, rules ?? Rules, Clock).Price(draft);
    }
}
