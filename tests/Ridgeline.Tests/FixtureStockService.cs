using System.Text.Json;
using Ridgeline.Api.Infrastructure;
using Ridgeline.Core.Stock;

namespace Ridgeline.Tests;

/// <summary>Answers from data/stock_fixture.json, the mock API's own data, without HTTP.</summary>
internal sealed class FixtureStockService : IStockService
{
    private static readonly Dictionary<string, StockReading> Fixture =
        JsonSerializer.Deserialize<Dictionary<string, StockReading>>(
            File.ReadAllText(RepoPaths.Resolve("data/stock_fixture.json")), JsonDefaults.SnakeCase)!;

    public Task<StockResult> GetStockAsync(
        IReadOnlyCollection<string> partNumbers, CancellationToken cancellationToken = default) =>
        Task.FromResult<StockResult>(new StockResult.Available(
            partNumbers.Where(Fixture.ContainsKey).Select(part => Fixture[part]).ToList(),
            partNumbers.Where(part => !Fixture.ContainsKey(part)).ToList()));
}
