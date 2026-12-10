using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Grant.Audit.Contracts;
using Grant.Audit.Domain;
using Grant.Audit.Features.PurgeRecords;
using Grant.Audit.Features.VerifyIntegrity;
using Grant.Audit.Persistence;
using Grant.IntegrationTests.Inventory;
using Grant.IntegrationTests.Messaging;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Messaging;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Grant.IntegrationTests.Audit;

public sealed class AuditTrailTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task AppendAsync_should_chain_each_record_to_the_previous_one_and_record_an_action_once()
    {
        var first = Entry("inventory.databases.read");
        await AppendAsync(first);
        await AppendAsync(first);
        await AppendAsync(Entry("inventory.databases.read") with { Reason = "a second look" });

        var records = await RecordsAsync();

        Assert.Equal([1L, 2L], records.Select(record => record.Sequence));
        Assert.Equal(AuditRecord.Genesis, records[0].PreviousHash);
        Assert.Equal(records[0].Hash, records[1].PreviousHash);
        Assert.All(records, record => Assert.Equal(record.ComputeHash(), record.Hash));
        Assert.Equal(first.Id, records[0].EventId);
        Assert.Equal("alice", records[0].Actor.Value);
        Assert.Equal(AuditCategory.Read, records[0].Category);
        Assert.Equal("""[{"id":"db-1","type":"database"}]""", records[0].Targets.Replace(" ", "", StringComparison.Ordinal));
        Assert.Equal("a second look", records[1].Reason);
    }

    [Fact]
    public async Task HandleAsync_should_record_an_integration_event_with_its_own_fields_as_details()
    {
        var renamed = new ThingRenamed(Guid.CreateVersion7(), "Sales") { Id = Guid.CreateVersion7(), Actor = UserId.Create("bob"), OccurredAt = api.Clock.GetUtcNow() };

        await using (var scope = api.Services.CreateAsyncScope())
        {
            var subscriber = scope.ServiceProvider.GetServices<IIntegrationEventSubscriber<IntegrationEvent>>().Single();
            await subscriber.HandleAsync(renamed, TestContext.Current.CancellationToken);
            await subscriber.HandleAsync(renamed, TestContext.Current.CancellationToken);
        }

        var record = Assert.Single(await RecordsAsync());
        Assert.Equal("tests.thing.renamed", record.Action);
        Assert.Equal(renamed.Id, record.EventId);
        Assert.Equal("bob", record.Actor.Value);
        Assert.Equal(AuditCategory.Change, record.Category);
        Assert.Equal(AuditOutcome.Succeeded, record.Outcome);
        var details = JsonNode.Parse(record.Details!)!.AsObject();
        Assert.Equal(["name", "thingId"], details.Select(member => member.Key).Order(StringComparer.Ordinal));
        Assert.Equal("Sales", (string?)details["name"]);
    }

    [Theory]
    [InlineData("UPDATE audit.records SET \"Reason\" = 'rewritten'")]
    [InlineData("DELETE FROM audit.records")]
    [InlineData("TRUNCATE audit.records")]
    [InlineData("UPDATE audit.anchor SET \"Sequence\" = 5")]
    [InlineData("DELETE FROM audit.anchor")]
    [InlineData("BEGIN; SELECT set_config('grant.audit_purge', 'on', true); DELETE FROM audit.anchor; COMMIT;")]
    [InlineData("INSERT INTO audit.purges (\"PurgedAt\", \"Cutoff\", \"ThroughSequence\", \"Purged\", \"AnchorHash\", \"PurgedBy\") VALUES (now(), now(), 1, 1, repeat('0', 64), current_user); DELETE FROM audit.purges")]
    [InlineData("BEGIN; INSERT INTO audit.purges (\"PurgedAt\", \"Cutoff\", \"ThroughSequence\", \"Purged\", \"AnchorHash\", \"PurgedBy\") VALUES (now(), now(), 1, 1, repeat('0', 64), current_user); SELECT set_config('grant.audit_purge', 'on', true); DELETE FROM audit.purges; COMMIT;")]
    [InlineData("TRUNCATE audit.purges")]
    public async Task The_database_should_refuse_a_change_of_the_trail_when_it_is_not_the_purge(string statement)
    {
        await AppendAsync(Entry("inventory.databases.read"));

        var exception = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(statement));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
        Assert.Single(await RecordsAsync());
    }

    [Fact]
    public async Task The_database_should_refuse_an_update_of_a_record_even_with_the_purges_flag_raised()
    {
        await AppendAsync(Entry("inventory.databases.read"));

        // Any session may raise a custom setting: the purge's flag never opens a record to an update.
        var exception = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
            "BEGIN; SELECT set_config('grant.audit_purge', 'on', true); UPDATE audit.records SET \"Reason\" = 'rewritten'; COMMIT;"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
        Assert.Null(Assert.Single(await RecordsAsync()).Reason);
    }

    [Fact]
    public async Task VerifyIntegrity_should_report_the_altered_record_when_one_was_changed_behind_the_triggers_back()
    {
        for (var index = 0; index < 4; index++)
        {
            await AppendAsync(Entry("inventory.databases.read"));
        }

        var before = await IntegrityAsync();
        await TamperAsync("UPDATE audit.records SET \"Reason\" = 'rewritten' WHERE \"Sequence\" = 3");
        var after = await IntegrityAsync();

        Assert.Equal(new IntegrityReport(true, 4, 0, AuditRecord.Genesis, 4, null), before);
        Assert.False(after.Intact);
        Assert.Equal(3, after.FirstBrokenSequence);
    }

    [Fact]
    public async Task VerifyIntegrity_should_report_the_gap_when_a_record_was_removed_behind_the_triggers_back()
    {
        for (var index = 0; index < 4; index++)
        {
            await AppendAsync(Entry("inventory.databases.read"));
        }

        await TamperAsync("DELETE FROM audit.records WHERE \"Sequence\" = 2");
        var report = await IntegrityAsync();

        Assert.False(report.Intact);
        Assert.Equal(2, report.FirstBrokenSequence);
    }

    [Fact]
    public async Task AppendAsync_should_leave_no_gap_and_no_fork_when_replicas_append_at_the_same_time()
    {
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => AppendAsync(Entry("inventory.databases.read")))));

        var records = await RecordsAsync();

        Assert.Equal(Enumerable.Range(1, 20).Select(index => (long)index), records.Select(record => record.Sequence));
        Assert.True((await IntegrityAsync()).Intact);
    }

    [Fact]
    public async Task PurgeRecords_should_delete_the_records_past_retention_and_keep_the_chain_verifiable()
    {
        await AppendAsync(Entry("inventory.databases.read"));
        await AppendAsync(Entry("inventory.databases.read"));
        api.Clock.Advance(TimeSpan.FromDays(400));
        await AppendAsync(Entry("inventory.databases.read"));

        PurgeResult result;
        await using (var scope = api.Services.CreateAsyncScope())
        {
            result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new PurgeRecords(), TestContext.Current.CancellationToken);
        }

        var records = await RecordsAsync();
        var report = await IntegrityAsync();
        Assert.True(result.Purged >= 2);
        Assert.True(report.Intact);
        Assert.Equal(result.AnchorSequence, report.AnchorSequence);
        Assert.All(records, record => Assert.True(record.Sequence > result.AnchorSequence));
        Assert.Equal(PurgeRecordsHandler.Action, records[^1].Action);
        Assert.Equal(UserId.System, records[^1].Actor);
        Assert.Contains(records, record => record.Action == "inventory.databases.read");
        Assert.Equal(1L, await ScalarAsync<long>($"SELECT count(*) FROM audit.purges WHERE \"ThroughSequence\" = {result.AnchorSequence} AND \"Purged\" = {result.Purged}"));
    }

    [Fact]
    public async Task The_database_should_refuse_a_purge_of_the_last_90_days_whoever_asks()
    {
        await AppendAsync(Entry("inventory.databases.read"));
        api.Clock.Advance(TimeSpan.FromDays(89));
        await AppendAsync(Entry("inventory.databases.read"));

        // The host's role may call the purge: it still cannot erase the recent trail.
        var exception = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
            "SELECT audit.purge_before('infinity', 9223372036854775807)"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
        Assert.Equal(2, (await RecordsAsync()).Count);
        Assert.Equal(0L, await ScalarAsync<long>("SELECT count(*) FROM audit.purges"));
    }

    [Fact]
    public async Task GetIntegrity_should_answer_the_report_to_an_administrator_and_refuse_anyone_else()
    {
        await AppendAsync(Entry("inventory.databases.read"));
        using var admin = api.CreateClient(InventoryApi.Admin, InventoryApi.AdminRole);
        using var user = api.CreateClient("bob");

        var allowed = await admin.GetFromJsonAsync<JsonObject>("/api/audit/integrity", TestContext.Current.CancellationToken);
        var refused = await user.GetAsync("/api/audit/integrity", TestContext.Current.CancellationToken);

        Assert.True((bool)allowed!["intact"]!);
        Assert.Equal(1, (long)allowed["checked"]!);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    private AuditEntry Entry(string action) => new(Guid.CreateVersion7(), api.Clock.GetUtcNow(), UserId.Create("alice"), action, AuditCategory.Read, AuditOutcome.Succeeded)
    {
        Targets = [new AuditTarget(AuditTarget.Database, "db-1")],
        Source = new AuditSource("203.0.113.7", "tests", "0af7651916cd43dd8448eb211c80319c"),
    };

    private async Task AppendAsync(AuditEntry entry)
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IAuditTrail>().AppendAsync(entry, TestContext.Current.CancellationToken);
    }

    private async Task<List<AuditRecord>> RecordsAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        // The level the host records once its schema exists is not what these tests look at.
        return await scope.ServiceProvider.GetRequiredService<AuditDbContext>().Records.AsNoTracking()
            .Where(record => record.Action != "audit.level.set")
            .OrderBy(record => record.Sequence)
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    private async Task<IntegrityReport> IntegrityAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(new VerifyIntegrity(), TestContext.Current.CancellationToken);
    }

    private async Task ExecuteAsync(string statement)
    {
        await using var connection = new NpgsqlConnection(api.DatabaseConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(statement, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private async Task<T> ScalarAsync<T>(string statement)
    {
        await using var connection = new NpgsqlConnection(api.DatabaseConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(statement, connection);
        return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>What a database superuser can do: set the triggers aside and change a record.</summary>
    private Task TamperAsync(string statement) => ExecuteAsync(
        $"ALTER TABLE audit.records DISABLE TRIGGER USER; {statement}; ALTER TABLE audit.records ENABLE TRIGGER USER;");
}
