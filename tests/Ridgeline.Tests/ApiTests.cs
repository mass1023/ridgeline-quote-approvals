using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Ridgeline.Api.Persistence;
using Ridgeline.Core.Approvals;
using Ridgeline.Core.Processing;
using Ridgeline.Core.Stock;

namespace Ridgeline.Tests;

/// <summary>Runs the whole API in memory on the sample data, with fixture stock and a temporary database.</summary>
public sealed class ApiTests : IDisposable
{
    // From the sample data: DQ-24101 needs the specialist only; DQ-24102 also needs manager U01.
    private const string SpecialistOnly = "DQ-24101";
    private const string NeedsManager = "DQ-24102";

    private readonly TemporaryFolder _folder = new();
    private readonly WebApplicationFactory<Program> _factory;

    public ApiTests() => _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
    {
        host.UseSetting("DATABASE_PATH", _folder.File("test.db"));
        host.UseSetting("ROUTING_RESULTS_PATH", _folder.File("outputs/routing_results.json"));
        host.ConfigureTestServices(services => services.AddSingleton<IStockService, FixtureStockService>());
    });

    public void Dispose()
    {
        _factory.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task Processing_writes_one_result_per_draft_in_order_with_nulls()
    {
        Assert.Equal(10, (await ProcessDrafts()).GetProperty("created").GetInt32());

        using var file = JsonDocument.Parse(File.ReadAllText(_folder.File("outputs/routing_results.json")));
        var results = file.RootElement.EnumerateArray().ToList();

        Assert.Equal(
            Enumerable.Range(24101, 10).Select(n => $"DQ-{n}"),
            results.Select(r => r.GetProperty("draft_id").GetString()));
        Assert.Equal(
            ["draft_id", "status", "net_total", "effective_discount_pct", "approver_id", "specialist_review_flags", "duplicate_of"],
            results[0].EnumerateObject().Select(p => p.Name));
        Assert.Equal("specialist_only", results[0].GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, results[0].GetProperty("approver_id").ValueKind);
        Assert.Equal("out of stock in all warehouses",
            results[7].GetProperty("specialist_review_flags")[0].GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Processing_again_keeps_approvals()
    {
        await ProcessDrafts();
        await Approve(SpecialistOnly, "S01");

        var second = await ProcessDrafts();

        Assert.Equal(0, second.GetProperty("created").GetInt32());
        Assert.Equal(10, second.GetProperty("already_stored").GetInt32());
        Assert.Equal("approved", await StatusOf(SpecialistOnly));
    }

    [Fact]
    public async Task Specialist_approval_is_enough_when_no_approver_is_required()
    {
        await ProcessDrafts();

        Assert.Equal(HttpStatusCode.OK, (await Approve(SpecialistOnly, "S02")).StatusCode);
        Assert.Equal("approved", await StatusOf(SpecialistOnly));
    }

    [Fact]
    public async Task Specialist_then_routed_approver_and_every_step_is_audited()
    {
        await ProcessDrafts();

        Assert.Equal(HttpStatusCode.Forbidden, (await Approve(NeedsManager, "U01")).StatusCode); // not their turn yet
        Assert.Equal(HttpStatusCode.OK, (await Approve(NeedsManager, "S01")).StatusCode);
        Assert.Equal("pending_approver", await StatusOf(NeedsManager));

        Assert.Equal(HttpStatusCode.Forbidden, (await Approve(NeedsManager, "S01")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Approve(NeedsManager, "U05")).StatusCode); // senior, but not routed
        Assert.Equal(HttpStatusCode.OK, (await Approve(NeedsManager, "U01")).StatusCode);
        Assert.Equal("approved", await StatusOf(NeedsManager));

        var audit = await GetJson($"/quotes/{NeedsManager}/audit");
        Assert.Equal(
            [
                "S01 processed  -> pending_specialist",
                "S01 routed pending_specialist -> pending_specialist",
                "S01 approved pending_specialist -> pending_approver",
                "U01 approved pending_approver -> approved",
            ],
            audit.EnumerateArray().Select(a =>
                $"{a.GetProperty("actor_id")} {a.GetProperty("action")} {a.GetProperty("status_before")} -> {a.GetProperty("status_after")}"));
        Assert.All(audit.EnumerateArray(), a => Assert.Equal(TestData.Now, a.GetProperty("at").GetDateTimeOffset()));
    }

    [Fact]
    public async Task Rejection_records_the_reason_and_is_final()
    {
        await ProcessDrafts();

        Assert.Equal(HttpStatusCode.BadRequest, (await Reject(NeedsManager, "S01", " ")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Reject(NeedsManager, "S01", "price too low")).StatusCode);

        Assert.Equal("rejected", await StatusOf(NeedsManager));
        var lastEntry = (await GetJson($"/quotes/{NeedsManager}/audit")).EnumerateArray().Last();
        Assert.Equal("price too low", lastEntry.GetProperty("details").GetProperty("reason").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await Approve(NeedsManager, "S01")).StatusCode);
    }

    [Fact]
    public async Task Simultaneous_approvals_count_once()
    {
        await ProcessDrafts();

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 8).Select(_ => Task.Run(() => Approve(SpecialistOnly, "S01"))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var audit = await GetJson($"/quotes/{SpecialistOnly}/audit");
        Assert.Single(audit.EnumerateArray(), a => a.GetProperty("action").GetString() == "approved");
    }

    [Fact]
    public async Task Duplicate_is_stored_without_an_approval_step()
    {
        await ProcessDrafts();

        Assert.Equal("duplicate", await StatusOf("DQ-24110"));
        Assert.Equal(HttpStatusCode.Conflict, (await Approve("DQ-24110", "S01")).StatusCode);
    }

    [Fact]
    public async Task Duplicate_of_a_quote_stored_earlier_is_detected()
    {
        // Same RFQ and lines as DQ-24101, but no longer in the drafts file.
        var hash = LinesHash.Compute(
            [TestData.Line(1, "RL104165", 30), TestData.Line(2, "RL134671", 8), TestData.Line(3, "RL159429", 2)]);
        _factory.Services.GetRequiredService<QuoteRepository>().AddNew(
            [new Quote("DQ-1", "RFQ-1009", "C1002", QuoteStatus.Approved, 435.23m, 8m, null, [], null, hash, TestData.Now.AddHours(-12), 1)],
            "S01",
            TestData.Now);

        await ProcessDrafts();

        var quote = await GetJson($"/quotes/{SpecialistOnly}");
        Assert.Equal("duplicate", quote.GetProperty("status").GetString());
        Assert.Equal("DQ-1", quote.GetProperty("duplicate_of").GetString());
    }

    [Fact]
    public async Task List_can_be_filtered_by_status()
    {
        await ProcessDrafts();
        await Approve(SpecialistOnly, "S01");

        Assert.Equal(10, (await GetJson("/quotes")).GetArrayLength());
        Assert.Equal(
            SpecialistOnly,
            Assert.Single((await GetJson("/quotes?status=approved")).EnumerateArray()).GetProperty("draft_id").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, "/quotes?status=nope", "S01")).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("X99")]
    public async Task Unknown_user_gets_401(string? userId)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, "/drafts/process", userId)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "/quotes", userId)).StatusCode);
    }

    [Fact]
    public async Task Unknown_quote_gets_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "/quotes/nope", "S01")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "/quotes/nope/audit", "S01")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Approve("nope", "S01")).StatusCode);
    }

    private async Task<JsonElement> ProcessDrafts()
    {
        var response = await Send(HttpMethod.Post, "/drafts/process", "S01");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private Task<HttpResponseMessage> Approve(string id, string userId) =>
        Send(HttpMethod.Post, $"/quotes/{id}/approve", userId);

    private Task<HttpResponseMessage> Reject(string id, string userId, string reason) =>
        Send(HttpMethod.Post, $"/quotes/{id}/reject", userId, JsonContent.Create(new { reason }));

    private async Task<string?> StatusOf(string id) =>
        (await GetJson($"/quotes/{id}")).GetProperty("status").GetString();

    private async Task<JsonElement> GetJson(string url)
    {
        var response = await Send(HttpMethod.Get, url, "S01");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<HttpResponseMessage> Send(
        HttpMethod method, string url, string? userId, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        if (userId is not null)
        {
            request.Headers.Add("X-User-Id", userId);
        }

        return await _factory.CreateClient().SendAsync(request);
    }
}
