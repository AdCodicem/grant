using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grant.Identity.Persistence;
using Grant.SharedKernel.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Grant.IntegrationTests.Identity;

/// <summary>
/// The session follows the provider: signed in through the real OpenID Connect flow, refreshed
/// with its refresh token every five minutes, ended after 12 hours or when a refresh fails.
/// </summary>
public sealed class SessionRefreshTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string AdminRole = "grant-inventory-admin";

    private static readonly ProviderUser Alice = new("alice-sub", "Alice Martin", "alice@example.com", [AdminRole], ["sales-dba"]);

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(5);

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
        api.Provider.SetUser(Alice);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task SignIn_should_open_a_session_with_the_roles_and_groups_of_the_provider()
    {
        using var browser = new Browser(api);

        await browser.SignInAsync(api.Provider, Alice.Subject);

        var user = await ReadUserAsync(browser);
        user.GetProperty("subject").GetString().Should().Be(Alice.Subject);
        user.GetProperty("name").GetString().Should().Be("Alice Martin");
        Values(user, "roles").Should().Equal(AdminRole);
        Values(user, "groups").Should().Equal("sales-dba");
    }

    [Fact]
    public async Task SignIn_should_record_the_person()
    {
        using var browser = new Browser(api);

        await browser.SignInAsync(api.Provider, Alice.Subject);

        var people = await ReadPeopleAsync(browser, Alice.Subject);
        people.Should().ContainSingle();
        people[0].GetProperty("name").GetString().Should().Be("Alice Martin");
        people[0].GetProperty("email").GetString().Should().Be("alice@example.com");
    }

    [Fact]
    public async Task SignIn_and_refresh_should_order_the_person_by_when_the_provider_issued_the_claims()
    {
        // The ID token's iat counts whole seconds: what the host handled later than that shows.
        api.Clock.Advance(TimeSpan.FromMilliseconds(600));
        using var browser = new Browser(api);
        await browser.SignInAsync(api.Provider, Alice.Subject);
        var signedIn = await ClaimsIssuedAtAsync(Alice.Subject);
        api.Clock.Advance(RefreshInterval);
        using (var refreshed = await browser.GetAsync("/bff/user"))
        {
            refreshed.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var refreshedAt = await ClaimsIssuedAtAsync(Alice.Subject);

        signedIn.Should().Be(GrantApiFactory.Now);
        refreshedAt.Should().Be(GrantApiFactory.Now + RefreshInterval);
    }

    [Fact]
    public async Task ValidatePrincipal_should_not_refresh_the_session_within_the_interval()
    {
        using var browser = new Browser(api);
        await browser.SignInAsync(api.Provider, Alice.Subject);
        api.Clock.Advance(RefreshInterval - TimeSpan.FromSeconds(1));

        using var response = await browser.GetAsync("/bff/user");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        api.Provider.Refreshes.Should().Be(0);
    }

    [Fact]
    public async Task ValidatePrincipal_should_stop_counting_a_role_removed_at_the_provider_after_the_interval()
    {
        using var browser = new Browser(api);
        await browser.SignInAsync(api.Provider, Alice.Subject);
        using (var before = await browser.PutAsJsonAsync("/api/inventory/environments/staging", new { kind = "non-production" }))
        {
            before.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        api.Provider.SetUser(Alice with { Roles = [] });
        api.Clock.Advance(RefreshInterval);

        using var after = await browser.PutAsJsonAsync("/api/inventory/environments/staging", new { kind = "production" });

        after.StatusCode.Should().Be(HttpStatusCode.Forbidden, "the refreshed session no longer carries the role inventory.write requires");
        api.Provider.Refreshes.Should().Be(1);
    }

    [Fact]
    public async Task ValidatePrincipal_should_replace_the_groups_and_record_the_person_again_after_a_refresh()
    {
        using var browser = new Browser(api);
        await browser.SignInAsync(api.Provider, Alice.Subject);
        api.Provider.SetUser(Alice with { Name = "Alice Durand", Email = "alice.durand@example.com", Groups = ["hr-dba"] });
        api.Clock.Advance(RefreshInterval);

        var user = await ReadUserAsync(browser);

        Values(user, "groups").Should().Equal("hr-dba");
        var people = await ReadPeopleAsync(browser, Alice.Subject);
        people[0].GetProperty("name").GetString().Should().Be("Alice Durand");
        people[0].GetProperty("email").GetString().Should().Be("alice.durand@example.com");
    }

    [Fact]
    public async Task ValidatePrincipal_should_keep_refreshing_with_the_rotated_refresh_token()
    {
        using var browser = new Browser(api);
        await browser.SignInAsync(api.Provider, Alice.Subject);
        api.Clock.Advance(RefreshInterval);
        using (var first = await browser.GetAsync("/bff/user"))
        {
            first.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        api.Clock.Advance(RefreshInterval);

        using var second = await browser.GetAsync("/bff/user");

        second.StatusCode.Should().Be(HttpStatusCode.OK, "the first refresh spent the sign-in's refresh token and stored the new one");
        api.Provider.Refreshes.Should().Be(2);
    }

    [Fact]
    public async Task ValidatePrincipal_should_end_a_session_older_than_its_lifetime_however_active()
    {
        using var browser = new Browser(api);
        await browser.SignInAsync(api.Provider, Alice.Subject);
        api.Clock.Advance(TimeSpan.FromHours(7));
        using (var active = await browser.GetAsync("/bff/user"))
        {
            active.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        api.Clock.Advance(TimeSpan.FromHours(5) - TimeSpan.FromMinutes(1));
        using (var lastMinute = await browser.GetAsync("/bff/user"))
        {
            lastMinute.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        api.Clock.Advance(TimeSpan.FromMinutes(1));

        using var expired = await browser.GetAsync("/bff/user");

        expired.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        browser.HasSession.Should().BeFalse("the host deletes the session cookie");
    }

    [Theory]
    [InlineData(RefreshFailure.InvalidGrant)]
    [InlineData(RefreshFailure.ServerError)]
    [InlineData(RefreshFailure.Unreachable)]
    [InlineData(RefreshFailure.OtherSubject)]
    public async Task ValidatePrincipal_should_end_the_session_when_the_refresh_fails(RefreshFailure failure)
    {
        using var browser = new Browser(api);
        await browser.SignInAsync(api.Provider, Alice.Subject);
        api.Provider.RefreshFailure = failure;
        api.Clock.Advance(RefreshInterval);

        using var response = await browser.GetAsync("/bff/user");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        browser.HasSession.Should().BeFalse("the host deletes the session cookie");
        api.Provider.Refreshes.Should().Be(1);
    }

    [Fact]
    public async Task ValidatePrincipal_should_end_the_session_when_the_provider_issued_no_refresh_token()
    {
        api.Provider.IssuesRefreshTokens = false;
        using var browser = new Browser(api);
        await browser.SignInAsync(api.Provider, Alice.Subject);
        api.Clock.Advance(RefreshInterval);

        using var response = await browser.GetAsync("/bff/user");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        browser.HasSession.Should().BeFalse();
        api.Provider.Refreshes.Should().Be(0);
    }

    [Fact]
    public async Task ValidatePrincipal_should_write_no_token_to_the_logs()
    {
        using var browser = new Browser(api);
        await browser.SignInAsync(api.Provider, Alice.Subject);
        api.Clock.Advance(RefreshInterval);
        using (var refreshed = await browser.GetAsync("/bff/user"))
        {
            refreshed.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        api.Provider.RefreshFailure = RefreshFailure.InvalidGrant;
        api.Clock.Advance(RefreshInterval);

        using var ended = await browser.GetAsync("/bff/user");

        ended.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        CapturedLogs.Shared.Events.Should().NotContain(logEvent => api.Provider.IssuedTokens.Any(token => logEvent.Contains(token, StringComparison.Ordinal)));
    }

    private static async Task<JsonElement> ReadUserAsync(Browser browser)
    {
        using var response = await browser.GetAsync("/bff/user");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private static async Task<JsonElement[]> ReadPeopleAsync(Browser browser, string subject)
    {
        using var response = await browser.GetAsync($"/api/identity/people?subject={Uri.EscapeDataString(subject)}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var people = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        return [.. people.EnumerateArray()];
    }

    private async Task<DateTimeOffset> ClaimsIssuedAtAsync(string subject)
    {
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var person = await db.People.AsNoTracking().SingleAsync(person => person.Subject == UserId.Create(subject), TestContext.Current.CancellationToken);
        return person.ClaimsIssuedAt;
    }

    private static string?[] Values(JsonElement user, string property)
        => [.. user.GetProperty(property).EnumerateArray().Select(value => value.GetString())];
}
