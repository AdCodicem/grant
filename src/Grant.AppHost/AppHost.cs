// Local development only: one command (`aspire run`) starts Grant, its database,
// a development OpenID Connect provider and sample databases for Grant to govern.
// Production runs the container image with configuration from the platform.
var builder = DistributedApplication.CreateBuilder(args);

// Grant's own store: one database, one schema per module.
var postgres = builder.AddPostgres("postgres")
    .WithDataVolume()
    .WithPgWeb();
var grantDb = postgres.AddDatabase("grantdb");

// Databases Grant governs, to try the connectors against both supported engines. Grant's
// credential for each is a secret named after the server (`target-postgres`,
// `target-sqlserver`) and bound to its endpoint as the dashboard shows it (localhost and the
// host port): register the databases with those names, that host and port, then check their
// connection. Both serve TLS, as Grant requires, with self-signed certificates (PostgreSQL the
// image's snake-oil one), hence TrustServerCertificate.
var targetPostgres = builder.AddPostgres("target-postgres")
    .WithArgs(
        "-c", "ssl=on",
        "-c", "ssl_cert_file=/etc/ssl/certs/ssl-cert-snakeoil.pem",
        "-c", "ssl_key_file=/etc/ssl/private/ssl-cert-snakeoil.key");
targetPostgres.AddDatabase("sales");
var targetSqlServer = builder.AddSqlServer("target-sqlserver");
targetSqlServer.AddDatabase("hr");

// Development OIDC provider. A plain container: the Aspire Keycloak integration is
// preview only. The realm (the `grant` client, its roles and groups, the users alice,
// an inventory administrator, and bob, a reader in the sales-dba group) is imported
// from ./Realms, with SSO sessions as long as Grant's (8 hours idle, 12 at most) so that
// its five-minute refreshes keep working; the client secret and the users' password come
// from secret parameters, never from the file.
var keycloakAdminPassword = builder.AddParameter("keycloak-admin-password", secret: true);
var oidcClientSecret = builder.AddParameter("oidc-client-secret", secret: true);
var devUserPassword = builder.AddParameter("dev-user-password", secret: true);
var keycloak = builder.AddContainer("keycloak", "quay.io/keycloak/keycloak", "26.8.2")
    .WithArgs("start-dev", "--import-realm")
    .WithBindMount("./Realms", "/opt/keycloak/data/import", isReadOnly: true)
    .WithEnvironment("KC_BOOTSTRAP_ADMIN_USERNAME", "admin")
    .WithEnvironment("KC_BOOTSTRAP_ADMIN_PASSWORD", keycloakAdminPassword)
    .WithEnvironment("GRANT_CLIENT_SECRET", oidcClientSecret)
    .WithEnvironment("GRANT_DEV_USER_PASSWORD", devUserPassword)
    .WithHttpEndpoint(port: 8080, targetPort: 8080, name: "http")
    .WithLifetime(ContainerLifetime.Persistent);

var migrations = builder.AddDotnetProject("migrations", "../Grant.MigrationService/Grant.MigrationService.csproj")
    .WithReference(grantDb)
    .WaitFor(grantDb);

var host = builder.AddDotnetProject("host", "../Grant.Host/Grant.Host.csproj")
    .WithReference(grantDb)
    .WaitForCompletion(migrations)
    .WaitFor(keycloak)
    .WithEnvironment("Authentication__Oidc__Authority", ReferenceExpression.Create($"{keycloak.GetEndpoint("http")}/realms/grant"))
    .WithEnvironment("Authentication__Oidc__ClientId", "grant")
    .WithEnvironment("Authentication__Oidc__ClientSecret", oidcClientSecret)
    .WithEnvironment("ConnectionSecrets__target-postgres__Hosts__0", targetPostgres.Resource.PrimaryEndpoint.Property(EndpointProperty.HostAndPort))
    .WithEnvironment("ConnectionSecrets__target-postgres__Username", "postgres")
    .WithEnvironment("ConnectionSecrets__target-postgres__Password", targetPostgres.Resource.PasswordParameter)
    .WithEnvironment("ConnectionSecrets__target-postgres__TrustServerCertificate", "true")
    .WithEnvironment("ConnectionSecrets__target-sqlserver__Hosts__0", targetSqlServer.Resource.PrimaryEndpoint.Property(EndpointProperty.HostAndPort))
    .WithEnvironment("ConnectionSecrets__target-sqlserver__Username", "sa")
    .WithEnvironment("ConnectionSecrets__target-sqlserver__Password", targetSqlServer.Resource.PasswordParameter)
    .WithEnvironment("ConnectionSecrets__target-sqlserver__TrustServerCertificate", "true")
    .WithExternalHttpEndpoints();

// The SPA in development: Vite serves it on a fixed port (the realm's redirect URIs
// name it) and proxies /api, /bff and the OIDC callbacks to the host, so the browser
// sees a single origin.
builder.AddViteApp("web", "../web")
    .WithPnpm()
    .WithEndpoint("http", endpoint => endpoint.Port = 5173)
    .WithReference(host)
    .WaitFor(host);

await builder.Build().RunAsync();
