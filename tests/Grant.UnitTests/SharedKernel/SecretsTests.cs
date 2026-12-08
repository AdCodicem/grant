using AdCodicem.ValueObjects.Testing;
using Grant.SharedKernel.Networking;
using Grant.SharedKernel.Secrets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Grant.UnitTests.SharedKernel;

public sealed class SecretNameContract : ValueObjectContract<SecretName, string>
{
    protected override IEnumerable<string> AcceptedValues => ["sales-production", "hr", "db-01", " Sales-Production "];

    protected override IEnumerable<string> RejectedValues => ["", "sales_production", "sales/production", "-sales", "sales-", "sales--prod", new string('x', 128)];

    protected override bool DerivesRejectedValues => true;
}

public sealed class ConnectionCredentialTests
{
    [Fact]
    public void ToString_should_never_show_the_password()
    {
        var credential = new ConnectionCredential("grant", "S3cret-value", trustServerCertificate: false);

        credential.ToString().Should().NotContain("S3cret-value").And.Contain("grant");
    }

    [Theory]
    [InlineData("", "password")]
    [InlineData(" ", "password")]
    [InlineData("grant", "")]
    public void Constructor_should_throw_when_a_part_is_missing(string username, string password)
    {
        var create = () => new ConnectionCredential(username, password, trustServerCertificate: false);

        create.Should().Throw<ArgumentException>();
    }
}

public sealed class AllowedServerTests
{
    [Theory]
    [InlineData("sales-db.example.com", "sales-db.example.com", null)]
    [InlineData(" Sales-DB.example.com:5432 ", "sales-db.example.com", 5432)]
    [InlineData("10.0.0.12:1433", "10.0.0.12", 1433)]
    [InlineData("[fd00::12]:5432", "fd00::12", 5432)]
    [InlineData("[fd00::12]", "fd00::12", null)]
    public void TryParse_should_read_a_host_and_an_optional_port(string entry, string host, int? port)
    {
        AllowedServer.TryParse(entry, out var server).Should().BeTrue();

        server!.Host.Should().Be(HostName.Create(host));
        server.Port.Should().Be(port is { } value ? PortNumber.Create(value) : null);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("db.example.com:")]
    [InlineData("db.example.com:0")]
    [InlineData("db.example.com:65536")]
    [InlineData("db.example.com:+5432")]
    [InlineData(":5432")]
    [InlineData("*.example.com")]
    [InlineData("[fd00::12")]
    [InlineData("[fd00::12]5432")]
    [InlineData("fd00::12")]
    [InlineData("fd00::12:5432")]
    [InlineData("db 01:5432")]
    public void TryParse_should_refuse_an_entry_that_is_not_a_host_or_host_and_port(string? entry)
    {
        AllowedServer.TryParse(entry, out var server).Should().BeFalse();

        server.Should().BeNull();
    }

    [Theory]
    [InlineData("db.example.com", "db.example.com", 5432, true)]
    [InlineData("db.example.com", "db.example.com", 6432, true)]
    [InlineData("db.example.com:5432", "DB.example.com", 5432, true)]
    [InlineData("db.example.com:5432", "db.example.com", 6432, false)]
    [InlineData("db.example.com", "db.example.com.attacker.example", 5432, false)]
    [InlineData("db.example.com", "10.0.0.12", 5432, false)]
    public void Allows_should_match_the_host_exactly_and_the_port_when_named(string entry, string host, int port, bool allowed)
    {
        AllowedServer.TryParse(entry, out var server).Should().BeTrue();

        server!.Allows(new ServerEndpoint(HostName.Create(host), PortNumber.Create(port))).Should().Be(allowed);
    }
}

public sealed class ServerEndpointTests
{
    [Theory]
    [InlineData("db.example.com", 5432, "db.example.com:5432")]
    [InlineData("fd00::12", 5432, "[fd00::12]:5432")]
    public void ToString_should_write_host_and_port(string host, int port, string expected)
        => new ServerEndpoint(HostName.Create(host), PortNumber.Create(port)).ToString().Should().Be(expected);
}

public sealed class ConfigurationConnectionSecretStoreTests
{
    private static readonly ServerEndpoint SalesServer = new(HostName.Create("sales-db.example.com"), PortNumber.Create(5432));

    [Fact]
    public async Task FindAsync_should_read_the_secret_from_configuration()
    {
        var store = Store(new()
        {
            ["ConnectionSecrets:sales-production:Hosts:0"] = "sales-db.example.com:5432",
            ["ConnectionSecrets:sales-production:Username"] = "grant",
            ["ConnectionSecrets:sales-production:Password"] = "S3cret-value",
            ["ConnectionSecrets:sales-production:TrustServerCertificate"] = "true",
        });

        var lookup = await store.FindAsync(SecretName.Create("sales-production"), SalesServer, TestContext.Current.CancellationToken);

        lookup.Value.Should().BeOfType<ConnectionCredential>();
        var credential = (ConnectionCredential)lookup.Value!;
        credential.Username.Should().Be("grant");
        credential.Password.Should().Be("S3cret-value");
        credential.TrustServerCertificate.Should().BeTrue();
    }

    [Fact]
    public async Task FindAsync_should_not_trust_the_server_certificate_by_default()
    {
        var store = Store(new()
        {
            ["ConnectionSecrets:hr:Hosts:0"] = "sales-db.example.com",
            ["ConnectionSecrets:hr:Username"] = "grant",
            ["ConnectionSecrets:hr:Password"] = "S3cret-value",
        });

        var lookup = await store.FindAsync(SecretName.Create("hr"), SalesServer, TestContext.Current.CancellationToken);

        lookup.Value.Should().BeOfType<ConnectionCredential>().Which.TrustServerCertificate.Should().BeFalse();
    }

    [Fact]
    public async Task FindAsync_should_read_hosts_from_one_comma_separated_value()
    {
        var store = Store(new()
        {
            ["ConnectionSecrets:hr:Hosts"] = "replica.example.com:5432, sales-db.example.com:5432",
            ["ConnectionSecrets:hr:Username"] = "grant",
            ["ConnectionSecrets:hr:Password"] = "S3cret-value",
        });

        var lookup = await store.FindAsync(SecretName.Create("hr"), SalesServer, TestContext.Current.CancellationToken);

        lookup.Value.Should().BeOfType<ConnectionCredential>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("other-db.example.com:5432")]
    [InlineData("sales-db.example.com:6432")]
    [InlineData("*.example.com")]
    public async Task FindAsync_should_refuse_a_server_the_secret_does_not_name(string? hosts)
    {
        var values = new Dictionary<string, string?>
        {
            ["ConnectionSecrets:hr:Username"] = "grant",
            ["ConnectionSecrets:hr:Password"] = "S3cret-value",
        };
        if (hosts is not null)
        {
            values["ConnectionSecrets:hr:Hosts:0"] = hosts;
        }

        var lookup = await Store(values).FindAsync(SecretName.Create("hr"), SalesServer, TestContext.Current.CancellationToken);

        lookup.Value.Should().BeOfType<SecretNotAllowed>();
    }

    [Fact]
    public async Task FindAsync_should_not_read_the_credential_for_a_server_the_secret_does_not_name()
    {
        var source = new RecordingConfigurationSource(new()
        {
            ["ConnectionSecrets:hr:Hosts:0"] = "other-db.example.com:5432",
            ["ConnectionSecrets:hr:Username"] = "grant",
            ["ConnectionSecrets:hr:Password"] = "S3cret-value",
        });
        var store = new ConfigurationConnectionSecretStore(
            new ConfigurationBuilder().Add(source).Build(),
            NullLogger<ConfigurationConnectionSecretStore>.Instance);

        var lookup = await store.FindAsync(SecretName.Create("hr"), SalesServer, TestContext.Current.CancellationToken);

        lookup.Value.Should().BeOfType<SecretNotAllowed>();
        source.Read.Should().NotContain(key => key.EndsWith(":Password", StringComparison.OrdinalIgnoreCase)
            || key.EndsWith(":Username", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("other", "grant", "S3cret-value")]
    [InlineData("hr", "", "S3cret-value")]
    [InlineData("hr", "grant", "")]
    public async Task FindAsync_should_report_a_missing_secret_when_it_is_absent_or_incomplete(string name, string username, string password)
    {
        var store = Store(new()
        {
            [$"ConnectionSecrets:{name}:Hosts:0"] = "sales-db.example.com",
            [$"ConnectionSecrets:{name}:Username"] = username,
            [$"ConnectionSecrets:{name}:Password"] = password,
        });

        var lookup = await store.FindAsync(SecretName.Create("hr"), SalesServer, TestContext.Current.CancellationToken);

        lookup.Value.Should().BeOfType<SecretMissing>();
    }

    private static ConfigurationConnectionSecretStore Store(Dictionary<string, string?> values)
        => new(new ConfigurationBuilder().AddInMemoryCollection(values).Build(), NullLogger<ConfigurationConnectionSecretStore>.Instance);

    /// <summary>In-memory configuration that records every key read.</summary>
    private sealed class RecordingConfigurationSource(Dictionary<string, string?> values) : IConfigurationSource
    {
        public List<string> Read { get; } = [];

        public IConfigurationProvider Build(IConfigurationBuilder builder) => new Provider(this, values);

        private sealed class Provider(RecordingConfigurationSource source, Dictionary<string, string?> values) : ConfigurationProvider
        {
            public override void Load() => Data = new Dictionary<string, string?>(values, StringComparer.OrdinalIgnoreCase);

            public override bool TryGet(string key, out string? value)
            {
                source.Read.Add(key);
                return base.TryGet(key, out value);
            }
        }
    }
}
