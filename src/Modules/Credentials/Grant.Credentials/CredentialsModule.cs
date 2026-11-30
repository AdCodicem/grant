using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Grant.Credentials;

/// <summary>
/// Registers the Credentials module: the short-lived accounts and credentials Grant creates on the governed databases (PostgreSQL, SQL Server). Its first slices come from the roadmap
/// (docs/roadmap.md); until then it registers nothing.
/// </summary>
public static class CredentialsModule
{
    /// <summary>Registers the module's services.</summary>
    public static IServiceCollection AddCredentialsModule(this IServiceCollection services) => services;

    /// <summary>Maps the module's endpoints under <c>/credentials</c> of the host's API group (<c>/api</c>).</summary>
    public static IEndpointRouteBuilder MapCredentialsEndpoints(this IEndpointRouteBuilder api) => api;
}
