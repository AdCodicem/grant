using Grant.SharedKernel.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Npgsql;
using Respawn;
using Serilog.Core;
using Testcontainers.PostgreSql;

namespace Grant.IntegrationTests;

/// <summary>
/// The host against a real PostgreSQL in a container, migrated as production migrates
/// it, with a test authentication scheme in place of OpenID Connect and a fixed clock.
/// </summary>
public sealed class GrantApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);

    public const string EndSessionEndpoint = "https://identity.invalid/realms/grant/protocol/openid-connect/logout";

    private PostgreSqlContainer? _postgres;
    private Respawner? _respawner;

    public bool IsAvailable { get; private set; }

    private string ConnectionString { get; set; } = "Host=localhost;Database=unavailable";

    public FakeTimeProvider Clock { get; } = new(Now);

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
            SchemasToInclude = ["inventory", "access"],
            TablesToIgnore = ["__EFMigrationsHistory"],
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
        // AdjustTime, not SetUtcNow: a test may have moved the clock forward.
        Clock.AdjustTime(Now);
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
        builder.UseSetting("Authentication:Oidc:Authority", "https://identity.invalid/realms/grant");
        builder.UseSetting("Authentication:Oidc:ClientId", "grant");

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            // Serilog reads its sinks from the container (ReadFrom.Services). One sink for every
            // host of the run: Serilog's static logger may route one host's events to another's.
            services.AddSingleton<ILogEventSink>(CapturedLogs.Shared);
            services.AddAuthentication(TestAuthenticationHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(TestAuthenticationHandler.SchemeName, _ => { });
            // The provider's metadata, as discovery would read it: no call leaves the test.
            services.Configure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, options =>
                options.Configuration = new OpenIdConnectConfiguration
                {
                    Issuer = "https://identity.invalid/realms/grant",
                    AuthorizationEndpoint = "https://identity.invalid/realms/grant/protocol/openid-connect/auth",
                    EndSessionEndpoint = EndSessionEndpoint,
                });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultScheme = TestAuthenticationHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthenticationHandler.SchemeName;
            });
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }
    }

    private static bool IsCi => Environment.GetEnvironmentVariable("CI") is "true" or "1";
}
