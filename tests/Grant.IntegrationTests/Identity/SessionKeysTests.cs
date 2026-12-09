using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace Grant.IntegrationTests.Identity;

/// <summary>
/// The Data Protection keys that encrypt sessions live in the identity schema, encrypted with the
/// platform's certificate: a session survives a restart, and another replica reads it.
/// </summary>
public sealed class SessionKeysTests(GrantApiFactory api) : IClassFixture<GrantApiFactory>, IAsyncLifetime
{
    private const string CertificatePath = "DataProtection:Certificate:Path";
    private const string CertificateKeyPath = "DataProtection:Certificate:KeyPath";
    private const string CertificatePassword = "DataProtection:Certificate:Password";

    private static readonly ProviderUser Alice = new("alice-sub", "Alice Martin", "alice@example.com", [], []);

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(api.IsAvailable, "Docker is not available or the PostgreSQL container did not start.");
        await api.ResetAsync();
        api.Provider.SetUser(Alice);
        // Each test starts from an empty key ring: the hosts it starts write their own keys.
        await ExecuteAsync("DELETE FROM identity.data_protection_keys");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Session_should_survive_a_restart_of_the_host()
    {
        var cookies = await SignInOnAHostThatStopsAsync();
        await using var restarted = api.WithWebHostBuilder(_ => { });
        using var browser = new Browser(restarted);
        browser.Restore(cookies);

        using var response = await browser.GetAsync("/bff/user");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var user = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        user.GetProperty("subject").GetString().Should().Be(Alice.Subject);
    }

    [Fact]
    public async Task Session_should_be_read_by_a_host_given_the_certificate_as_pem_files()
    {
        var cookies = await SignInOnAHostThatStopsAsync();
        await using var replica = api.WithWebHostBuilder(builder => builder
            .UseSetting(CertificatePath, TestCertificate.Shared.CertificatePemPath)
            .UseSetting(CertificateKeyPath, TestCertificate.Shared.KeyPemPath)
            .UseSetting(CertificatePassword, string.Empty));
        using var browser = new Browser(replica);
        browser.Restore(cookies);

        using var response = await browser.GetAsync("/bff/user");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Keys_should_be_stored_encrypted_with_the_certificate()
    {
        await SignInOnAHostThatStopsAsync();

        var keys = await ReadKeysAsync();

        keys.Should().NotBeEmpty()
            .And.AllSatisfy(xml => xml.Should().Contain("<encryptedSecret").And.Contain("<X509Certificate>").And.NotContain("<value>"));
    }

    [Fact]
    public void Host_should_refuse_to_start_without_a_certificate_outside_development()
    {
        using var host = api.WithWebHostBuilder(builder => builder.UseSetting(CertificatePath, string.Empty));

        var start = () => host.CreateClient();

        start.Should().Throw<InvalidOperationException>().WithMessage($"Set {CertificatePath}*");
    }

    [Fact]
    public void Host_should_refuse_to_start_when_the_certificate_cannot_be_read()
    {
        using var host = api.WithWebHostBuilder(builder => builder
            .UseSetting(CertificatePath, TestCertificate.Shared.PfxPath)
            .UseSetting(CertificatePassword, "not-the-password"));

        var start = () => host.CreateClient();

        start.Should().Throw<InvalidOperationException>().WithMessage($"*could not be loaded from {CertificatePath}*");
    }

    [Fact]
    public async Task Host_should_start_without_a_certificate_in_development()
    {
        await using var host = api.WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting(CertificatePath, string.Empty));
        using var client = host.CreateClient();

        using var response = await client.GetAsync("/alive", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // Signs in on a host of its own, then stops that host, as a deployment would before the next
    // version starts; the browser keeps the cookies.
    private async Task<IReadOnlyDictionary<string, string>> SignInOnAHostThatStopsAsync()
    {
        await using WebApplicationFactory<Program> host = api.WithWebHostBuilder(_ => { });
        using var browser = new Browser(host);
        await browser.SignInAsync(api.Provider, Alice.Subject);
        return new Dictionary<string, string>(browser.Cookies, StringComparer.Ordinal);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(api.DatabaseConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private async Task<List<string>> ReadKeysAsync()
    {
        await using var connection = new NpgsqlConnection(api.DatabaseConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand("SELECT \"Xml\" FROM identity.data_protection_keys", connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var keys = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            keys.Add(reader.GetString(0));
        }

        return keys;
    }
}
