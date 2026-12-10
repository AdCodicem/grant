using System.Net;
using Grant.Inventory.Connectivity;
using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.Inventory.Features.CheckConnection;
using Grant.IntegrationTests.Audit;
using Grant.SharedKernel.Auditing;
using Mediator;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Grant.IntegrationTests.Inventory;

/// <summary>A use of Grant's privileged credential is recorded whatever ends it.</summary>
public sealed class PrivilegedUseTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string Secret = "sales-production";

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task CheckConnection_should_record_a_check_cancelled_once_the_credential_was_used()
    {
        var checker = new StandInChecker(cancel: true);
        await using var replica = Replica(api, checker);
        var database = await RegisterAsync();

        await using (var scope = replica.Services.CreateAsyncScope())
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                await scope.ServiceProvider.GetRequiredService<ISender>().Send(new CheckConnection(database), checker.Aborted.Token));
        }

        Assert.True(checker.CredentialUsed);
        var record = await api.SingleAuditRecordAsync("inventory.database.connection-checked");
        Assert.Equal(AuditCategory.Privileged, record.Category);
        Assert.Equal(AuditOutcome.Failed, record.Outcome);
        Assert.Equal("cancelled", (string?)AuditApi.DetailsOf(record)["result"]);
        Assert.Equal(Secret, (string?)AuditApi.DetailsOf(record)["connectionSecret"]);
    }

    [Fact]
    public async Task CheckConnection_should_record_a_check_whose_checker_throws_what_it_does_not_classify()
    {
        var checker = new StandInChecker(cancel: false);
        await using var replica = Replica(api, checker);
        var database = await RegisterAsync();
        using var admin = replica.CreateClient();
        admin.DefaultRequestHeaders.Add(TestAuthenticationHandler.SubjectHeader, InventoryApi.Admin);
        admin.DefaultRequestHeaders.Add(TestAuthenticationHandler.RolesHeader, InventoryApi.AdminRole);
        admin.DefaultRequestHeaders.Add("X-CSRF", "1");

        using var response = await admin.PostAsync($"/api/inventory/databases/{database}/connection-check", content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.True(checker.CredentialUsed);
        var record = await api.SingleAuditRecordAsync("inventory.database.connection-checked");
        Assert.Equal(AuditOutcome.Failed, record.Outcome);
        Assert.Equal(InventoryApi.Admin, record.Actor.Value);
        Assert.Equal("failed", (string?)AuditApi.DetailsOf(record)["result"]);
    }

    /// <summary>A host whose PostgreSQL checker is <paramref name="checker"/>, with a credential for the database's server.</summary>
    private static WebApplicationFactory<Program> Replica(GrantApiFactory api, IConnectionChecker checker)
    {
        var replica = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IConnectionChecker>();
            services.AddSingleton(checker);
        }));
        var configuration = replica.Services.GetRequiredService<IConfiguration>();
        configuration[$"ConnectionSecrets:{Secret}:Hosts:0"] = "sales-db.internal.example:5432";
        configuration[$"ConnectionSecrets:{Secret}:Username"] = "grant";
        configuration[$"ConnectionSecrets:{Secret}:Password"] = "s3cret";
        return replica;
    }

    private async Task<DatabaseId> RegisterAsync()
    {
        using var admin = api.CreateClient(InventoryApi.Admin, InventoryApi.AdminRole);
        await InventoryApi.DefineEnvironmentAsync(admin, "production", "production");
        var route = await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction(payload => payload["engine"] = "postgresql"));
        return DatabaseId.Create(Guid.Parse(route[(route.LastIndexOf('/') + 1)..]));
    }

    /// <summary>Stands in for the PostgreSQL checker: receives the credential, then the call is cancelled or the checker fails.</summary>
    private sealed class StandInChecker(bool cancel) : IConnectionChecker
    {
        public CancellationTokenSource Aborted { get; } = new();

        public bool CredentialUsed { get; private set; }

        public DatabaseEngine Engine => DatabaseEngine.PostgreSql;

        public Task<ConnectionProbe> CheckAsync(ConnectionTarget target, CancellationToken cancellationToken)
        {
            CredentialUsed = target.Credential is not null;
            if (!cancel)
            {
                throw new InvalidOperationException("A failure the checker does not classify.");
            }

            // Signed in with the credential; the client then goes away during the catalog query.
            Aborted.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new ConnectionProbe(ConnectionCheckOutcome.Succeeded, "18.1"));
        }
    }
}
