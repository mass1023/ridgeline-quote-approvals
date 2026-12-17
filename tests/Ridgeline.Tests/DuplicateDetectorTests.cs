using Ridgeline.Core.Domain;
using Ridgeline.Core.Processing;
using static Ridgeline.Tests.TestData;

namespace Ridgeline.Tests;

public class DuplicateDetectorTests
{
    private static readonly DraftLine[] Lines = [Line(1, "A", 3), Line(2, "B", 5)];

    [Fact]
    public void Same_rfq_and_same_lines_in_any_order_is_a_duplicate_of_the_earlier_draft()
    {
        var originals = Find(
            Received("second", hoursLater: 1, lines: [Line(1, "B", 5), Line(2, "A", 3)]),
            Received("first"));

        Assert.Equal(new Dictionary<string, string> { ["second"] = "first" }, originals);
    }

    [Theory]
    [InlineData("A", 4)]
    [InlineData("C", 3)]
    public void Same_rfq_with_different_lines_is_not_a_duplicate(string part, int quantity) =>
        Assert.Empty(Find(
            Received("first"),
            Received("second", hoursLater: 1, lines: [Line(1, part, quantity), Line(2, "B", 5)])));

    [Fact]
    public void Same_lines_for_another_rfq_is_not_a_duplicate() =>
        Assert.Empty(Find(Received("first"), Received("second", hoursLater: 1, rfqId: "RFQ-2")));

    [Theory]
    [InlineData(24, true)]
    [InlineData(24.01, false)]
    public void Drafts_more_than_24_hours_apart_are_not_duplicates(double hoursLater, bool isDuplicate) =>
        Assert.Equal(isDuplicate, Find(Received("first"), Received("second", hoursLater)).ContainsKey("second"));

    [Fact]
    public void Repeated_duplicates_all_point_to_the_original() =>
        Assert.Equal(
            new Dictionary<string, string> { ["second"] = "first", ["third"] = "first" },
            Find(Received("first"), Received("second", 20), Received("third", 40)));

    [Fact]
    public void Draft_is_not_a_duplicate_of_itself() =>
        Assert.Empty(Find(Received("first"), Received("first")));

    private static IReadOnlyDictionary<string, string> Find(params ReceivedDraft[] drafts) =>
        new DuplicateDetector(Rules).FindOriginals(drafts);

    private static ReceivedDraft Received(
        string draftId, double hoursLater = 0, string rfqId = "RFQ-1", DraftLine[]? lines = null) =>
        new(draftId, rfqId, LinesHash.Compute(lines ?? Lines), Now.AddHours(hoursLater));
}
