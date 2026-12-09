using Grant.Access.Features.ApproveRequest;
using Grant.Access.Features.CancelRequest;
using Grant.Access.Features.ChangeDatabasePolicy;
using Grant.Access.Features.ChangeKindPolicy;
using Grant.Access.Features.GetDatabasePolicy;
using Grant.Access.Features.GetRequest;
using Grant.Access.Features.ListApprovals;
using Grant.Access.Features.ListDatabaseGrants;
using Grant.Access.Features.ListKindPolicies;
using Grant.Access.Features.ListMyRequests;
using Grant.Access.Features.RefuseRequest;
using Grant.Access.Features.RelinquishGrant;
using Grant.Access.Features.RemoveDatabasePolicy;
using Grant.Access.Features.RevokeGrant;
using Grant.Access.Features.SubmitRequest;
using Grant.Access.Features.SweepRequests;
using Grant.Access.Persistence;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace Grant.Access;

/// <summary>
/// Registers the Access module: access requests, their approval by someone other than the
/// requester, and the time-bound grants they produce, decided by approval policies.
/// </summary>
public static class AccessModule
{
    /// <summary>Who may read policies and request access: any signed-in user.</summary>
    public const string ReadPolicy = "access.read";

    /// <summary>Who may change the environment kinds' policies: inventory administrators.</summary>
    public const string KindPoliciesWritePolicy = "access.kind-policies.write";

    /// <summary>Registers the module's data access: its <see cref="AccessDbContext"/> and its schema for the migration service.</summary>
    /// <remarks>Expects an <see cref="NpgsqlDataSource"/> and an <see cref="AuditInterceptor"/> in the container.</remarks>
    public static IServiceCollection AddAccessData(this IServiceCollection services)
    {
        services.AddDbContext<AccessDbContext>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>(), ConfigureNpgsql)
            .AddInterceptors(provider.GetRequiredService<AuditInterceptor>()));
        services.AddScoped<IModuleDatabase>(provider =>
            new ModuleDatabase<AccessDbContext>(provider.GetRequiredService<AccessDbContext>(), AccessDbContext.Schema));
        return services;
    }

    /// <summary>
    /// Registers the module: data access, settings, the background sweep of lapses and expiries, and
    /// authorization policies. Handlers are found by Mediator; the host registers an
    /// <see cref="SharedKernel.Identity.ICurrentUser"/>.
    /// </summary>
    public static IServiceCollection AddAccessModule(this IServiceCollection services)
    {
        services.AddAccessData();
        services.AddOptions<AccessOptions>()
            .BindConfiguration(AccessOptions.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddHostedService<RequestSweeper>();
        services.AddAuthorizationBuilder()
            .AddPolicy(ReadPolicy, policy => policy.RequireAuthenticatedUser())
            .AddPolicy(KindPoliciesWritePolicy, policy => policy.RequireRole(InventoryRoles.Administrator));
        return services;
    }

    /// <summary>Maps the module's endpoints under <c>/access</c> of the host's API group (<c>/api</c>).</summary>
    public static IEndpointRouteBuilder MapAccessEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/access").WithTags("Access");
        group.MapListKindPolicies();
        group.MapChangeKindPolicy();
        group.MapGetDatabasePolicy();
        group.MapChangeDatabasePolicy();
        group.MapRemoveDatabasePolicy();
        group.MapSubmitRequest();
        group.MapListMyRequests();
        group.MapGetRequest();
        group.MapApproveRequest();
        group.MapRefuseRequest();
        group.MapCancelRequest();
        group.MapRelinquishGrant();
        group.MapRevokeGrant();
        group.MapListApprovals();
        group.MapListDatabaseGrants();
        return api;
    }

    internal static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql)
        => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", AccessDbContext.Schema);
}
