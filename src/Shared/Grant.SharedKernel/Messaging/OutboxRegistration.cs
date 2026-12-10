using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Grant.SharedKernel.Messaging;

/// <summary>Registers integration events, the outbox interceptor and the modules' relays.</summary>
public static class OutboxRegistration
{
    /// <summary>
    /// Registers the integration events of <paramref name="contracts"/> in the host's one
    /// <see cref="IntegrationEventTypes"/>, and the <see cref="OutboxInterceptor"/> that writes
    /// them; each module calls it with its <c>Contracts</c> assembly.
    /// </summary>
    public static IServiceCollection AddIntegrationEvents(this IServiceCollection services, params Assembly[] contracts)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(contracts);
        var types = services
            .Where(descriptor => descriptor.ServiceType == typeof(IntegrationEventTypes))
            .Select(descriptor => descriptor.ImplementationInstance)
            .OfType<IntegrationEventTypes>()
            .FirstOrDefault();
        if (types is null)
        {
            types = new IntegrationEventTypes();
            services.AddSingleton(types);
        }

        foreach (var assembly in contracts)
        {
            types.AddFrom(assembly);
        }

        services.TryAddSingleton<OutboxInterceptor>();
        return services;
    }

    /// <summary>
    /// Relays the outbox of <typeparamref name="TContext"/>'s module in the background, with its
    /// readiness check; the context maps it with <see cref="OutboxModel.AddOutbox"/>.
    /// </summary>
    public static IServiceCollection AddOutboxRelay<TContext>(this IServiceCollection services, string schema)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddIntegrationEvents();
        services.AddOptions<OutboxOptions>()
            .BindConfiguration(OutboxOptions.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.TryAddScoped<OutboxRelay<TContext>>();
        services.AddHostedService<OutboxRelayService<TContext>>();
        services.AddHealthChecks().AddCheck<OutboxHealthCheck<TContext>>($"outbox-{schema}", tags: ["ready"]);
        return services;
    }
}
