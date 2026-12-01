using AdCodicem.ValueObjects.Testing;
using Grant.SharedKernel.Secrets;
using Microsoft.Extensions.Configuration;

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

public sealed class ConfigurationConnectionSecretStoreTests
{
    [Fact]
    public async Task FindAsync_should_read_the_secret_from_configuration()
    {
        var store = Store(new()
        {
            ["ConnectionSecrets:sales-production:Username"] = "grant",
            ["ConnectionSecrets:sales-production:Password"] = "S3cret-value",
            ["ConnectionSecrets:sales-production:TrustServerCertificate"] = "true",
        });

        var credential = await store.FindAsync(SecretName.Create("sales-production"), TestContext.Current.CancellationToken);

        credential.Should().NotBeNull();
        credential!.Username.Should().Be("grant");
        credential.Password.Should().Be("S3cret-value");
        credential.TrustServerCertificate.Should().BeTrue();
    }

    [Fact]
    public async Task FindAsync_should_not_trust_the_server_certificate_by_default()
    {
        var store = Store(new()
        {
            ["ConnectionSecrets:hr:Username"] = "grant",
            ["ConnectionSecrets:hr:Password"] = "S3cret-value",
        });

        var credential = await store.FindAsync(SecretName.Create("hr"), TestContext.Current.CancellationToken);

        credential!.TrustServerCertificate.Should().BeFalse();
    }

    [Theory]
    [InlineData("other", "grant", "S3cret-value")]
    [InlineData("hr", "", "S3cret-value")]
    [InlineData("hr", "grant", "")]
    public async Task FindAsync_should_return_null_when_the_secret_is_absent_or_incomplete(string name, string username, string password)
    {
        var store = Store(new()
        {
            [$"ConnectionSecrets:{name}:Username"] = username,
            [$"ConnectionSecrets:{name}:Password"] = password,
        });

        var credential = await store.FindAsync(SecretName.Create("hr"), TestContext.Current.CancellationToken);

        credential.Should().BeNull();
    }

    private static ConfigurationConnectionSecretStore Store(Dictionary<string, string?> values)
        => new(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
}
