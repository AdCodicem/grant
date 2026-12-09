using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;

namespace Grant.IntegrationTests.Identity;

/// <summary>
/// A browser against a test host: it signs in through the real OpenID Connect flow (the fake
/// provider plays the provider's pages), then keeps the session cookie. Cookies are kept by hand:
/// the hosts date them by the tests' clock, which a cookie container would read as expired.
/// </summary>
public sealed class Browser : IDisposable
{
    public const string SessionCookie = "__Host-grant";

    private readonly HttpClient _client;
    private readonly Dictionary<string, string> _cookies = new(StringComparer.Ordinal);

    public Browser(WebApplicationFactory<Program> host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false,
            BaseAddress = new Uri("https://localhost"),
        });
    }

    /// <summary>Whether the browser holds a session cookie.</summary>
    public bool HasSession => _cookies.Keys.Any(name => name.StartsWith(SessionCookie, StringComparison.Ordinal));

    /// <summary>The cookies the browser holds, to carry them to another host.</summary>
    public IReadOnlyDictionary<string, string> Cookies => _cookies;

    /// <summary>Signs in as <paramref name="subject"/>, who must exist at <paramref name="provider"/>.</summary>
    public async Task SignInAsync(FakeIdentityProvider provider, string subject)
    {
        ArgumentNullException.ThrowIfNull(provider);
        using var login = await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/bff/login?returnUrl=/"));
        login.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var authorization = QueryHelpers.ParseQuery(login.Headers.Location!.Query);
        var code = provider.IssueCode(subject, authorization["nonce"].ToString());

        using var callback = await SendAsync(new HttpRequestMessage(HttpMethod.Post, "/signin-oidc")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["code"] = code,
                ["state"] = authorization["state"].ToString(),
            }),
        });
        callback.StatusCode.Should().Be(HttpStatusCode.Redirect, "the host signs the user in, then returns to the SPA");
        HasSession.Should().BeTrue();
    }

    /// <summary>Takes the cookies of another browser, as if the same browser met another host.</summary>
    public void Restore(IReadOnlyDictionary<string, string> cookies)
    {
        ArgumentNullException.ThrowIfNull(cookies);
        foreach (var (name, value) in cookies)
        {
            _cookies[name] = value;
        }
    }

    public Task<HttpResponseMessage> GetAsync(string url) => SendAsync(new HttpRequestMessage(HttpMethod.Get, url));

    public Task<HttpResponseMessage> PutAsJsonAsync<T>(string url, T body)
        => SendAsync(new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(body), Headers = { { "X-CSRF", "1" } } });

    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        ArgumentNullException.ThrowIfNull(request);
        using (request)
        {
            if (_cookies.Count > 0)
            {
                request.Headers.Add("Cookie", string.Join("; ", _cookies.Select(cookie => $"{cookie.Key}={cookie.Value}")));
            }

            var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);
            if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var setCookie in setCookies)
                {
                    Keep(setCookie);
                }
            }

            return response;
        }
    }

    public void Dispose() => _client.Dispose();

    // A deleted cookie comes back empty, dated 1970.
    private void Keep(string setCookie)
    {
        var pair = setCookie.Split(';', 2)[0];
        var separator = pair.IndexOf('=', StringComparison.Ordinal);
        var name = pair[..separator].Trim();
        var value = pair[(separator + 1)..].Trim();
        if (value.Length == 0 || setCookie.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase))
        {
            _cookies.Remove(name);
        }
        else
        {
            _cookies[name] = value;
        }
    }
}
