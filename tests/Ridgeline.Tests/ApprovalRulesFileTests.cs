using System.Text.Json;
using Ridgeline.Api.Infrastructure;
using Ridgeline.Api.Rules;
using Ridgeline.Core.Rules;

namespace Ridgeline.Tests;

public class ApprovalRulesFileTests
{
    [Fact]
    public void Shipped_file_holds_the_current_policy() =>
        Assert.Equal(
            new ApprovalRules
            {
                SpecialistOnlyMaxDiscountPct = 15m,
                ManagerMaxDiscountPct = 25m,
                LargeQuoteThresholdUsd = 25000m,
                DiscountBasis = DiscountBasis.List,
                MinExtractionConfidence = 0.85m,
                MaxStockAgeHours = 24,
                MaxReportingAgeHours = 36,
                DuplicateWindowHours = 24,
                Roles = new ApprovalRoles
                {
                    QuoteSpecialist = "quote_specialist",
                    RegionalManager = "regional_manager",
                    VpSales = "vp_sales",
                },
            },
            ApprovalRulesFile.Load(ApprovalRulesFile.DefaultPath));

    [Fact]
    public void Rules_are_read_from_the_repo_root() =>
        Assert.Equal(RepoPaths.Resolve("rules/approval-rules.json"), ApprovalRulesFile.DefaultPath);

    [Theory]
    [InlineData("\"managerMaxDiscountPct\"", "\"managerMaxDiscount\"")] // misspelled, so also missing
    [InlineData("\"list\"", "\"lst\"")]
    [InlineData("\"vp_sales\"", "null")]
    public void Invalid_file_is_rejected(string original, string replacement)
    {
        var json = File.ReadAllText(ApprovalRulesFile.DefaultPath);
        Assert.Contains(original, json);
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, json.Replace(original, replacement));
            Assert.Throws<JsonException>(() => ApprovalRulesFile.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
