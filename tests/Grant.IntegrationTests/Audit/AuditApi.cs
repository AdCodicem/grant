using System.Text.Json.Nodes;
using Grant.Access.Persistence;
using Grant.Audit.Domain;
using Grant.Audit.Features.CountEntries;
using Grant.Audit.Persistence;
using Grant.Inventory.Persistence;
using Grant.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Grant.IntegrationTests.Audit;

/// <summary>Reads what the audit trail recorded, after relaying every module's outbox.</summary>
public static class AuditApi
{
    /// <summary>Relays the outboxes of every module that publishes, until none holds an event due.</summary>
    public static async Task RelayAsync(this GrantApiFactory api)
    {
        await RelayAsync<InventoryDbContext>(api);
        await RelayAsync<AccessDbContext>(api);
        await RelayAsync<Grant.Identity.Persistence.IdentityDbContext>(api);
    }

    /// <summary>Writes the entries counted so far, such as the anonymous calls refused.</summary>
    public static async Task<int> FlushCountedAsync(this GrantApiFactory api)
        => await api.Services.GetRequiredService<AuditCounter>().FlushAsync(TestContext.Current.CancellationToken);

    /// <summary>Every record, oldest first, once the outboxes are relayed and the counted entries written.</summary>
    public static async Task<IReadOnlyList<AuditRecord>> AuditRecordsAsync(this GrantApiFactory api)
    {
        await api.RelayAsync();
        await api.FlushCountedAsync();
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuditDbContext>().Records.AsNoTracking()
            .OrderBy(record => record.Sequence)
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>The records of <paramref name="action"/>, oldest first, once the outboxes are relayed.</summary>
    public static async Task<IReadOnlyList<AuditRecord>> AuditRecordsAsync(this GrantApiFactory api, string action)
        => [.. (await api.AuditRecordsAsync()).Where(record => record.Action == action)];

    /// <summary>The one record of <paramref name="action"/>.</summary>
    public static async Task<AuditRecord> SingleAuditRecordAsync(this GrantApiFactory api, string action)
        => Assert.Single(await api.AuditRecordsAsync(action));

    /// <summary>A record's details.</summary>
    public static JsonObject DetailsOf(AuditRecord record) => JsonNode.Parse(record.Details ?? "{}")!.AsObject();

    /// <summary>A record's targets, as <c>type:id</c>.</summary>
    public static IReadOnlyList<string> TargetsOf(AuditRecord record)
        => [.. JsonNode.Parse(record.Targets)!.AsArray().Select(target => $"{(string?)target!["type"]}:{(string?)target["id"]}")];

    private static async Task RelayAsync<TContext>(GrantApiFactory api)
        where TContext : DbContext
    {
        OutboxRelayResult result;
        do
        {
            await using var scope = api.Services.CreateAsyncScope();
            result = await scope.ServiceProvider.GetRequiredService<OutboxRelay<TContext>>().RelayAsync(TestContext.Current.CancellationToken);
            Assert.False(result.Failed, $"An event of {typeof(TContext).Name} failed to relay.");
        }
        while (result.Relayed > 0);
    }
}
