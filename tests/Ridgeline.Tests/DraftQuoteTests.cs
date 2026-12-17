using System.Text.Json;
using Ridgeline.Api.Infrastructure;
using Ridgeline.Core.Domain;

namespace Ridgeline.Tests;

public class DraftQuoteTests
{
    [Fact]
    public void Records_match_every_field_in_the_sample_drafts()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Strict)
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        };
        using var file = JsonDocument.Parse(File.ReadAllText(RepoPaths.Resolve("data/draft_quotes.json")));

        var drafts = file.RootElement.GetProperty("drafts").Deserialize<List<DraftQuote>>(options)!;

        Assert.Equal(10, drafts.Count);
        Assert.Equal(DateTimeOffset.Parse("2026-10-12T08:05:00-05:00"), drafts[0].CreatedAt);
        Assert.Equal(
            new DraftLine(1, "RL104165", "Deep groove ball bearing 6205-2RS, rubber sealed both sides", 30, "EA", 0.97m),
            drafts[0].Lines[0]);
        Assert.Equal("resubmitted by extraction service after a timeout", drafts[9].Note);
    }
}
