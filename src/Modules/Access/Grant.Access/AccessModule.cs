using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Grant.Access;

/// <summary>
/// Registers the Access module: access requests, their approval by someone other than the requester, and the time-bound grants they produce. Its first slices come from the roadmap
/// (docs/roadmap.md); until then it registers nothing.
/// </summary>
public static class AccessModule
{
    /// <summary>Registers the module's services.</summary>
    public static IServiceCollection AddAccessModule(this IServiceCollection services) => services;

    /// <summary>Maps the module's endpoints under <c>/access</c> of the host's API group (<c>/api</c>).</summary>
    public static IEndpointRouteBuilder MapAccessEndpoints(this IEndpointRouteBuilder api) => api;
}
