using Grant.Audit.Contracts;
using Grant.Audit.Features.Chain;
using Grant.Audit.Features.CountEntries;
using Grant.Audit.Features.PurgeRecords;
using Grant.Audit.Features.ReadRecords;
using Grant.Audit.Features.RecordEvents;
using Grant.Audit.Features.RecordReads;
using Grant.Audit.Features.Streams;
using Grant.Audit.Features.VerifyIntegrity;
using Grant.Audit.Persistence;
using Grant.Inventory.Contracts;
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

namespace Grant.Audit;

/// <summary>
/// Registers the Audit module: the append-only, hash-chained record of every decision and action
/// taken through Grant, fed by every module's integration events and by the host's direct entries.
/// </summary>
public static class AuditModule
{
    /// <summary>Who may read the whole trail and check its integrity: auditors and inventory administrators.</summary>
    public const string ReadAllPolicy = "audit.read-all";

    /// <summary>Registers the module's data access: its <see cref="AuditDbContext"/> and its schema for the migration service.</summary>
    /// <remarks>Expects an <see cref="NpgsqlDataSource"/> in the container.</remarks>
    public static IServiceCollection AddAuditData(this IServiceCollection services)
    {
        services.AddDbContext<AuditDbContext>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>(), ConfigureNpgsql));
        services.AddScoped<IModuleDatabase>(provider =>
            new ModuleDatabase<AuditDbContext>(provider.GetRequiredService<AuditDbContext>(), AuditDbContext.Schema));
        return services;
    }

    /// <summary>
    /// Registers the module: data access, the chain, the subscriber that records every integration
    /// event, the direct trail, the counter of repeated entries, the retention purge, the streams to a SIEM and the authorization policy.
    /// </summary>
    public static IServiceCollection AddAuditModule(this IServiceCollection services)
    {
        services.AddAuditData();
        services.AddOptions<AuditOptions>()
            .BindConfiguration(AuditOptions.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddScoped<AuditChain>();
        services.AddScoped<IAuditTrail, DirectAuditTrail>();
        services.AddSingleton<AuditCounter>();
        services.AddSingleton<IAuditCounter>(provider => provider.GetRequiredService<AuditCounter>());
        services.AddHostedService<AuditCounterFlusher>();
        services.AddIntegrationEvents();
        services.AddScoped<IIntegrationEventSubscriber<IntegrationEvent>, RecordIntegrationEvents>();
        services.AddHostedService<AuditPurger>();
        services.AddScoped<AuditReadsFilter>();
        services.AddHostedService<AuditLevelRecorder>();
        services.AddAuditStreams();
        services.AddAuthorizationBuilder()
            .AddPolicy(ReadAllPolicy, policy => policy.RequireRole(AuditRoles.Auditor, InventoryRoles.Administrator));
        return services;
    }

    /// <summary>Maps the module's endpoints under <c>/audit</c> of the host's API group (<c>/api</c>).</summary>
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/audit").WithTags("Audit");
        group.MapVerifyIntegrity();
        group.MapReadRecords();
        return api;
    }

    private static void AddAuditStreams(this IServiceCollection services)
    {
        services.AddOptions<AuditStreamOptions>()
            .BindConfiguration(AuditStreamOptions.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AuditStreamOptions>, AuditStreamOptionsValidator>();
        services.AddScoped<IAuditSink, WebhookAuditSink>();
        services.AddScoped<IAuditSink, SyslogAuditSink>();
        services.AddScoped<AuditStreamer>();
        // As the notifications' client: the endpoint is the operator's, a redirect is not followed,
        // and nothing is logged, since the URL can be the receiver's only credential.
        services.AddHttpClient(WebhookAuditSink.ClientName, client => client.Timeout = WebhookAuditSink.Timeout)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();
        services.AddHostedService<AuditStreamService>();
        services.AddHealthChecks().AddCheck<AuditStreamHealthCheck>("audit-streams", tags: ["ready"]);
    }

    internal static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql)
        => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", AuditDbContext.Schema);
}
