using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Grant.Access.Features.Notifications;
using Grant.Access.Features.SweepRequests;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Grant.IntegrationTests.Access;

/// <summary>The Access module's routes and helpers, shared by its tests.</summary>
internal static class AccessApi
{
    public const string Policies = "/api/access/policies";
    public const string Requests = "/api/access/requests";
    public const string Approvals = "/api/access/approvals";

    public static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static string IdOf(string databaseRoute) => databaseRoute.Split('/')[^1];

    public static string PolicyOf(string databaseRoute) => $"/api/access/databases/{IdOf(databaseRoute)}/policy";

    public static string GrantsOf(string databaseRoute) => $"/api/access/databases/{IdOf(databaseRoute)}/grants";

    /// <summary>A client signed in as <paramref name="subject"/>, in <paramref name="groups"/> (comma-separated), with <paramref name="roles"/>.</summary>
    public static HttpClient Client(this GrantApiFactory api, string subject, string? groups = null, params string[] roles)
    {
        var client = api.CreateClient(subject, roles);
        if (groups is not null)
        {
            client.DefaultRequestHeaders.Add(TestAuthenticationHandler.GroupsHeader, groups);
        }

        return client;
    }

    public static async Task<HttpResponseMessage> PutAsync(HttpClient client, string route, object body, string? version = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, route) { Content = JsonContent.Create(body) };
        if (version is not null)
        {
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        }

        return await client.SendAsync(request, Cancellation);
    }

    public static async Task<HttpResponseMessage> DeleteAsync(HttpClient client, string route, string? version = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, route);
        if (version is not null)
        {
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        }

        return await client.SendAsync(request, Cancellation);
    }

    public static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
        => await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);

    /// <summary>Submits a request for <paramref name="databaseRoute"/>.</summary>
    public static Task<HttpResponseMessage> SubmitAsync(
        HttpClient client,
        string databaseRoute,
        string profile = "write",
        string duration = "04:00:00",
        string reason = "Investigate INC-4211",
        DateTimeOffset? start = null)
        => client.PostAsJsonAsync(Requests, new { databaseId = IdOf(databaseRoute), profile, duration, reason, start }, Cancellation);

    /// <summary>Submits a request that must succeed, and returns its route.</summary>
    public static async Task<string> SubmitOkAsync(HttpClient client, string databaseRoute, string profile = "write", string duration = "04:00:00", DateTimeOffset? start = null)
    {
        using var response = await SubmitAsync(client, databaseRoute, profile, duration, start: start);
        response.EnsureSuccessStatusCode();
        return response.Headers.Location!.ToString();
    }

    public static Task<HttpResponseMessage> ActAsync(HttpClient client, string requestRoute, string action, object? body = null)
        => client.PostAsJsonAsync($"{requestRoute}/{action}", body ?? new { }, Cancellation);

    public static async Task<JsonElement> ReadAsync(HttpClient client, string route)
        => await client.GetFromJsonAsync<JsonElement>(route, Cancellation);

    public static async Task<SweepResult> SweepAsync(this GrantApiFactory api)
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(new SweepRequests(), Cancellation);
    }

    public static async Task<DispatchResult> DispatchAsync(this GrantApiFactory api)
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(new DispatchNotifications(), Cancellation);
    }

    public static IEnumerable<string?> HistoryKinds(JsonElement request)
        => request.GetProperty("history").EnumerateArray().Select(step => step.GetProperty("kind").GetString());
}
