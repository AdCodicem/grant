using System.Net;
using Grant.Audit;
using Grant.IntegrationTests.Inventory;
using Grant.SharedKernel.Auditing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Grant.IntegrationTests.Audit;

/// <summary>Reads of the API reach the audit trail at the level the operator sets.</summary>
public sealed class ReadsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
        SetLevel("Reads");
    }

    public ValueTask DisposeAsync()
    {
        SetLevel("Reads");
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_read_should_be_recorded_with_its_route_and_status_when_the_level_is_reads()
    {
        using var bob = api.CreateClient("bob");

        using var response = await bob.GetAsync("/api/inventory/databases?kind=production", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var record = await api.SingleAuditRecordAsync("inventory.api.read");
        var details = AuditApi.DetailsOf(record);
        Assert.Equal("bob", record.Actor.Value);
        Assert.Equal(AuditCategory.Read, record.Category);
        Assert.Equal(AuditOutcome.Succeeded, record.Outcome);
        Assert.Equal("/api/inventory/databases", (string?)details["path"]);
        Assert.Equal("?kind=production", (string?)details["query"]);
        Assert.Equal(200, (int)details["status"]!);
    }

    [Fact]
    public async Task A_read_of_a_database_should_name_the_database_and_record_a_miss_as_failed()
    {
        using var bob = api.CreateClient("bob");
        var id = Guid.CreateVersion7().ToString();

        using var response = await bob.GetAsync($"/api/inventory/databases/{id}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var record = await api.SingleAuditRecordAsync("inventory.api.read");
        Assert.Equal([$"database:{id}"], AuditApi.TargetsOf(record));
        Assert.Equal(AuditOutcome.Failed, record.Outcome);
        Assert.Equal("/api/inventory/databases/{id}", (string?)AuditApi.DetailsOf(record)["route"]);
    }

    [Fact]
    public async Task A_read_should_not_be_recorded_when_the_level_is_changes_but_a_read_of_the_trail_should()
    {
        SetLevel("Changes");
        using var admin = api.CreateClient(InventoryApi.Admin, InventoryApi.AdminRole);

        using var inventory = await admin.GetAsync("/api/inventory/databases", TestContext.Current.CancellationToken);
        using var integrity = await admin.GetAsync("/api/audit/integrity", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, inventory.StatusCode);
        Assert.Equal(HttpStatusCode.OK, integrity.StatusCode);
        Assert.Empty(await api.AuditRecordsAsync("inventory.api.read"));
        Assert.Single(await api.AuditRecordsAsync("audit.api.read"));
    }

    [Fact]
    public async Task A_read_should_answer_503_when_it_cannot_be_recorded()
    {
        using var bob = api.CreateClient("bob");
        await ExecuteAsync("ALTER TABLE audit.records ADD CONSTRAINT \"CK_tests_blocked\" CHECK (false) NOT VALID");
        try
        {
            using var response = await bob.GetAsync("/api/inventory/databases", TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.DoesNotContain("\"id\"", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
        finally
        {
            await ExecuteAsync("ALTER TABLE audit.records DROP CONSTRAINT \"CK_tests_blocked\"");
        }
    }

    private void SetLevel(string? level)
    {
        api.SetSetting("Audit:Level", level);
        api.Services.GetRequiredService<IOptionsMonitorCache<AuditOptions>>().Clear();
    }

    private async Task ExecuteAsync(string statement)
    {
        await using var connection = new NpgsqlConnection(api.DatabaseConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(statement, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
