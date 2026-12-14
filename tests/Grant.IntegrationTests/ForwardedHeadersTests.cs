using System.Net;
using Grant.IntegrationTests.Audit;

namespace Grant.IntegrationTests;

/// <summary>The client's address reaches the audit trail through the trusted proxies only.</summary>
public sealed class ForwardedHeadersTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string Client = "203.0.113.7";

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(GrantApiFactory.TrustedProxy)]
    [InlineData("198.51.100.20")]
    public async Task A_call_through_a_trusted_proxy_should_be_recorded_with_the_forwarded_client_address(string proxy)
    {
        var address = await RecordedAddressAsync(proxy, Client);

        Assert.Equal(Client, address);
    }

    [Fact]
    public async Task A_call_through_a_chain_of_trusted_proxies_should_be_recorded_with_the_clients_address()
    {
        var address = await RecordedAddressAsync(GrantApiFactory.TrustedProxy, $"{Client}, 198.51.100.20");

        Assert.Equal(Client, address);
    }

    [Fact]
    public async Task A_forwarded_address_from_an_unknown_sender_should_be_ignored()
    {
        var address = await RecordedAddressAsync("192.0.2.99", "10.1.2.3");

        Assert.Equal("192.0.2.99", address);
    }

    [Fact]
    public async Task A_forwarded_address_should_stop_at_the_first_hop_no_trusted_proxy_vouches_for()
    {
        // The caller wrote 10.1.2.3 itself; the trusted proxy appended the address it saw.
        var address = await RecordedAddressAsync(GrantApiFactory.TrustedProxy, $"10.1.2.3, {Client}");

        Assert.Equal(Client, address);
    }

    [Fact]
    public async Task A_forwarded_address_from_an_unknown_sender_should_be_ignored_even_when_the_platform_enables_forwarded_headers()
    {
        // ASPNETCORE_FORWARDEDHEADERS_ENABLED, on its own, trusts every sender.
        await using var host = api.WithWebHostBuilder(builder => builder.UseSetting("FORWARDEDHEADERS_ENABLED", "true"));
        using var bob = host.CreateClient();
        bob.DefaultRequestHeaders.Add(TestAuthenticationHandler.SubjectHeader, "bob");
        bob.DefaultRequestHeaders.Add(TestAuthenticationHandler.RolesHeader, string.Empty);

        var address = await RecordedAddressAsync(bob, "192.0.2.99", "10.1.2.3");

        Assert.Equal("192.0.2.99", address);
    }

    [Theory]
    [InlineData("ForwardedHeaders:KnownProxies:1", "proxy.example.test")]
    [InlineData("ForwardedHeaders:KnownNetworks:1", "10.0.0.1/8")]
    [InlineData("ForwardedHeaders:KnownNetworks:1", "10.0.0.0")]
    public async Task The_host_should_refuse_to_start_with_a_malformed_trusted_proxy(string key, string value)
    {
        await using var host = api.WithWebHostBuilder(builder => builder.UseSetting(key, value));

        var exception = Assert.ThrowsAny<Exception>(() => host.CreateClient());

        Assert.Contains("ForwardedHeaders", exception.ToString(), StringComparison.Ordinal);
    }

    private async Task<string?> RecordedAddressAsync(string remoteAddress, string forwardedFor)
    {
        using var bob = api.CreateClient("bob");
        return await RecordedAddressAsync(bob, remoteAddress, forwardedFor);
    }

    private async Task<string?> RecordedAddressAsync(HttpClient bob, string remoteAddress, string forwardedFor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/inventory/databases");
        request.Headers.Add(RemoteAddressStartupFilter.Header, remoteAddress);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        request.Headers.Add("X-Forwarded-Proto", "https");

        using var response = await bob.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await api.SingleAuditRecordAsync("inventory.api.read")).ClientAddress;
    }
}
