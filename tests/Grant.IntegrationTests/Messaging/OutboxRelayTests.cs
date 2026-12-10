using Grant.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Grant.IntegrationTests.Messaging;

public sealed class OutboxRelayTests(OutboxDatabase database) : IClassFixture<OutboxDatabase>, IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(database.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await database.ResetAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task RelayAsync_should_hand_each_event_to_every_subscriber_in_order_when_its_change_committed()
    {
        var id = await CreateThingAsync("draft");
        await RenameAsync(id, "first");
        await RenameAsync(id, "second");

        var result = await RelayAsync();

        Assert.Equal(new OutboxRelayResult(2, Failed: false, Skipped: false), result);
        Assert.Equal(["first", "second"], database.Renames.Heard.Select(renamed => renamed.Name));
        Assert.Equal(database.Renames.Heard.Select(renamed => renamed.Id), database.Everything.Heard.Select(heard => heard.Id));
        var heard = database.Renames.Heard[0];
        Assert.Equal(id, heard.ThingId);
        Assert.Equal("alice", heard.Actor.Value);
        Assert.Equal(GrantApiFactory.Now, heard.OccurredAt);
        Assert.Equal(new OutboxRelayResult(0, Failed: false, Skipped: false), await RelayAsync());
        Assert.Equal(2, database.Renames.Heard.Count);
    }

    [Fact]
    public async Task RelayAsync_should_relay_nothing_when_the_change_rolled_back()
    {
        var id = await CreateThingAsync("draft");
        await using (var scope = database.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ThingsDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
            var thing = await db.Things.SingleAsync(candidate => candidate.Id == id, TestContext.Current.CancellationToken);
            thing.Rename("never", database.Clock.GetUtcNow());
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        await RelayAsync();

        Assert.Empty(database.Renames.Heard);
        Assert.Equal(0, await CountAsync(relayed: null));
    }

    [Fact]
    public async Task RelayAsync_should_retry_a_failed_event_later_and_hold_the_events_behind_it_when_a_subscriber_fails()
    {
        var id = await CreateThingAsync("draft");
        await RenameAsync(id, "first");
        await RenameAsync(id, "second");
        database.Renames.FailuresLeft = 1;

        var failed = await RelayAsync();
        var tooSoon = await RelayAsync();
        database.Clock.Advance(OutboxMessage.RetryDelay(1));
        var retried = await RelayAsync();

        Assert.Equal(new OutboxRelayResult(0, Failed: true, Skipped: false), failed);
        Assert.Equal(new OutboxRelayResult(0, Failed: false, Skipped: false), tooSoon);
        Assert.Equal(new OutboxRelayResult(2, Failed: false, Skipped: false), retried);
        Assert.Equal(["first", "second"], database.Renames.Heard.Select(renamed => renamed.Name));
        // Subscribers to the event's own type hear it first: the one that failed stopped the
        // attempt before the catch-all subscriber heard it, so each heard every event once.
        Assert.Equal(database.Renames.Heard.Select(renamed => renamed.Id), database.Everything.Heard.Select(heard => heard.Id));
    }

    [Fact]
    public async Task RelayAsync_should_skip_the_run_when_another_replica_relays_the_outbox()
    {
        var id = await CreateThingAsync("draft");
        await RenameAsync(id, "first");
        await using var scope = database.Services.CreateAsyncScope();
        var other = scope.ServiceProvider.GetRequiredService<ThingsDbContext>();
        await using var transaction = await other.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var key = OutboxLockKey(ThingsDbContext.Schema);
        await other.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({key})", TestContext.Current.CancellationToken);

        var result = await RelayAsync();

        Assert.Equal(new OutboxRelayResult(0, Failed: false, Skipped: true), result);
        Assert.Empty(database.Renames.Heard);
    }

    [Fact]
    public async Task RelayAsync_should_hand_each_event_over_once_when_replicas_relay_at_the_same_time()
    {
        var id = await CreateThingAsync("draft");
        for (var index = 0; index < 20; index++)
        {
            await RenameAsync(id, $"name {index}");
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            var relayed = 0;
            for (var run = 0; run < 10; run++)
            {
                relayed += (await RelayAsync()).Relayed;
            }

            return relayed;
        })));

        Assert.Equal(20, results.Sum());
        Assert.Equal(Enumerable.Range(0, 20).Select(index => $"name {index}"), database.Renames.Heard.Select(renamed => renamed.Name));
    }

    [Fact]
    public async Task CheckHealthAsync_should_report_degraded_when_an_event_waits_longer_than_allowed()
    {
        var id = await CreateThingAsync("draft");
        await RenameAsync(id, "first");
        database.Renames.FailuresLeft = 100;
        await RelayAsync();

        var fresh = await CheckHealthAsync();
        database.Clock.Advance(new OutboxOptions().StuckAfter + TimeSpan.FromSeconds(1));
        var stuck = await CheckHealthAsync();

        Assert.Equal(HealthStatus.Healthy, fresh.Status);
        Assert.Equal(HealthStatus.Degraded, stuck.Status);
        Assert.Contains("tests.thing.renamed", stuck.Description, StringComparison.Ordinal);
        Assert.Contains("The subscriber is down.", stuck.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RelayAsync_should_forget_relayed_events_when_they_are_older_than_the_retention()
    {
        var id = await CreateThingAsync("draft");
        await RenameAsync(id, "first");
        await RelayAsync();

        database.Clock.Advance(new OutboxOptions().Retention + TimeSpan.FromMinutes(1));
        await RelayAsync();

        Assert.Equal(0, await CountAsync(relayed: true));
    }

    private static long OutboxLockKey(string schema)
        => BitConverter.ToInt64(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"grant.outbox.{schema}")), 0);

    private async Task<Guid> CreateThingAsync(string name)
    {
        await using var scope = database.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ThingsDbContext>();
        var thing = new Thing(Guid.CreateVersion7(), name);
        db.Things.Add(thing);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return thing.Id;
    }

    private async Task RenameAsync(Guid id, string name)
    {
        await using var scope = database.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ThingsDbContext>();
        var thing = await db.Things.SingleAsync(candidate => candidate.Id == id, TestContext.Current.CancellationToken);
        thing.Rename(name, database.Clock.GetUtcNow());
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<OutboxRelayResult> RelayAsync()
    {
        await using var scope = database.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OutboxRelay<ThingsDbContext>>().RelayAsync(TestContext.Current.CancellationToken);
    }

    private async Task<HealthCheckResult> CheckHealthAsync()
    {
        await using var scope = database.Services.CreateAsyncScope();
        var check = ActivatorUtilities.CreateInstance<OutboxHealthCheck<ThingsDbContext>>(scope.ServiceProvider);
        return await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);
    }

    private async Task<int> CountAsync(bool? relayed)
    {
        await using var scope = database.Services.CreateAsyncScope();
        var outbox = scope.ServiceProvider.GetRequiredService<ThingsDbContext>().Set<OutboxMessage>();
        return relayed switch
        {
            null => await outbox.CountAsync(TestContext.Current.CancellationToken),
            true => await outbox.CountAsync(message => message.RelayedAt != null, TestContext.Current.CancellationToken),
            false => await outbox.CountAsync(message => message.RelayedAt == null, TestContext.Current.CancellationToken),
        };
    }
}
