using Ridgeline.Core.Domain;

namespace Ridgeline.Core.Processing;

/// <summary>What is needed to recognize a duplicate of a draft, whether it is new or already stored.</summary>
public sealed record ReceivedDraft(string DraftId, string RfqId, string LinesHash, DateTimeOffset ReceivedAt)
{
    public static ReceivedDraft From(DraftQuote draft) =>
        new(draft.DraftId, draft.RfqId, Processing.LinesHash.Compute(draft.Lines), draft.CreatedAt);
}
