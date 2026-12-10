using System.Globalization;
using Grant.Access.Features.Notifications;
using Grant.Audit.Features.CountEntries;
using Grant.IntegrationTests.Access;
using Grant.IntegrationTests.Identity;
using Grant.SharedKernel.Messaging;
using Grant.SharedKernel.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Respawn;
using Respawn.Graph;
using Serilog.Core;
using Testcontainers.PostgreSql;

namespace Grant.IntegrationTests;

/// <summary>
/// The host against a real PostgreSQL in a container, migrated as production migrates it, with
/// a fixed clock. A request carrying the test headers signs in with the test scheme; any other
/// goes through the real session cookie, issued by the OpenID Connect handler against
/// <see cref="Provider"/>, which plays the provider in the process. The Data Protection keys
/// are encrypted with <see cref="TestCertificate.Shared"/>, as outside Development they must be.
/// </summary>
public sealed class GrantApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);

    public const string EndSessionEndpoint = FakeIdentityProvider.EndSessionEndpoint;

    /// <summary>Grant's public address, as notifications link to it.</summary>
    public const string BaseUrl = "https://grant.example.test";

    /// <summary>The operator's webhook endpoint, as the host is configured with it.</summary>
    public const string WebhookUrl = "https://hooks.example.test/grant";

    /// <summary>The reverse proxy the host trusts, by its address.</summary>
    public const string TrustedProxy = "192.0.2.10";

    /// <summary>The network of reverse proxies the host trusts.</summary>
    public const string TrustedNetwork = "198.51.100.0/24";

    private const string TestOrCookieScheme = "TestOrCookie";

    private PostgreSqlContainer? _postgres;
    private Respawner? _respawner;

    public bool IsAvailable { get; private set; }

    private string ConnectionString { get; set; } = "Host=localhost;Database=unavailable";

    public FakeTimeProvider Clock { get; } = new(Now);

    /// <summary>The OpenID Connect provider the host talks to, in the process.</summary>
    public FakeIdentityProvider Provider => field ??= new FakeIdentityProvider(Clock);

    /// <summary>The organization's SMTP server, in the process: email notifications land here.</summary>
    public FakeSmtpServer Smtp => field ??= FakeSmtpServer.Start();

    /// <summary>The operator's webhook endpoint, in the process.</summary>
    public WebhookReceiver Webhooks { get; } = new();

    /// <summary>The connection string of the test database, for tests that read a table directly.</summary>
    public string DatabaseConnectionString => ConnectionString;

    /// <summary>Changes a configuration value of the running host, as a platform would.</summary>
    public void SetSetting(string key, string? value) => Services.GetRequiredService<IConfiguration>()[key] = value;

    public async ValueTask InitializeAsync()
    {
        try
        {
            // Built here, not in a field: without Docker, building the container throws.
            _postgres = new PostgreSqlBuilder("postgres:18.7").Build();
            await _postgres.StartAsync();
        }
        catch (Exception) when (!IsCi)
        {
            // No Docker on this developer machine: the tests skip themselves.
            return;
        }

        ConnectionString = _postgres.GetConnectionString();
        await using (var scope = Services.CreateAsyncScope())
        {
            foreach (var database in scope.ServiceProvider.GetServices<IModuleDatabase>())
            {
                await database.MigrateAsync(CancellationToken.None);
            }
        }

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = ["inventory", "access", "identity"],
            // The key ring stays: the running host keeps using the key it holds in memory.
            TablesToIgnore = ["__EFMigrationsHistory", new Table("identity", "data_protection_keys")],
        });
        IsAvailable = true;
    }

    public async Task ResetAsync()
    {
        if (_respawner is null)
        {
            return;
        }

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await _respawner.ResetAsync(connection);
        // The audit trail refuses any delete: its triggers are set aside to empty it, then the
        // anchor goes back to the genesis.
        await using (var reset = new NpgsqlCommand(
            """
            ALTER TABLE audit.records DISABLE TRIGGER USER;
            ALTER TABLE audit.anchor DISABLE TRIGGER USER;
            TRUNCATE audit.records;
            TRUNCATE audit.stream_cursors;
            ALTER TABLE audit.purges DISABLE TRIGGER USER;
            TRUNCATE audit.purges;
            ALTER TABLE audit.purges ENABLE TRIGGER USER;
            UPDATE audit.anchor SET "Sequence" = 0, "Hash" = repeat('0', 64), "PurgedAt" = NULL;
            ALTER TABLE audit.records ENABLE TRIGGER USER;
            ALTER TABLE audit.anchor ENABLE TRIGGER USER;
            """,
            connection))
        {
            await reset.ExecuteNonQueryAsync();
        }

        Services.GetRequiredService<AuditCounter>().Clear();
        // AdjustTime, not SetUtcNow: a test may have moved the clock forward.
        Clock.AdjustTime(Now);
        Provider.Reset();
        Smtp.Reset();
        Webhooks.Reset();
    }

    /// <summary>A client that signs in as <paramref name="subject"/> with <paramref name="roles"/>, or anonymous.</summary>
    public HttpClient CreateClient(string? subject, params string[] roles)
    {
        var client = CreateClient();
        if (subject is not null)
        {
            client.DefaultRequestHeaders.Add(TestAuthenticationHandler.SubjectHeader, subject);
            client.DefaultRequestHeaders.Add(TestAuthenticationHandler.RolesHeader, string.Join(',', roles));
        }

        client.DefaultRequestHeaders.Add("X-CSRF", "1");
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // Read when the host builds, after the container started.
        builder.UseSetting("ConnectionStrings:grantdb", ConnectionString);
        builder.UseSetting("Authentication:Oidc:Authority", FakeIdentityProvider.Issuer);
        builder.UseSetting("Authentication:Oidc:ClientId", FakeIdentityProvider.ClientId);
        builder.UseSetting("DataProtection:Certificate:Path", TestCertificate.Shared.PfxPath);
        builder.UseSetting("DataProtection:Certificate:Password", TestCertificate.Shared.Password);
        // Tests record lapses and expiries by sending SweepRequests themselves, when they choose.
        builder.UseSetting("Access:SweepEnabled", "false");
        // Tests send notifications by sending DispatchNotifications themselves, when they choose.
        builder.UseSetting("Notifications:DispatchEnabled", "false");
        // Tests relay the outboxes and purge the audit trail themselves, when they choose.
        builder.UseSetting("Outbox:RelayEnabled", "false");
        builder.UseSetting("Audit:PurgeEnabled", "false");
        // Tests write the counted refusals themselves (AuditApi.AuditRecordsAsync does).
        builder.UseSetting("Audit:CountFlushEnabled", "false");
        // Every call of the test server without a remote address header shares one partition:
        // lowering the limit is the rate limiting tests' business.
        builder.UseSetting("RateLimiting:Anonymous:PermitLimit", "1000000");
        builder.UseSetting("Notifications:BaseUrl", BaseUrl);
        builder.UseSetting("Notifications:Email:Host", "127.0.0.1");
        builder.UseSetting("Notifications:Email:Port", Smtp.Port.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("Notifications:Email:Security", "None");
        builder.UseSetting("Notifications:Email:From", "grant@example.test");
        builder.UseSetting("Notifications:Webhook:Url", WebhookUrl);
        builder.UseSetting("Notifications:Webhook:Secret", Webhooks.Secret);
        builder.UseSetting("ForwardedHeaders:KnownProxies:0", TrustedProxy);
        builder.UseSetting("ForwardedHeaders:KnownNetworks:0", TrustedNetwork);

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            // The test server has no connection: a call names the address it comes from, ahead of
            // any other startup filter (ASPNETCORE_FORWARDEDHEADERS_ENABLED adds one).
            services.Insert(0, ServiceDescriptor.Singleton<IStartupFilter, RemoteAddressStartupFilter>());
            // The test events of Grant.IntegrationTests.Messaging, for the audit trail's tests.
            services.AddIntegrationEvents(typeof(Messaging.ThingRenamed).Assembly);
            services.AddHttpClient(WebhookSender.ClientName).ConfigurePrimaryHttpMessageHandler(Webhooks.CreateHandler);
            // Serilog reads its sinks from the container (ReadFrom.Services). One sink for every
            // host of the run: Serilog's static logger may route one host's events to another's.
            services.AddSingleton<ILogEventSink>(CapturedLogs.Shared);
            services.AddAuthentication(TestAuthenticationHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(TestAuthenticationHandler.SchemeName, _ => { })
                .AddPolicyScheme(TestOrCookieScheme, displayName: null, options => options.ForwardDefaultSelector = context =>
                    context.Request.Headers.ContainsKey(TestAuthenticationHandler.SubjectHeader)
                        ? TestAuthenticationHandler.SchemeName
                        : CookieAuthenticationDefaults.AuthenticationScheme);
            // The provider's metadata, as discovery would read it, and its endpoints behind the
            // back channel: no call leaves the test.
            services.Configure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, options =>
            {
                options.Configuration = Provider.Configuration;
                options.Backchannel = new HttpClient(Provider, disposeHandler: false);
            });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultScheme = TestOrCookieScheme;
                options.DefaultChallengeScheme = TestOrCookieScheme;
            });
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Provider.Dispose();
        await Smtp.DisposeAsync();
        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }
    }

    private static bool IsCi => Environment.GetEnvironmentVariable("CI") is "true" or "1";
}
