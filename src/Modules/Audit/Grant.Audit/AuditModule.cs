using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Grant.Audit;

/// <summary>
/// Registers the Audit module: the append-only record of every decision and action taken through Grant. Its first slices come from the roadmap
/// (docs/roadmap.md); until then it registers nothing.
/// </summary>
public static class AuditModule
{
    /// <summary>Registers the module's services.</summary>
    public static IServiceCollection AddAuditModule(this IServiceCollection services) => services;

    /// <summary>Maps the module's endpoints under <c>/audit</c> of the host's API group (<c>/api</c>).</summary>
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder api) => api;
}
