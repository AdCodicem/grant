using Grant.Access.Features.ApproveRequest;
using Grant.Access.Features.CancelRequest;
using Grant.Access.Features.ChangeDatabasePolicy;
using Grant.Access.Features.ChangeKindPolicy;
using Grant.Access.Features.GetDatabasePolicy;
using Grant.Access.Features.GetRequest;
using Grant.Access.Features.InventoryChanges;
using Grant.Access.Features.ListApprovals;
using Grant.Access.Features.ListDatabaseGrants;
using Grant.Access.Features.ListKindPolicies;
using Grant.Access.Features.ListMyRequests;
using Grant.Access.Features.Notifications;
using Grant.Access.Features.RefuseRequest;
using Grant.Access.Features.RelinquishGrant;
using Grant.Access.Features.RemoveDatabasePolicy;
using Grant.Access.Features.RevokeGrant;
using Grant.Access.Features.SubmitRequest;
using Grant.Access.Features.SweepRequests;
using Grant.Access.Persistence;
using Grant.Inventory.Contracts;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Messaging;
using Grant.SharedKernel.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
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
    /// <remarks>
    /// Expects an <see cref="NpgsqlDataSource"/>, an <see cref="AuditInterceptor"/>, an
    /// <see cref="ICurrentActor"/> and a <see cref="TimeProvider"/> in the container.
    /// </remarks>
    public static IServiceCollection AddAccessData(this IServiceCollection services)
    {
        services.AddDbContext<AccessDbContext>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>(), ConfigureNpgsql)
            .AddInterceptors(
                provider.GetRequiredService<AuditInterceptor>(),
                new NotificationInterceptor(provider.GetRequiredService<ICurrentActor>(), provider.GetRequiredService<TimeProvider>()),
                provider.GetRequiredService<OutboxInterceptor>()));
        services.AddIntegrationEvents(typeof(Contracts.AccessRequestEvent).Assembly);
        services.AddScoped<IModuleDatabase>(provider =>
            new ModuleDatabase<AccessDbContext>(provider.GetRequiredService<AccessDbContext>(), AccessDbContext.Schema));
        return services;
    }

    /// <summary>
    /// Registers the module: data access, settings, the background sweep of lapses and expiries, the
    /// notifications and their dispatcher, the subscriber that announces the policy changes the
    /// inventory causes, and authorization policies. Handlers are found by
    /// Mediator; the host registers an <see cref="SharedKernel.Identity.ICurrentUser"/>.
    /// </summary>
    public static IServiceCollection AddAccessModule(this IServiceCollection services)
    {
        services.AddAccessData();
        services.AddOutboxRelay<AccessDbContext>(AccessDbContext.Schema);
        services.AddOptions<AccessOptions>()
            .BindConfiguration(AccessOptions.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddHostedService<RequestSweeper>();
        services.AddNotifications();
        services.AddScoped<AnnounceInventoryPolicyChanges>();
        services.AddScoped<IIntegrationEventSubscriber<EnvironmentReclassifiedEvent>>(provider => provider.GetRequiredService<AnnounceInventoryPolicyChanges>());
        services.AddScoped<IIntegrationEventSubscriber<DatabaseMovedEvent>>(provider => provider.GetRequiredService<AnnounceInventoryPolicyChanges>());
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

    private static void AddNotifications(this IServiceCollection services)
    {
        services.AddOptions<NotificationOptions>()
            .BindConfiguration(NotificationOptions.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<NotificationOptions>, NotificationOptionsValidator>();
        services.AddScoped<NotificationExpander>();
        services.AddScoped<WebhookSender>();
        services.AddScoped<SmtpEmailSender>();
        // The endpoint is the operator's: a redirect elsewhere is not followed. Its URL can be the
        // receiver's only credential (a chat workflow checks no signature), so the client logs nothing:
        // the factory's loggers would write it at every delivery. The service defaults' resilience
        // handler gives an attempt 10 seconds and does not retry a POST; the client says the same.
        services.AddHttpClient(WebhookSender.ClientName, client => client.Timeout = WebhookSender.Timeout)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();
        services.AddHostedService<NotificationDispatcher>();
    }

    internal static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql)
        => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", AccessDbContext.Schema);
}
