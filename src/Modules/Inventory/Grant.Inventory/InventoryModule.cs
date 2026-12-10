using Grant.Inventory.Connectivity;
using Grant.Inventory.Contracts;
using Grant.Inventory.Features.ChangeOwners;
using Grant.Inventory.Features.ChangeProfiles;
using Grant.Inventory.Features.CheckConnection;
using Grant.Inventory.Features.DefineEnvironment;
using Grant.Inventory.Features.EditDatabase;
using Grant.Inventory.Features.GetDatabase;
using Grant.Inventory.Features.ListDatabases;
using Grant.Inventory.Features.ListEnvironments;
using Grant.Inventory.Features.RegisterDatabase;
using Grant.Inventory.Features.RetireDatabase;
using Grant.Inventory.Persistence;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Messaging;
using Grant.SharedKernel.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace Grant.Inventory;

/// <summary>Registers the Inventory module: the databases whose access Grant governs.</summary>
public static class InventoryModule
{
    /// <summary>Who may read the inventory.</summary>
    public const string ReadPolicy = "inventory.read";

    /// <summary>Who may register or change databases and environments.</summary>
    public const string WritePolicy = "inventory.write";

    /// <summary>The role that grants <see cref="WritePolicy"/>.</summary>
    public const string AdministratorRole = InventoryRoles.Administrator;

    /// <summary>Registers the module's data access: its <see cref="InventoryDbContext"/> and its schema for the migration service.</summary>
    /// <remarks>Expects an <see cref="NpgsqlDataSource"/> and an <see cref="AuditInterceptor"/> in the container.</remarks>
    public static IServiceCollection AddInventoryData(this IServiceCollection services)
    {
        services.AddDbContext<InventoryDbContext>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>(), ConfigureNpgsql)
            .AddInterceptors(provider.GetRequiredService<AuditInterceptor>(), provider.GetRequiredService<OutboxInterceptor>()));
        services.AddIntegrationEvents(typeof(DatabaseId).Assembly);
        services.AddScoped<IModuleDatabase>(provider =>
            new ModuleDatabase<InventoryDbContext>(provider.GetRequiredService<InventoryDbContext>(), InventoryDbContext.Schema));
        return services;
    }

    /// <summary>
    /// Registers the module: data access, connection checkers and authorization policies. Handlers
    /// are found by Mediator; the host registers an <see cref="SharedKernel.Secrets.IConnectionSecretStore"/>.
    /// </summary>
    public static IServiceCollection AddInventoryModule(this IServiceCollection services)
    {
        services.AddInventoryData();
        services.AddOutboxRelay<InventoryDbContext>(InventoryDbContext.Schema);
        services.AddSingleton<IConnectionChecker, PostgreSqlConnectionChecker>();
        services.AddSingleton<IConnectionChecker, SqlServerConnectionChecker>();
        services.AddAuthorizationBuilder()
            .AddPolicy(ReadPolicy, policy => policy.RequireAuthenticatedUser())
            .AddPolicy(WritePolicy, policy => policy.RequireRole(AdministratorRole));
        return services;
    }

    /// <summary>Maps the module's endpoints under <c>/inventory</c> of the host's API group (<c>/api</c>).</summary>
    public static IEndpointRouteBuilder MapInventoryEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/inventory").WithTags("Inventory");
        group.MapRegisterDatabase();
        group.MapGetDatabase();
        group.MapListDatabases();
        group.MapEditDatabase();
        group.MapChangeOwners();
        group.MapChangeProfiles();
        group.MapRetireDatabase();
        group.MapCheckConnection();
        group.MapDefineEnvironment();
        group.MapListEnvironments();
        return api;
    }

    internal static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql)
        => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", InventoryDbContext.Schema);
}
