namespace Ridgeline.Api.Infrastructure;

/// <summary>Files the API works with. Relative paths start at the repo root.</summary>
public sealed record AppPaths(string Database, string Drafts, string RoutingResults)
{
    public static AppPaths From(IConfiguration configuration) => new(
        RepoPaths.Resolve(configuration["DATABASE_PATH"] ?? "ridgeline.db"),
        RepoPaths.Resolve("data/draft_quotes.json"),
        RepoPaths.Resolve(configuration["ROUTING_RESULTS_PATH"] ?? "outputs/routing_results.json"));
}
