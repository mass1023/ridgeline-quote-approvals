using System.Text.Json;
using Ridgeline.Api.Infrastructure;
using Ridgeline.Core.Routing;

namespace Ridgeline.Api.Drafts;

/// <summary>One entry of outputs/routing_results.json.</summary>
public sealed record RoutingResultOutput(
    string DraftId,
    RoutingStatus Status,
    decimal NetTotal,
    decimal EffectiveDiscountPct,
    string? ApproverId,
    IReadOnlyList<RoutingFlag> SpecialistReviewFlags,
    string? DuplicateOf)
{
    public static RoutingResultOutput From(RoutingResult result) => new(
        result.DraftId,
        result.Status,
        result.NetTotal,
        result.EffectiveDiscountPct,
        result.ApproverId,
        result.Flags,
        result.DuplicateOf);
}

public static class RoutingResultsFile
{
    private static readonly JsonSerializerOptions Indented = new(JsonDefaults.SnakeCase) { WriteIndented = true };

    public static async Task WriteAsync(
        string path, IReadOnlyList<RoutingResultOutput> results, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Written next to the target and then moved, so a reader never sees half a file.
        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = File.Create(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(stream, results, Indented, cancellationToken);
            }

            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
