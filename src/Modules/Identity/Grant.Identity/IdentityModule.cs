using AdCodicem.ValueObjects.EntityFrameworkCore;
using Grant.Identity.Contracts;
using Grant.Identity.Features.SearchPeople;
using Grant.Identity.Persistence;
using Grant.Identity.Sessions;
using Grant.SharedKernel.Messaging;
using Grant.SharedKernel.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace Grant.Identity;

/// <summary>
/// Registers the Identity module: the people Grant knows (recorded at each sign-in and session
/// refresh) and the Data Protection keys that encrypt their sessions.
/// </summary>
public static class IdentityModule
{
    /// <summary>Who may read the people directory: any signed-in user.</summary>
    public const string ReadPolicy = "identity.read";

    /// <summary>Registers the module's data access: its <see cref="IdentityDbContext"/> and its schema for the migration service.</summary>
    /// <remarks>Expects an <see cref="NpgsqlDataSource"/> in the container.</remarks>
    public static IServiceCollection AddIdentityData(this IServiceCollection services)
    {
        services.AddDbContext<IdentityDbContext>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>(), ConfigureNpgsql)
            .UseValueObjectQueries()
            .AddInterceptors(provider.GetRequiredService<OutboxInterceptor>()));
        services.AddIntegrationEvents(typeof(PersonRecordedEvent).Assembly);
        services.AddScoped<IModuleDatabase>(provider =>
            new ModuleDatabase<IdentityDbContext>(provider.GetRequiredService<IdentityDbContext>(), IdentityDbContext.Schema));
        return services;
    }

    /// <summary>
    /// Registers the module: data access, the Data Protection key ring kept in the <c>identity</c>
    /// schema and encrypted with the certificate of <c>DataProtection:Certificate</c>, and the
    /// authorization policy. Handlers are found by Mediator.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Outside Development, no certificate is configured, or the one configured cannot protect keys.
    /// </exception>
    public static IHostApplicationBuilder AddIdentityModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddIdentityData();
        builder.Services.AddOutboxRelay<IdentityDbContext>(IdentityDbContext.Schema);
        builder.Services.AddSessionKeys(builder.Configuration, builder.Environment);
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(ReadPolicy, policy => policy.RequireAuthenticatedUser());
        return builder;
    }

    /// <summary>Maps the module's endpoints under <c>/identity</c> of the host's API group (<c>/api</c>).</summary>
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/identity").WithTags("Identity");
        group.MapSearchPeople();
        return api;
    }

    internal static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql)
        => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", IdentityDbContext.Schema);
}
