using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Grant.Host.Authentication;

/// <summary>The provider refreshed the session: its new principal; the new tokens are in the properties.</summary>
/// <param name="Principal">The user as the new tokens describe them.</param>
internal sealed record SessionRefreshed(ClaimsPrincipal Principal);

/// <summary>The provider refused to refresh the session, or could not be asked: the session ends.</summary>
/// <param name="Reason">Why, for the logs; never a token.</param>
internal sealed record SessionRefreshRefused(string Reason);

/// <summary>What refreshing a session at the provider did.</summary>
internal union SessionRefreshOutcome(SessionRefreshed, SessionRefreshRefused);

/// <summary>
/// Refreshes a session at the provider's token endpoint (found by discovery) with the session's
/// refresh token, then builds the user's claims from the new tokens the way sign-in does: from the
/// new ID token, validated as at sign-in, then from the user info endpoint when the handler reads
/// it, through the handler's claim actions. Anything short of that refuses the refresh: no refresh
/// token, an error from the provider (<c>invalid_grant</c> once the session or the user is gone),
/// no ID token, one for another subject, or a provider that cannot be reached.
/// </summary>
internal sealed partial class ProviderSessionRefresher(
    IOptionsMonitor<OpenIdConnectOptions> oidcOptions,
    TimeProvider timeProvider,
    ILogger<ProviderSessionRefresher> logger)
{
    public async Task<SessionRefreshOutcome> RefreshAsync(
        ClaimsPrincipal principal,
        AuthenticationProperties properties,
        CancellationToken cancellationToken)
    {
        if (properties.GetTokenValue(OpenIdConnectParameterNames.RefreshToken) is not { Length: > 0 } refreshToken)
        {
            return new SessionRefreshRefused("the provider issued no refresh token at sign-in");
        }

        var subject = principal.FindFirst(BffClaims.Subject)?.Value;
        var options = oidcOptions.Get(OpenIdConnectDefaults.AuthenticationScheme);
        try
        {
            var configuration = await options.ConfigurationManager!.GetConfigurationAsync(cancellationToken);
            var tokens = await RedeemAsync(options, configuration, refreshToken, cancellationToken);
            if (tokens.Error is { Length: > 0 } error)
            {
                return new SessionRefreshRefused($"the provider refused the refresh ({error})");
            }

            if (tokens.IdToken is not { Length: > 0 } idToken)
            {
                return new SessionRefreshRefused("the provider returned no ID token");
            }

            var validation = await ValidateIdTokenAsync(options, configuration, idToken);
            if (!validation.IsValid)
            {
                LogInvalidIdToken(validation.Exception);
                return new SessionRefreshRefused("the refreshed ID token is not valid");
            }

            var identity = validation.ClaimsIdentity;
            if (subject is null || identity.FindFirst(BffClaims.Subject)?.Value != subject)
            {
                return new SessionRefreshRefused("the refreshed ID token names another subject");
            }

            if (await AddUserInfoAsync(options, configuration, identity, tokens.AccessToken, subject, cancellationToken) is { } refused)
            {
                return refused;
            }

            StoreTokens(properties, tokens, refreshToken, idToken);
            return new SessionRefreshed(new ClaimsPrincipal(identity));
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Fail closed: whatever went wrong (provider unreachable, an answer that is not
            // JSON, discovery failing), the session cannot be shown to still be valid.
            LogRefreshFailed(exception);
            return new SessionRefreshRefused("the provider could not be reached or gave an unreadable answer");
        }
    }

    // RFC 6749, section 6, with the client authentication the handler uses for the code (in the
    // body). No scope: the provider then grants the scopes of the sign-in.
    private static async Task<OpenIdConnectMessage> RedeemAsync(
        OpenIdConnectOptions options,
        OpenIdConnectConfiguration configuration,
        string refreshToken,
        CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, string>
        {
            [OpenIdConnectParameterNames.GrantType] = OpenIdConnectGrantTypes.RefreshToken,
            [OpenIdConnectParameterNames.RefreshToken] = refreshToken,
            [OpenIdConnectParameterNames.ClientId] = options.ClientId ?? string.Empty,
        };
        if (options.ClientSecret is { Length: > 0 } secret)
        {
            parameters[OpenIdConnectParameterNames.ClientSecret] = secret;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, configuration.TokenEndpoint);
        request.Content = new FormUrlEncodedContent(parameters);
        request.Version = options.Backchannel.DefaultRequestVersion;
        using var response = await options.Backchannel.SendAsync(request, cancellationToken);
        var message = new OpenIdConnectMessage(await response.Content.ReadAsStringAsync(cancellationToken));
        if (!response.IsSuccessStatusCode && string.IsNullOrEmpty(message.Error))
        {
            message.Error = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
        }

        return message;
    }

    // As the handler validates the ID token at sign-in: its parameters (issuer, audience, the
    // lifetime against TimeProvider), the issuer and signing keys of discovery; a token straight
    // from the token endpoint over TLS need not be signed (OpenID Connect Core 3.1.3.7), but a
    // signed one is checked.
    private static Task<TokenValidationResult> ValidateIdTokenAsync(
        OpenIdConnectOptions options,
        OpenIdConnectConfiguration configuration,
        string idToken)
    {
        var parameters = options.TokenValidationParameters.Clone();
        string[] issuer = [configuration.Issuer];
        parameters.ValidIssuers = parameters.ValidIssuers?.Concat(issuer) ?? issuer;
        parameters.IssuerSigningKeys = parameters.IssuerSigningKeys?.Concat(configuration.SigningKeys) ?? configuration.SigningKeys;
        parameters.RequireSignedTokens = false;
        return options.TokenHandler.ValidateTokenAsync(idToken, parameters);
    }

    // As the handler reads the user info endpoint at sign-in; its claim actions then remove the
    // protocol claims (nonce, aud, exp...) and add the profile claims the ID token lacks.
    private static async Task<SessionRefreshRefused?> AddUserInfoAsync(
        OpenIdConnectOptions options,
        OpenIdConnectConfiguration configuration,
        ClaimsIdentity identity,
        string? accessToken,
        string subject,
        CancellationToken cancellationToken)
    {
        var issuer = options.ClaimsIssuer ?? OpenIdConnectDefaults.AuthenticationScheme;
        if (!options.GetClaimsFromUserInfoEndpoint || string.IsNullOrEmpty(configuration.UserInfoEndpoint))
        {
            using var empty = JsonDocument.Parse("{}");
            RunClaimActions(options, empty.RootElement, identity, issuer);
            return null;
        }

        if (string.IsNullOrEmpty(accessToken))
        {
            return new SessionRefreshRefused("the provider returned no access token for the user info endpoint");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, configuration.UserInfoEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Version = options.Backchannel.DefaultRequestVersion;
        using var response = await options.Backchannel.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return new SessionRefreshRefused($"the user info endpoint answered {(int)response.StatusCode}");
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var json = response.Content.Headers.ContentType?.MediaType == "application/jwt"
            ? Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(new JsonWebToken(body).EncodedPayload))
            : body;
        using var user = JsonDocument.Parse(json);
        if (!user.RootElement.TryGetProperty(BffClaims.Subject, out var userSubject) || userSubject.GetString() != subject)
        {
            return new SessionRefreshRefused("the user info endpoint describes another subject");
        }

        RunClaimActions(options, user.RootElement, identity, issuer);
        return null;
    }

    private static void RunClaimActions(OpenIdConnectOptions options, JsonElement user, ClaimsIdentity identity, string issuer)
    {
        foreach (var action in options.ClaimActions)
        {
            action.Run(user, identity, issuer);
        }
    }

    // The tokens the handler saves at sign-in (SaveTokens), replaced by the new ones; a provider
    // that does not rotate refresh tokens keeps the one the session has.
    private void StoreTokens(AuthenticationProperties properties, OpenIdConnectMessage tokens, string refreshToken, string idToken)
    {
        List<AuthenticationToken> stored =
        [
            new() { Name = OpenIdConnectParameterNames.IdToken, Value = idToken },
            new() { Name = OpenIdConnectParameterNames.RefreshToken, Value = tokens.RefreshToken is { Length: > 0 } rotated ? rotated : refreshToken },
        ];
        if (tokens.AccessToken is { Length: > 0 } accessToken)
        {
            stored.Add(new AuthenticationToken { Name = OpenIdConnectParameterNames.AccessToken, Value = accessToken });
        }

        if (tokens.TokenType is { Length: > 0 } tokenType)
        {
            stored.Add(new AuthenticationToken { Name = OpenIdConnectParameterNames.TokenType, Value = tokenType });
        }

        if (int.TryParse(tokens.ExpiresIn, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds))
        {
            var expiresAt = timeProvider.GetUtcNow().AddSeconds(seconds);
            stored.Add(new AuthenticationToken { Name = "expires_at", Value = expiresAt.ToString("o", CultureInfo.InvariantCulture) });
        }

        properties.StoreTokens(stored);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The refreshed ID token was refused")]
    private partial void LogInvalidIdToken(Exception? exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refreshing a session at the provider failed")]
    private partial void LogRefreshFailed(Exception exception);
}
