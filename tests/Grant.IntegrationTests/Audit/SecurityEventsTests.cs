using System.Net;
using System.Net.Http.Json;
using Grant.Audit.Domain;
using Grant.IntegrationTests.Identity;
using Grant.IntegrationTests.Inventory;
using Grant.SharedKernel.Auditing;
using Microsoft.AspNetCore.WebUtilities;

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
