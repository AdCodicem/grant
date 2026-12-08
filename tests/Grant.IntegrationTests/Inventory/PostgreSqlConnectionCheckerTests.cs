using Grant.Inventory.Connectivity;
using Grant.Inventory.Contracts;
using Grant.Inventory.Domain;
using Grant.SharedKernel.Networking;
using Grant.SharedKernel.Secrets;
using Microsoft.Extensions.Logging.Abstractions;

namespace Grant.IntegrationTests.Inventory;

/// <summary>
/// What the PostgreSQL checker sends a server that is not what it should be, over the network but
/// without Docker: a fake server on 127.0.0.1 plays the impostor.
/// </summary>
public sealed class PostgreSqlConnectionCheckerTests
{
    // Generated for each run: no credential, even a fake one, lives in the repository.
    private static readonly string Password = $"Never-Sent-{Guid.NewGuid():N}";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CheckAsync_should_report_a_server_that_refuses_tls_as_unreachable(bool trustServerCertificate)
    {
        await using var server = FakePostgreSqlServer.RefusingTls();

        var probe = await CheckAsync(server, trustServerCertificate);

        probe.Outcome.Should().Be(ConnectionCheckOutcome.Unreachable);
        server.Connections.Should().Be(1);
        server.SentWithoutTls.Should().BeFalse();
    }

    [Theory]
    [InlineData(FakePostgreSqlServer.PasswordRequest.Cleartext)]
    [InlineData(FakePostgreSqlServer.PasswordRequest.Md5)]
    [InlineData(FakePostgreSqlServer.PasswordRequest.KerberosV5)]
    public async Task CheckAsync_should_send_no_password_to_a_server_that_asks_for_it_otherwise_than_with_scram(FakePostgreSqlServer.PasswordRequest request)
    {
        await using var server = FakePostgreSqlServer.AskingForPassword(request);

        var probe = await CheckAsync(server, trustServerCertificate: true);

        probe.Outcome.Should().Be(ConnectionCheckOutcome.UnsupportedServer);
        server.Connections.Should().Be(1);
        server.StartupReceived.Should().BeTrue();
        server.ReceivedPassword.Should().BeNull();
    }

    [Fact]
    public async Task CheckAsync_should_refuse_a_certificate_it_cannot_validate_unless_the_secret_trusts_the_server()
    {
        await using var server = FakePostgreSqlServer.AskingForPassword(FakePostgreSqlServer.PasswordRequest.Cleartext);

        var probe = await CheckAsync(server, trustServerCertificate: false);

        probe.Outcome.Should().Be(ConnectionCheckOutcome.Unreachable);
        server.StartupReceived.Should().BeFalse();
        server.ReceivedPassword.Should().BeNull();
    }

    private static Task<ConnectionProbe> CheckAsync(FakePostgreSqlServer server, bool trustServerCertificate)
        => new PostgreSqlConnectionChecker(NullLogger<PostgreSqlConnectionChecker>.Instance).CheckAsync(
            new ConnectionTarget(
                DatabaseId.New(TimeProvider.System.GetUtcNow()),
                HostName.Create("127.0.0.1"),
                PortNumber.Create(server.Port),
                CatalogName.Create("sales"),
                new ConnectionCredential("grant_check", Password, trustServerCertificate)),
            TestContext.Current.CancellationToken);
}
