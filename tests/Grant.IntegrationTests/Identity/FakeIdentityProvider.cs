using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Grant.IntegrationTests.Identity;

/// <summary>A user as the fake provider describes them in its tokens.</summary>
public sealed record ProviderUser(string Subject, string? Name, string? Email, string[] Roles, string[] Groups);

/// <summary>How the fake provider answers the next refreshes.</summary>
public enum RefreshFailure
{
    /// <summary>It refreshes the session.</summary>
    None,

    /// <summary>It refuses the refresh token, as when the session or the user is gone.</summary>
    InvalidGrant,

    /// <summary>It fails with a server error.</summary>
    ServerError,

    /// <summary>Nothing answers.</summary>
    Unreachable,

    /// <summary>It answers an ID token for another subject.</summary>
    OtherSubject,
}

/// <summary>
/// An OpenID Connect provider in the test process, behind the handler's back channel: it redeems
/// the codes the tests issue, refreshes sessions and answers the user info endpoint, with ID tokens
/// signed by its own key and timed by the tests' clock. Nothing leaves the process.
/// </summary>
public sealed class FakeIdentityProvider(TimeProvider clock) : HttpMessageHandler
{
    public const string Issuer = "https://identity.invalid/realms/grant";
    public const string ClientId = "grant";
    public const string AuthorizationEndpoint = Issuer + "/protocol/openid-connect/auth";
    public const string TokenEndpoint = Issuer + "/protocol/openid-connect/token";
    public const string UserInfoEndpoint = Issuer + "/protocol/openid-connect/userinfo";
    public const string EndSessionEndpoint = Issuer + "/protocol/openid-connect/logout";

    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(5);

    private readonly RsaSecurityKey _signingKey = new(RSA.Create(2048)) { KeyId = "fake-provider" };
    private readonly ConcurrentDictionary<string, ProviderUser> _users = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (string Subject, string Nonce)> _codes = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _refreshTokens = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _accessTokens = new(StringComparer.Ordinal);
    private int _refreshes;

    /// <summary>The provider's metadata, as discovery would read it.</summary>
    public OpenIdConnectConfiguration Configuration
    {
        get
        {
            var configuration = new OpenIdConnectConfiguration
            {
                Issuer = Issuer,
                AuthorizationEndpoint = AuthorizationEndpoint,
                TokenEndpoint = TokenEndpoint,
                UserInfoEndpoint = UserInfoEndpoint,
                EndSessionEndpoint = EndSessionEndpoint,
            };
            configuration.SigningKeys.Add(_signingKey);
            return configuration;
        }
    }

    /// <summary>Whether sign-in hands out a refresh token.</summary>
    public bool IssuesRefreshTokens { get; set; } = true;

    /// <summary>How the next refreshes are answered.</summary>
    public RefreshFailure RefreshFailure { get; set; }

    /// <summary>How many refreshes reached the token endpoint.</summary>
    public int Refreshes => _refreshes;

    /// <summary>Every token handed out, to check that none reaches a log.</summary>
    public IEnumerable<string> IssuedTokens => [.. _refreshTokens.Keys, .. _accessTokens.Keys];

    /// <summary>Creates or changes a user, as an administrator of the provider would.</summary>
    public void SetUser(ProviderUser user) => _users[user.Subject] = user;

    /// <summary>The authorization code the provider hands the browser after <paramref name="subject"/> signs in.</summary>
    public string IssueCode(string subject, string nonce)
    {
        var code = NewToken();
        _codes[code] = (subject, nonce);
        return code;
    }

    /// <summary>Forgets every user, code and token, and answers again.</summary>
    public void Reset()
    {
        _users.Clear();
        _codes.Clear();
        _refreshTokens.Clear();
        _accessTokens.Clear();
        IssuesRefreshTokens = true;
        RefreshFailure = RefreshFailure.None;
        Interlocked.Exchange(ref _refreshes, 0);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.GetLeftPart(UriPartial.Path);
        if (request.Method == HttpMethod.Post && url == TokenEndpoint)
        {
            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
            return form["grant_type"].ToString() switch
            {
                "authorization_code" => RedeemCode(form["code"].ToString()),
                "refresh_token" => Refresh(form["refresh_token"].ToString()),
                _ => Error(HttpStatusCode.BadRequest, "unsupported_grant_type"),
            };
        }

        if (request.Method == HttpMethod.Get && url == UserInfoEndpoint)
        {
            return request.Headers.Authorization is { Scheme: "Bearer", Parameter: { } token }
                && _accessTokens.TryGetValue(token, out var subject) && _users.TryGetValue(subject, out var user)
                ? Json(HttpStatusCode.OK, new Dictionary<string, object?> { ["sub"] = user.Subject, ["name"] = user.Name, ["email"] = user.Email })
                : new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private HttpResponseMessage RedeemCode(string code)
        => _codes.TryRemove(code, out var grant) && _users.TryGetValue(grant.Subject, out var user)
            ? Tokens(user, grant.Nonce, IssuesRefreshTokens)
            : Error(HttpStatusCode.BadRequest, "invalid_grant");

    private HttpResponseMessage Refresh(string refreshToken)
    {
        Interlocked.Increment(ref _refreshes);
        return RefreshFailure switch
        {
            RefreshFailure.Unreachable => throw new HttpRequestException("No route to the provider."),
            RefreshFailure.ServerError => new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("<html>Bad gateway</html>") },
            RefreshFailure.InvalidGrant => Error(HttpStatusCode.BadRequest, "invalid_grant"),
            RefreshFailure.OtherSubject => Tokens(new ProviderUser("mallory", "Mallory", null, [], []), nonce: null, refreshToken: true),
            // Refresh tokens rotate: the one used is spent.
            _ => _refreshTokens.TryRemove(refreshToken, out var subject) && _users.TryGetValue(subject, out var user)
                ? Tokens(user, nonce: null, refreshToken: true)
                : Error(HttpStatusCode.BadRequest, "invalid_grant"),
        };
    }

    private HttpResponseMessage Tokens(ProviderUser user, string? nonce, bool refreshToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var claims = new Dictionary<string, object>
        {
            ["sub"] = user.Subject,
            ["roles"] = user.Roles,
            ["groups"] = user.Groups,
        };
        if (user.Name is not null)
        {
            claims["name"] = user.Name;
        }

        if (user.Email is not null)
        {
            claims["email"] = user.Email;
        }

        if (nonce is not null)
        {
            claims["nonce"] = nonce;
        }

        var idToken = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = ClientId,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + TokenLifetime,
            Claims = claims,
            SigningCredentials = new SigningCredentials(_signingKey, SecurityAlgorithms.RsaSha256),
        });
        var accessToken = NewToken();
        _accessTokens[accessToken] = user.Subject;
        var response = new Dictionary<string, object?>
        {
            ["access_token"] = accessToken,
            ["token_type"] = "Bearer",
            ["expires_in"] = (int)TokenLifetime.TotalSeconds,
            ["id_token"] = idToken,
        };
        if (refreshToken)
        {
            var token = NewToken();
            _refreshTokens[token] = user.Subject;
            response["refresh_token"] = token;
        }

        return Json(HttpStatusCode.OK, response);
    }

    private static HttpResponseMessage Error(HttpStatusCode status, string error)
        => Json(status, new Dictionary<string, object?> { ["error"] = error });

    private static HttpResponseMessage Json(HttpStatusCode status, Dictionary<string, object?> body)
        => new(status) { Content = JsonContent.Create(body) };

    private static string NewToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _signingKey.Rsa.Dispose();
        }

        base.Dispose(disposing);
    }
}
