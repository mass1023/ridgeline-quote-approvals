using Dapper;
using Microsoft.Data.Sqlite;
using Ridgeline.Api.Infrastructure;
using Ridgeline.Api.Persistence;
using Ridgeline.Core.Approvals;
using Ridgeline.Core.Routing;

namespace Ridgeline.Tests;

public sealed class QuoteRepositoryTests : IDisposable
{
    private static readonly Quote Quote = new(
        "DQ-1", "RFQ-1", "C1", QuoteStatus.PendingSpecialist, 24_999.90m, 15.10m, "U01",
        [new RoutingFlag(2, "a line"), new RoutingFlag(null, "the whole quote")],
        null, "hash", TestData.Now, 1);

    private readonly TemporaryFolder _folder = new();
    private readonly QuoteRepository _repository;

    public QuoteRepositoryTests()
    {
        _repository = new QuoteRepository(new AppPaths(_folder.File("test.db"), "", ""));
        _repository.CreateTablesIfMissing();
        _repository.AddNew([Quote], "S01", TestData.Now);
    }

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Stored_quote_is_read_back_unchanged()
    {
        var stored = _repository.Find("DQ-1")!;

        Assert.Equal(Quote.Flags, stored.Flags);
        Assert.Equal(Quote with { Flags = stored.Flags }, stored);
        Assert.Equal("24999.90", FormattableString.Invariant($"{stored.NetTotal}"));
    }

    [Fact]
    public void Creating_tables_again_keeps_the_data()
    {
        _repository.CreateTablesIfMissing();

        Assert.NotNull(_repository.Find("DQ-1"));
    }

    [Fact]
    public void Second_change_from_the_same_version_is_refused_and_not_audited()
    {
        Assert.NotNull(Approve(Quote));
        Assert.Null(Approve(Quote));

        Assert.Equal(2, _repository.Find("DQ-1")!.Version);
        Assert.Equal(["processed", "routed", "approved"], _repository.ListAudit("DQ-1").Select(a => a.Action));
    }

    [Theory]
    [InlineData("UPDATE audit_log SET actor_id = 'X'")]
    [InlineData("DELETE FROM audit_log")]
    public void Audit_log_is_append_only(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={_folder.File("test.db")}");

        var error = Assert.Throws<SqliteException>(() => connection.Execute(sql));
        Assert.Contains("append only", error.Message);
    }

    private Quote? Approve(Quote quote) => _repository.TryChangeStatus(
        quote, QuoteStatus.PendingApprover, AuditAction.Approved, "S01", new { }, TestData.Now);
}
