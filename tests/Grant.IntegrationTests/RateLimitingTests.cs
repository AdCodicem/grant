using System.Net;
using Grant.Audit.Domain;
using Grant.Audit.Features.CountEntries;
using Grant.IntegrationTests.Audit;
using Grant.SharedKernel.Auditing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Grant.IntegrationTests;

/// <summary>
/// Clients that are not signed in are limited per address, and their refusals reach the audit
/// trail counted, one record per address, reason and interval, whatever the number of calls.
/// </summary>
public sealed class RateLimitingTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const int Limit = 5;

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_burst_of_anonymous_calls_should_answer_429_past_the_limit_and_leave_two_counted_records()
    {
        const string client = "203.0.113.50";
        await using var host = Limited();
        using var anonymous = Client(host, client);

        var statuses = await Task.WhenAll(Enumerable.Range(0, 30).Select(async _ =>
        {
            using var response = await anonymous.GetAsync("/api/inventory/databases", TestContext.Current.CancellationToken);
            return response.StatusCode;
        }));

        Assert.Equal(Limit, statuses.Count(status => status == HttpStatusCode.Unauthorized));
        Assert.Equal(30 - Limit, statuses.Count(status => status == HttpStatusCode.TooManyRequests));
        var records = await RefusalsAsync(host);
        Assert.Equal(2, records.Count);
        var notSignedIn = Assert.Single(records, record => record.Reason == "not signed in");
        var tooMany = Assert.Single(records, record => record.Reason == "too many calls");
        AssertCounted(notSignedIn, client, 401, Limit);
        AssertCounted(tooMany, client, 429, 30 - Limit);
    }

    [Fact]
    public async Task A_signed_in_user_should_be_served_while_anonymous_calls_from_the_same_address_are_limited()
    {
        const string client = "203.0.113.51";
        await using var host = Limited();
        using var anonymous = Client(host, client);
        using var bob = Client(host, client, "bob");
        await BurstAsync(anonymous, Limit + 1);

        using var limited = await anonymous.GetAsync("/api/inventory/databases", TestContext.Current.CancellationToken);
        using var served = await bob.GetAsync("/api/inventory/databases", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
    }

    [Fact]
    public async Task A_limited_call_should_say_when_to_try_again()
    {
        await using var host = Limited();
        using var anonymous = Client(host, "203.0.113.52");
        await BurstAsync(anonymous, Limit);

        using var response = await anonymous.GetAsync("/bff/user", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.NotNull(response.Headers.RetryAfter?.Delta);
    }

    [Fact]
    public async Task Another_address_should_not_be_limited_by_a_burst_from_one()
    {
        await using var host = Limited();
        using var first = Client(host, "203.0.113.53");
        using var second = Client(host, "203.0.113.54");
        await BurstAsync(first, Limit + 3);

        using var response = await second.GetAsync("/api/inventory/databases", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_sign_in_callback_should_be_limited_so_that_failed_sign_ins_stay_bounded()
    {
        await using var host = Limited();
        using var anonymous = Client(host, "203.0.113.55");

        var statuses = new List<HttpStatusCode>();
        for (var call = 0; call < Limit + 3; call++)
        {
            using var response = await anonymous.PostAsync("/signin-oidc", new FormUrlEncodedContent(new Dictionary<string, string> { ["code"] = "forged" }), TestContext.Current.CancellationToken);
            statuses.Add(response.StatusCode);
        }

        Assert.Equal(3, statuses.Count(status => status == HttpStatusCode.TooManyRequests));
        await host.Services.GetRequiredService<AuditCounter>().FlushAsync(TestContext.Current.CancellationToken);
        Assert.Equal(Limit, (await api.AuditRecordsAsync("security.session.sign-in-failed")).Count);
        AssertCounted(await api.SingleAuditRecordAsync("security.call.refused"), "203.0.113.55", 429, 3);
    }

    [Theory]
    [InlineData("RateLimiting:Anonymous:PermitLimit", "0")]
    [InlineData("RateLimiting:Anonymous:Window", "00:00:00")]
    [InlineData("RateLimiting:Anonymous:Window", "02:00:00")]
    public async Task The_host_should_refuse_to_start_with_a_limit_out_of_range(string key, string value)
    {
        await using var host = api.WithWebHostBuilder(builder => builder.UseSetting(key, value));

        var exception = Assert.ThrowsAny<Exception>(() => host.CreateClient());

        Assert.Contains("RateLimiting", exception.ToString(), StringComparison.Ordinal);
    }

    private WebApplicationFactory<Program> Limited()
        => api.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:Anonymous:PermitLimit", Limit.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    private static HttpClient Client(WebApplicationFactory<Program> host, string remoteAddress, string? subject = null)
    {
        var client = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(RemoteAddressStartupFilter.Header, remoteAddress);
        if (subject is not null)
        {
            client.DefaultRequestHeaders.Add(TestAuthenticationHandler.SubjectHeader, subject);
            client.DefaultRequestHeaders.Add(TestAuthenticationHandler.RolesHeader, string.Empty);
        }

        return client;
    }

    private static async Task BurstAsync(HttpClient client, int calls)
    {
        for (var call = 0; call < calls; call++)
        {
            using var response = await client.GetAsync("/api/inventory/databases", TestContext.Current.CancellationToken);
        }
    }

    /// <summary>The refused calls the derived <paramref name="host"/> counted, once written.</summary>
    private async Task<IReadOnlyList<AuditRecord>> RefusalsAsync(WebApplicationFactory<Program> host)
    {
        await host.Services.GetRequiredService<AuditCounter>().FlushAsync(TestContext.Current.CancellationToken);
        return await api.AuditRecordsAsync("security.call.refused");
    }

    private static void AssertCounted(AuditRecord record, string client, int status, int count)
    {
        var details = AuditApi.DetailsOf(record);
        Assert.Equal(UserId.Anonymous, record.Actor);
        Assert.Equal(AuditOutcome.Refused, record.Outcome);
        Assert.Equal(client, record.ClientAddress);
        Assert.Equal(status, (int)details["status"]!);
        Assert.Equal(count, (int)details["count"]!);
        Assert.NotNull((string?)details["lastAt"]);
    }
}
