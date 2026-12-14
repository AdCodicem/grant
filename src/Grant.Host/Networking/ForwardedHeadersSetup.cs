using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

namespace Grant.Host.Networking;

/// <summary>
/// The client's address and scheme as the trusted reverse proxy saw them, so that the audit's
/// client address, the OpenID Connect redirect and the cookie's Secure flag see the client's view.
/// </summary>
internal static class ForwardedHeadersSetup
{
    /// <summary>Reads the trusted proxies from <see cref="ForwardedHeadersSettings.Section"/>, refusing to start on a malformed one.</summary>
    public static IServiceCollection AddTrustedProxies(this IServiceCollection services)
    {
        services.AddOptions<ForwardedHeadersSettings>()
            .BindConfiguration(ForwardedHeadersSettings.Section)
            .Validate(
                settings => settings.IsValid,
                $"{ForwardedHeadersSettings.Section}: every KnownProxies entry is an IP address, every KnownNetworks entry a CIDR block such as 10.0.0.0/8, with no host bits set.")
            .ValidateOnStart();
        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<ForwardedHeadersSettings>>((options, settings) =>
            {
                // Replaces the defaults (loopback) and whatever ASPNETCORE_FORWARDEDHEADERS_ENABLED set,
                // which trusts every sender: only the configured proxies are trusted, none by default.
                options.KnownProxies.Clear();
                options.KnownIPNetworks.Clear();
                if (!settings.Value.IsEnabled)
                {
                    options.ForwardedHeaders = ForwardedHeaders.None;
                    return;
                }

                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                // Walks back through every trusted proxy of a chain and stops at the first address
                // that is not one: that address is the client's.
                options.ForwardLimit = null;
                foreach (var proxy in settings.Value.Proxies)
                {
                    options.KnownProxies.Add(proxy);
                }

                foreach (var network in settings.Value.Networks)
                {
                    options.KnownIPNetworks.Add(network);
                }
            });
        return services;
    }
}
