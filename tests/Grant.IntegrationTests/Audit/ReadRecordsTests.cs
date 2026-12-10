using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Grant.Audit.Contracts;
using Grant.Audit.Domain;
using Grant.Audit.Features.ReadRecords;
using Grant.IntegrationTests.Inventory;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Grant.IntegrationTests.Audit;

/// <summary>Who reads which records, filtered, paged and exported.</summary>
public sealed class ReadRecordsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string Auditor = "audrey";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { WireNames.Converter() } };

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task An_auditor_should_page_through_every_record_newest_first()
    {
        for (var i = 0; i < 5; i++)
        {
            await AppendAsync("dave", "tests.thing.done");
        }

        using var auditor = api.CreateClient(Auditor, AuditRoles.Auditor);

        var first = await PageAsync(auditor, "?action=tests.thing.done&limit=3");
        var second = await PageAsync(auditor, $"?action=tests.thing.done&limit=3&before={first.NextCursor}");

        Assert.Equal([5L, 4L, 3L], first.Items.Select(record => record.Sequence));
        Assert.Equal(3L, first.NextCursor);
        Assert.Equal([2L, 1L], second.Items.Select(record => record.Sequence));
        Assert.Null(second.NextCursor);
    }

    [Fact]
    public async Task A_user_should_see_their_own_actions_and_those_on_the_databases_they_own_only()
    {
        using var admin = api.CreateClient(InventoryApi.Admin, InventoryApi.AdminRole);
        await InventoryApi.DefineEnvironmentAsync(admin, "production", "production");
        var owned = Id(await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction()));
        var other = Guid.CreateVersion7().ToString();
        await AppendAsync("carol", "tests.mine");
        await AppendAsync("dave", "tests.on-owned", owned);
        await AppendAsync("dave", "tests.on-other", other);
        await AppendAsync("dave", "tests.unrelated");

        using var carol = api.CreateClient("carol");
        var page = await PageAsync(carol, "?category=change");

        Assert.Contains("tests.mine", page.Items.Select(record => record.Action));
        Assert.Contains("tests.on-owned", page.Items.Select(record => record.Action));
        Assert.DoesNotContain("tests.on-other", page.Items.Select(record => record.Action));
        Assert.DoesNotContain("tests.unrelated", page.Items.Select(record => record.Action));
        Assert.All(page.Items, record => Assert.True(record.Actor == "carol" || record.Targets.Any(target => target.Id == owned)));
    }

    [Fact]
    public async Task A_record_the_reader_may_not_see_should_answer_not_found()
    {
        var sequence = await AppendAsync("dave", "tests.unrelated");
        using var carol = api.CreateClient("carol");
        using var auditor = api.CreateClient(Auditor, AuditRoles.Auditor);

        using var hidden = await carol.GetAsync($"/api/audit/records/{sequence}", TestContext.Current.CancellationToken);
        var seen = await auditor.GetFromJsonAsync<AuditRecordResponse>($"/api/audit/records/{sequence}", Json, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Equal("tests.unrelated", seen!.Action);
        Assert.Equal("dave", seen.Actor);
    }

    [Fact]
    public async Task The_list_should_filter_by_actor_database_category_outcome_and_period()
    {
        var database = Guid.CreateVersion7().ToString();
        await AppendAsync("dave", "tests.a", database);
        await AppendAsync("erin", "tests.b", database, AuditOutcome.Failed);
        await AppendAsync("erin", "tests.c");
        using var auditor = api.CreateClient(Auditor, AuditRoles.Auditor);
        var now = api.Clock.GetUtcNow();

        var byDatabase = await PageAsync(auditor, $"?database={database}");
        var byActor = await PageAsync(auditor, "?actor=erin&category=change");
        var failed = await PageAsync(auditor, "?outcome=failed");
        var future = await PageAsync(auditor, $"?from={Uri.EscapeDataString(now.AddMinutes(1).ToString("O"))}");

        Assert.Equal(["tests.b", "tests.a"], byDatabase.Items.Select(record => record.Action));
        Assert.Equal(["tests.c", "tests.b"], byActor.Items.Select(record => record.Action));
        Assert.Equal(["tests.b"], failed.Items.Select(record => record.Action));
        Assert.Empty(future.Items);
    }

    [Theory]
    [InlineData("?category=writes")]
    [InlineData("?outcome=ok")]
    [InlineData("?limit=0")]
    [InlineData("?limit=201")]
    [InlineData("?from=2026-12-02T00:00:00Z&to=2026-12-01T00:00:00Z")]
    public async Task The_list_should_refuse_an_invalid_filter(string query)
    {
        using var auditor = api.CreateClient(Auditor, AuditRoles.Auditor);

        using var response = await auditor.GetAsync($"/api/audit/records{query}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_json_lines_export_should_hold_each_record_with_a_hash_that_checks()
    {
        await AppendAsync("dave", "tests.a", reason: "first, \"quoted\"");
        await AppendAsync("dave", "tests.b");
        using var auditor = api.CreateClient(Auditor, AuditRoles.Auditor);

        using var response = await auditor.GetAsync("/api/audit/records/export?actor=dave&format=jsonl", TestContext.Current.CancellationToken);
        var lines = (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("application/jsonl", response.Content.Headers.ContentType!.ToString(), StringComparison.Ordinal);
        Assert.Equal(2, lines.Length);
        foreach (var line in lines)
        {
            var node = JsonNode.Parse(line)!.AsObject();
            var hash = (string)node["hash"]!;
            node.Remove("hash");
            Assert.Equal(hash, Convert.ToHexStringLower(SHA256.HashData(CanonicalJson.Serialize(node))));
        }

        Assert.Equal("tests.a", (string?)JsonNode.Parse(lines[0])!["action"]);
    }

    [Fact]
    public async Task The_csv_export_should_quote_after_rfc_4180_and_defuse_formulas()
    {
        await AppendAsync("dave", "tests.a", reason: "=HYPERLINK(\"x\"), then");
        using var auditor = api.CreateClient(Auditor, AuditRoles.Auditor);

        using var response = await auditor.GetAsync("/api/audit/records/export?actor=dave&format=csv", TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("sequence,eventId,occurredAt,recordedAt,actor,action,category,outcome,targets,reason,details,", text, StringComparison.Ordinal);
        Assert.Contains("\"'=HYPERLINK(\"\"x\"\"), then\"", text, StringComparison.Ordinal);
        Assert.EndsWith("\r\n", text, StringComparison.Ordinal);
        Assert.Contains("attachment", response.Content.Headers.ContentDisposition!.DispositionType, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_export_should_hold_only_the_records_the_reader_may_see_and_be_recorded()
    {
        await AppendAsync("carol", "tests.mine");
        await AppendAsync("dave", "tests.unrelated");
        using var carol = api.CreateClient("carol");

        using var response = await carol.GetAsync("/api/audit/records/export?category=change", TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Contains("tests.mine", text, StringComparison.Ordinal);
        Assert.DoesNotContain("tests.unrelated", text, StringComparison.Ordinal);
        var read = Assert.Single(await api.AuditRecordsAsync("audit.api.read"));
        Assert.Equal("carol", read.Actor.Value);
    }

    [Fact]
    public async Task An_auditor_should_check_the_integrity_but_a_user_should_not()
    {
        using var auditor = api.CreateClient(Auditor, AuditRoles.Auditor);
        using var carol = api.CreateClient("carol");

        using var allowed = await auditor.GetAsync("/api/audit/integrity", TestContext.Current.CancellationToken);
        using var refused = await carol.GetAsync("/api/audit/integrity", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    private static string Id(string location) => location[(location.LastIndexOf('/') + 1)..];

    private static async Task<AuditRecordPage> PageAsync(HttpClient client, string query)
        => (await client.GetFromJsonAsync<AuditRecordPage>($"/api/audit/records{query}", Json, TestContext.Current.CancellationToken))!;

    private async Task<long> AppendAsync(string actor, string action, string? database = null, AuditOutcome outcome = AuditOutcome.Succeeded, string? reason = null)
    {
        await using var scope = api.Services.CreateAsyncScope();
        var entry = new AuditEntry(Guid.CreateVersion7(), api.Clock.GetUtcNow(), UserId.Create(actor), action, AuditCategory.Change, outcome)
        {
            Targets = database is null ? [] : [new AuditTarget(AuditTarget.Database, database)],
            Reason = reason,
        };
        await scope.ServiceProvider.GetRequiredService<IAuditTrail>().AppendAsync(entry, TestContext.Current.CancellationToken);
        return (await api.AuditRecordsAsync(action)).Max(record => record.Sequence);
    }
}
