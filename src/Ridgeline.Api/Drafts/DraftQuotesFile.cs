using System.Text.Json;
using Ridgeline.Api.Infrastructure;
using Ridgeline.Core.Domain;

namespace Ridgeline.Api.Drafts;

/// <summary>Reads draft_quotes.json.</summary>
public static class DraftQuotesFile
{
    public static async Task<IReadOnlyList<DraftQuote>> LoadAsync(
        string path, CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(path);
        var content = await JsonSerializer.DeserializeAsync<Content>(stream, JsonDefaults.SnakeCase, cancellationToken)
            ?? throw new InvalidDataException($"{path} is empty.");
        return content.Drafts;
    }

    private sealed record Content(IReadOnlyList<DraftQuote> Drafts);
}
