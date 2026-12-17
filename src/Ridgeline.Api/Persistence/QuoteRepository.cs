using System.Globalization;
using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;
using Ridgeline.Api.Infrastructure;
using Ridgeline.Core.Approvals;
using Ridgeline.Core.Routing;

namespace Ridgeline.Api.Persistence;

/// <summary>
/// All SQL lives here. Methods are synchronous because SQLite has no real asynchronous I/O.
/// Decimals are stored as text to stay exact, and times as UTC ISO 8601 text so that they sort correctly.
/// </summary>
public sealed class QuoteRepository(AppPaths paths)
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS quotes (
            draft_id TEXT NOT NULL PRIMARY KEY,
            rfq_id TEXT NOT NULL,
            customer_id TEXT NOT NULL,
            status TEXT NOT NULL,
            net_total TEXT NOT NULL,
            effective_discount_pct TEXT NOT NULL,
            approver_id TEXT NULL,
            flags_json TEXT NOT NULL,
            duplicate_of TEXT NULL,
            lines_hash TEXT NOT NULL,
            received_at TEXT NOT NULL,
            version INTEGER NOT NULL
        );

        CREATE TABLE IF NOT EXISTS audit_log (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            quote_id TEXT NOT NULL REFERENCES quotes (draft_id),
            actor_id TEXT NOT NULL,
            action TEXT NOT NULL,
            status_before TEXT NULL,
            status_after TEXT NOT NULL,
            details_json TEXT NOT NULL,
            at TEXT NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_audit_log_quote_id ON audit_log (quote_id);

        CREATE TRIGGER IF NOT EXISTS audit_log_no_update BEFORE UPDATE ON audit_log
        BEGIN SELECT RAISE(ABORT, 'audit_log is append only'); END;

        CREATE TRIGGER IF NOT EXISTS audit_log_no_delete BEFORE DELETE ON audit_log
        BEGIN SELECT RAISE(ABORT, 'audit_log is append only'); END;
        """;

    private const string SelectQuotes = """
        SELECT draft_id AS DraftId, rfq_id AS RfqId, customer_id AS CustomerId, status AS Status,
               net_total AS NetTotal, effective_discount_pct AS EffectiveDiscountPct,
               approver_id AS ApproverId, flags_json AS FlagsJson, duplicate_of AS DuplicateOf,
               lines_hash AS LinesHash, received_at AS ReceivedAt, version AS Version
        FROM quotes
        """;

    private readonly string _connectionString =
        new SqliteConnectionStringBuilder { DataSource = paths.Database }.ToString();

    public void CreateTablesIfMissing()
    {
        using var connection = Open();
        connection.Execute(Schema);
    }

    /// <summary>
    /// Saves the quotes that aren't stored yet, with their "processed" and "routed" audit entries, all or
    /// nothing. Stored quotes stay as they are, so processing again can't undo an approval.
    /// </summary>
    /// <returns>How many quotes were new.</returns>
    public int AddNew(IReadOnlyList<Quote> quotes, string actorId, DateTimeOffset at)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        var created = 0;
        foreach (var quote in quotes)
        {
            var inserted = connection.Execute(
                """
                INSERT INTO quotes (draft_id, rfq_id, customer_id, status, net_total, effective_discount_pct,
                                    approver_id, flags_json, duplicate_of, lines_hash, received_at, version)
                VALUES (@DraftId, @RfqId, @CustomerId, @Status, @NetTotal, @EffectiveDiscountPct,
                        @ApproverId, @FlagsJson, @DuplicateOf, @LinesHash, @ReceivedAt, @Version)
                ON CONFLICT (draft_id) DO NOTHING
                """,
                new
                {
                    quote.DraftId,
                    quote.RfqId,
                    quote.CustomerId,
                    quote.Status,
                    NetTotal = ToText(quote.NetTotal),
                    EffectiveDiscountPct = ToText(quote.EffectiveDiscountPct),
                    quote.ApproverId,
                    FlagsJson = JsonSerializer.Serialize(quote.Flags, JsonDefaults.SnakeCase),
                    quote.DuplicateOf,
                    quote.LinesHash,
                    ReceivedAt = ToText(quote.ReceivedAt),
                    quote.Version,
                },
                transaction);

            if (inserted == 0)
            {
                continue;
            }

            created++;
            AddAudit(connection, transaction, quote.DraftId, actorId, AuditAction.Processed, null, quote.Status,
                new { quote.NetTotal, quote.EffectiveDiscountPct, quote.Flags }, at);
            AddAudit(connection, transaction, quote.DraftId, actorId, AuditAction.Routed, quote.Status, quote.Status,
                new { quote.ApproverId, quote.DuplicateOf }, at);
        }

        transaction.Commit();
        return created;
    }

    public IReadOnlyList<Quote> List(string? status)
    {
        using var connection = Open();
        return connection
            .Query<QuoteRow>(
                $"{SelectQuotes} WHERE @status IS NULL OR status = @status ORDER BY draft_id", new { status })
            .Select(row => row.ToQuote())
            .ToList();
    }

    public Quote? Find(string draftId)
    {
        using var connection = Open();
        return connection
            .QuerySingleOrDefault<QuoteRow>($"{SelectQuotes} WHERE draft_id = @draftId", new { draftId })
            ?.ToQuote();
    }

    public IReadOnlyList<AuditEntry> ListAudit(string draftId)
    {
        using var connection = Open();
        return connection
            .Query<AuditRow>(
                """
                SELECT id AS Id, quote_id AS QuoteId, actor_id AS ActorId, action AS Action,
                       status_before AS StatusBefore, status_after AS StatusAfter,
                       details_json AS DetailsJson, at AS At
                FROM audit_log
                WHERE quote_id = @draftId
                ORDER BY id
                """,
                new { draftId })
            .Select(row => row.ToEntry())
            .ToList();
    }

    /// <summary>
    /// Moves the quote to a new status and records it, in one transaction. Does nothing if the quote has
    /// changed since it was read.
    /// </summary>
    /// <returns>The updated quote, or null if someone else changed it first.</returns>
    public Quote? TryChangeStatus(
        Quote quote, string newStatus, string action, string actorId, object details, DateTimeOffset at)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        var updated = connection.Execute(
            """
            UPDATE quotes SET status = @newStatus, version = version + 1
            WHERE draft_id = @DraftId AND status = @expected AND version = @Version
            """,
            new { newStatus, quote.DraftId, expected = quote.Status, quote.Version },
            transaction);

        if (updated == 0)
        {
            return null;
        }

        AddAudit(connection, transaction, quote.DraftId, actorId, action, quote.Status, newStatus, details, at);
        transaction.Commit();
        return quote with { Status = newStatus, Version = quote.Version + 1 };
    }

    private static void AddAudit(
        SqliteConnection connection, SqliteTransaction transaction, string quoteId, string actorId, string action,
        string? statusBefore, string statusAfter, object details, DateTimeOffset at) =>
        connection.Execute(
            """
            INSERT INTO audit_log (quote_id, actor_id, action, status_before, status_after, details_json, at)
            VALUES (@quoteId, @actorId, @action, @statusBefore, @statusAfter, @detailsJson, @at)
            """,
            new
            {
                quoteId,
                actorId,
                action,
                statusBefore,
                statusAfter,
                detailsJson = JsonSerializer.Serialize(details, JsonDefaults.SnakeCase),
                at = ToText(at),
            },
            transaction);

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private static string ToText(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    private static string ToText(DateTimeOffset value) =>
        value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ToTime(string text) =>
        DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private sealed class QuoteRow
    {
        public string DraftId { get; init; } = "";
        public string RfqId { get; init; } = "";
        public string CustomerId { get; init; } = "";
        public string Status { get; init; } = "";
        public string NetTotal { get; init; } = "";
        public string EffectiveDiscountPct { get; init; } = "";
        public string? ApproverId { get; init; }
        public string FlagsJson { get; init; } = "";
        public string? DuplicateOf { get; init; }
        public string LinesHash { get; init; } = "";
        public string ReceivedAt { get; init; } = "";
        public int Version { get; init; }

        public Quote ToQuote() => new(
            DraftId,
            RfqId,
            CustomerId,
            Status,
            decimal.Parse(NetTotal, CultureInfo.InvariantCulture),
            decimal.Parse(EffectiveDiscountPct, CultureInfo.InvariantCulture),
            ApproverId,
            JsonSerializer.Deserialize<List<RoutingFlag>>(FlagsJson, JsonDefaults.SnakeCase)!,
            DuplicateOf,
            LinesHash,
            ToTime(ReceivedAt),
            Version);
    }

    private sealed class AuditRow
    {
        public long Id { get; init; }
        public string QuoteId { get; init; } = "";
        public string ActorId { get; init; } = "";
        public string Action { get; init; } = "";
        public string? StatusBefore { get; init; }
        public string StatusAfter { get; init; } = "";
        public string DetailsJson { get; init; } = "";
        public string At { get; init; } = "";

        public AuditEntry ToEntry() => new(
            Id, QuoteId, ActorId, Action, StatusBefore, StatusAfter,
            JsonSerializer.Deserialize<JsonElement>(DetailsJson), ToTime(At));
    }
}
