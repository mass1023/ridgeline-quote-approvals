using Ridgeline.Core.Rules;

namespace Ridgeline.Core.Processing;

/// <summary>Finds drafts that repeat an earlier one: same RFQ and same lines within the duplicate window.</summary>
public sealed class DuplicateDetector(ApprovalRules rules)
{
    /// <summary>
    /// Maps each duplicate's draft id to the original's. A draft is compared with the latest matching one
    /// before it, even if that is itself a duplicate, but always points to the first of the series.
    /// </summary>
    public IReadOnlyDictionary<string, string> FindOriginals(IEnumerable<ReceivedDraft> drafts)
    {
        var window = TimeSpan.FromHours(rules.DuplicateWindowHours);
        var originals = new Dictionary<string, string>();

        foreach (var matching in drafts.DistinctBy(d => d.DraftId).GroupBy(d => (d.RfqId, d.LinesHash)))
        {
            ReceivedDraft? previous = null;
            var originalId = "";

            // The id breaks ties, so that the same drafts always give the same answer.
            foreach (var draft in matching.OrderBy(d => d.ReceivedAt).ThenBy(d => d.DraftId, StringComparer.Ordinal))
            {
                if (previous is not null && draft.ReceivedAt - previous.ReceivedAt <= window)
                {
                    originals.Add(draft.DraftId, originalId);
                }
                else
                {
                    originalId = draft.DraftId;
                }

                previous = draft;
            }
        }

        return originals;
    }
}
