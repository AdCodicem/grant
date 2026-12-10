using System.Net;
using System.Net.Http.Json;
using Grant.Audit.Domain;
using Grant.IntegrationTests.Identity;
using Grant.IntegrationTests.Inventory;
using Grant.SharedKernel.Auditing;
using Microsoft.AspNetCore.WebUtilities;
using Npgsql;
using static Grant.IntegrationTests.Access.AccessApi;

namespace Grant.IntegrationTests.Audit;

/// <summary>Sign-ins, sign-outs, ended sessions and refused calls reach the audit trail.</summary>
public sealed class SecurityEventsTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private static readonly ProviderUser Alice = new("alice-sub", "Alice Martin", "alice@example.com", [], ["sales-dba"]);

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
        api.Provider.SetUser(Alice);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task SignIn_should_record_the_session_it_opens()
    {
        using var browser = new Browser(api);

        await browser.SignInAsync(api.Provider, Alice.Subject);

        var record = await api.SingleAuditRecordAsync("security.session.signed-in");
        Assert.Equal(Alice.Subject, record.Actor.Value);
        Assert.Equal(AuditCategory.Security, record.Category);
        Assert.Equal(AuditOutcome.Succeeded, record.Outcome);
        Assert.NotNull(record.TraceId);
    }

    [Theory]
    [InlineData("grant")]
    [InlineData("system")]
    [InlineData("anonymous")]
    public async Task SignIn_should_refuse_and_record_a_subject_reserved_to_grant(string subject)
    {
        api.Provider.SetUser(Alice with { Subject = subject });
        using var browser = new Browser(api);

        using var login = await browser.GetAsync("/bff/login?returnUrl=/");
        var authorization = QueryHelpers.ParseQuery(login.Headers.Location!.Query);
        using var callback = await browser.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/signin-oidc")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["code"] = api.Provider.IssueCode(subject, authorization["nonce"].ToString()),
                ["state"] = authorization["state"].ToString(),
            }),
        });

        Assert.False(browser.HasSession);
        var record = await api.SingleAuditRecordAsync("security.session.sign-in-failed");
        Assert.Equal(UserId.Anonymous, record.Actor);
        Assert.Equal(AuditOutcome.Refused, record.Outcome);
        Assert.Contains("reserved", record.Reason, StringComparison.Ordinal);
        Assert.Empty(await api.AuditRecordsAsync("security.session.signed-in"));
    }

    [Fact]
    public async Task SignOut_should_record_who_signed_out()
    {
        using var browser = new Browser(api);
        await browser.SignInAsync(api.Provider, Alice.Subject);

        using var logout = await browser.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/bff/logout") { Headers = { { "X-CSRF", "1" } } });

        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
        var record = await api.SingleAuditRecordAsync("security.session.signed-out");
        Assert.Equal(Alice.Subject, record.Actor.Value);
    }

    [Fact]
    public async Task ValidatePrincipal_should_record_a_session_it_ends_when_the_provider_refuses_the_refresh()
    {
        using var browser = new Browser(api);
        await browser.SignInAsync(api.Provider, Alice.Subject);
        api.Provider.RefreshFailure = RefreshFailure.InvalidGrant;
        api.Clock.Advance(TimeSpan.FromMinutes(5));

        using var response = await browser.GetAsync("/bff/user");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var record = await api.SingleAuditRecordAsync("security.session.ended");
        Assert.Equal(Alice.Subject, record.Actor.Value);
        Assert.Equal(AuditOutcome.Refused, record.Outcome);
        Assert.NotNull(record.Reason);
    }

    [Fact]
    public async Task A_call_without_a_session_should_be_recorded_as_refused()
    {
        using var anonymous = api.CreateClient(subject: null);

        using var response = await anonymous.GetAsync("/api/inventory/databases", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var record = await api.SingleAuditRecordAsync("security.call.refused");
        Assert.Equal(UserId.Anonymous, record.Actor);
        Assert.Equal("not signed in", record.Reason);
        AssertCall(record, "GET", "/api/inventory/databases", 401);
        Assert.Equal(1, (int)AuditApi.DetailsOf(record)["count"]!);
    }

    [Fact]
    public async Task A_call_without_the_right_should_be_recorded_as_refused()
    {
        using var bob = api.CreateClient("bob");

        using var response = await bob.PutAsJsonAsync("/api/inventory/environments/staging", new { kind = "non-production" }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var record = await api.SingleAuditRecordAsync("security.call.refused");
        Assert.Equal("bob", record.Actor.Value);
        Assert.Equal("not allowed", record.Reason);
        AssertCall(record, "PUT", "/api/inventory/environments/staging", 403);
    }

    [Fact]
    public async Task A_change_without_the_anti_forgery_header_should_be_recorded_as_refused()
    {
        using var admin = api.CreateClient(InventoryApi.Admin, InventoryApi.AdminRole);
        admin.DefaultRequestHeaders.Remove("X-CSRF");

        using var response = await admin.PutAsJsonAsync("/api/inventory/environments/staging", new { kind = "non-production" }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var record = await api.SingleAuditRecordAsync("security.call.refused");
        Assert.Equal(InventoryApi.Admin, record.Actor.Value);
        Assert.Equal("no anti-forgery header", record.Reason);
        AssertCall(record, "PUT", "/api/inventory/environments/staging", 400);
    }

    [Fact]
    public async Task A_403_answered_by_a_handler_should_be_recorded_once_as_refused()
    {
        var production = await RegisterProductionAsync();
        using var bob = api.Client("bob");
        var request = await SubmitOkAsync(bob, production);

        using var response = await ActAsync(bob, request, "approve");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var record = await api.SingleAuditRecordAsync("security.call.refused");
        Assert.Equal("bob", record.Actor.Value);
        Assert.Equal("not allowed", record.Reason);
        AssertCall(record, "POST", $"{request}/approve", 403);
        Assert.Equal("/api/access/requests/{id}/approve", (string?)AuditApi.DetailsOf(record)["route"]);
        Assert.Single(await api.AuditRecordsAsync(), candidate => candidate.Outcome == AuditOutcome.Refused);
    }

    [Fact]
    public async Task A_policy_change_by_someone_who_does_not_own_the_database_should_be_recorded_once_as_refused()
    {
        var production = await RegisterProductionAsync();
        using var dave = api.Client("dave");

        using var response = await PutAsync(dave, PolicyOf(production), new { approvals = 1, maxDuration = "04:00:00", autoApproval = (object?)null });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var record = await api.SingleAuditRecordAsync("security.call.refused");
        Assert.Equal("dave", record.Actor.Value);
        AssertCall(record, "PUT", PolicyOf(production), 403);
    }

    [Fact]
    public async Task A_read_refused_by_its_handler_should_be_recorded_once_as_a_refused_call_not_as_a_read()
    {
        using var bob = api.CreateClient("bob");

        using var response = await bob.GetAsync("/api/inventory/databases?status=retired", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var record = await api.SingleAuditRecordAsync("security.call.refused");
        Assert.Equal("not allowed", record.Reason);
        AssertCall(record, "GET", "/api/inventory/databases", 403);
        Assert.Empty(await api.AuditRecordsAsync("inventory.api.read"));
    }

    [Fact]
    public async Task A_read_refused_by_the_authorization_middleware_should_be_recorded_once()
    {
        using var anonymous = api.CreateClient(subject: null);

        using var response = await anonymous.GetAsync("/api/access/requests", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        AssertCall(await api.SingleAuditRecordAsync("security.call.refused"), "GET", "/api/access/requests", 401);
        Assert.Empty(await api.AuditRecordsAsync("access.api.read"));
    }

    [Fact]
    public async Task A_refused_call_should_answer_503_when_its_refusal_cannot_be_recorded()
    {
        var production = await RegisterProductionAsync();
        using var bob = api.Client("bob");
        var request = await SubmitOkAsync(bob, production);
        using var dave = api.CreateClient("dave");
        await ExecuteAsync("ALTER TABLE audit.records ADD CONSTRAINT \"CK_tests_blocked\" CHECK (false) NOT VALID");
        try
        {
            using var byMiddleware = await dave.PutAsJsonAsync("/api/inventory/environments/staging", new { kind = "non-production" }, TestContext.Current.CancellationToken);
            using var byHandler = await ActAsync(bob, request, "approve");

            Assert.Equal(HttpStatusCode.ServiceUnavailable, byMiddleware.StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, byHandler.StatusCode);
        }
        finally
        {
            await ExecuteAsync("ALTER TABLE audit.records DROP CONSTRAINT \"CK_tests_blocked\"");
        }
    }

    [Fact]
    public async Task A_call_without_a_session_should_be_answered_even_when_the_audit_trail_cannot_be_written()
    {
        using var anonymous = api.CreateClient(subject: null);
        await ExecuteAsync("ALTER TABLE audit.records ADD CONSTRAINT \"CK_tests_blocked\" CHECK (false) NOT VALID");
        try
        {
            using var response = await anonymous.GetAsync("/api/access/requests", TestContext.Current.CancellationToken);

            // Counted, not appended: the refusal is written with the next flush.
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            await Assert.ThrowsAnyAsync<Exception>(() => api.FlushCountedAsync());
        }
        finally
        {
            await ExecuteAsync("ALTER TABLE audit.records DROP CONSTRAINT \"CK_tests_blocked\"");
        }

        // The tally that could not be written is kept for the next flush.
        var record = await api.SingleAuditRecordAsync("security.call.refused");
        Assert.Equal(1, (int)AuditApi.DetailsOf(record)["count"]!);
    }

    [Fact]
    public async Task A_sign_in_failure_should_record_the_provider_error_cut_to_the_reason_column()
    {
        using var browser = new Browser(api);
        using var login = await browser.GetAsync("/bff/login?returnUrl=/");
        var authorization = QueryHelpers.ParseQuery(login.Headers.Location!.Query);

        using var callback = await browser.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/signin-oidc")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["error"] = "access_denied",
                ["error_description"] = new string('x', 5000),
                ["state"] = authorization["state"].ToString(),
            }),
        });

        Assert.False(browser.HasSession);
        var record = await api.SingleAuditRecordAsync("security.session.sign-in-failed");
        Assert.Equal(AuditOutcome.Refused, record.Outcome);
        Assert.Contains("access_denied", record.Reason, StringComparison.Ordinal);
        Assert.Equal(AuditRecord.ReasonMaxLength, record.Reason!.Length);
    }

    private async Task<string> RegisterProductionAsync()
    {
        using var admin = api.CreateClient(InventoryApi.Admin, InventoryApi.AdminRole);
        await InventoryApi.DefineEnvironmentAsync(admin, "production", "production");
        return await InventoryApi.RegisterAsync(admin, InventoryApi.SalesProduction());
    }

    private async Task ExecuteAsync(string statement)
    {
        await using var connection = new NpgsqlConnection(api.DatabaseConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(statement, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static void AssertCall(AuditRecord record, string method, string path, int status)
    {
        var details = AuditApi.DetailsOf(record);
        Assert.Equal(AuditCategory.Security, record.Category);
        Assert.Equal(AuditOutcome.Refused, record.Outcome);
        Assert.Equal(method, (string?)details["method"]);
        Assert.Equal(path, (string?)details["path"]);
        Assert.Equal(status, (int)details["status"]!);
    }
}
