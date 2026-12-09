using System.Net.Http.Json;
using System.Text.Json;

namespace Grant.IntegrationTests.Inventory;

/// <summary>The inventory's routes, users and sample payloads, shared by its tests.</summary>
internal static class InventoryApi
{
    public const string Databases = "/api/inventory/databases";
    public const string Environments = "/api/inventory/environments";
    public const string Admin = "alice";
    public const string AdminRole = "grant-inventory-admin";

    /// <summary>A PostgreSQL database in production; <paramref name="change"/> alters the payload.</summary>
    public static Dictionary<string, object?> SalesProduction(Action<Dictionary<string, object?>>? change = null)
        => Payload(
            new()
            {
                ["name"] = "Sales (production)",
                ["engine"] = "postgresql",
                ["environment"] = "production",
                ["hosting"] = "self-managed",
                ["host"] = "sales-db.internal.example",
                ["port"] = 5432,
                ["catalog"] = "sales",
                ["connectionSecret"] = "sales-production",
                ["owners"] = new { users = new[] { "carol" }, groups = new[] { "sales-dba" } },
                ["profiles"] = new[] { "read", "write" },
            },
            change);

    /// <summary>A SQL Server database on Azure, in staging; <paramref name="change"/> alters the payload.</summary>
    public static Dictionary<string, object?> SalesStaging(Action<Dictionary<string, object?>>? change = null)
        => Payload(
            new()
            {
                ["name"] = "Sales (staging)",
                ["engine"] = "sqlserver",
                ["environment"] = "staging",
                ["hosting"] = "azure",
                ["host"] = "sales-db.staging.example",
                ["port"] = 1433,
                ["catalog"] = "sales",
                ["connectionSecret"] = null,
                ["owners"] = new { users = Array.Empty<string>(), groups = Array.Empty<string>() },
                ["profiles"] = new[] { "read" },
            },
            change);

    /// <summary>Registers <paramref name="payload"/> and returns the new database's route.</summary>
    public static async Task<string> RegisterAsync(HttpClient client, Dictionary<string, object?> payload)
    {
        using var response = await client.PostAsJsonAsync(Databases, payload, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return response.Headers.Location!.ToString();
    }

    /// <summary>Defines an environment, or changes its kind from its current version.</summary>
    public static async Task DefineEnvironmentAsync(HttpClient client, string name, string kind)
    {
        using var response = await PutAsync(client, $"{Environments}/{name}", new { kind }, await EnvironmentTagAsync(client, name));
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Retires a database from its current version.</summary>
    public static async Task RetireAsync(HttpClient client, string database)
    {
        using var response = await PostAsync(client, $"{database}/retire", await TagAsync(client, database));
        response.EnsureSuccessStatusCode();
    }

    /// <summary>The entity tag a single read of <paramref name="database"/> answers: its version, quoted.</summary>
    public static async Task<string> TagAsync(HttpClient client, string database)
    {
        using var response = await client.GetAsync(database, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return response.Headers.ETag!.Tag;
    }

    /// <summary>The version of an environment, from the list, as an entity tag; <see langword="null"/> when it is not defined.</summary>
    public static async Task<string?> EnvironmentTagAsync(HttpClient client, string name)
    {
        var environments = await client.GetFromJsonAsync<JsonElement>(Environments, TestContext.Current.CancellationToken);
        return environments.EnumerateArray()
            .Where(environment => environment.GetProperty("name").GetString() == name)
            .Select(environment => $"\"{environment.GetProperty("version").GetString()}\"")
            .FirstOrDefault();
    }

    /// <summary>A <c>PUT</c> of <paramref name="body"/> with <paramref name="ifMatch"/> as sent, or without the header.</summary>
    public static Task<HttpResponseMessage> PutAsync(HttpClient client, string url, object body, string? ifMatch)
        => SendAsync(client, HttpMethod.Put, url, JsonContent.Create(body), ifMatch);

    /// <summary>A <c>POST</c> without a body, with <paramref name="ifMatch"/> as sent, or without the header.</summary>
    public static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, string? ifMatch)
        => SendAsync(client, HttpMethod.Post, url, content: null, ifMatch);

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string url, HttpContent? content, string? ifMatch)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        if (ifMatch is not null)
        {
            // Without validation: the tests also send what a well-behaved client never would.
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static Dictionary<string, object?> Payload(Dictionary<string, object?> payload, Action<Dictionary<string, object?>>? change)
    {
        change?.Invoke(payload);
        return payload;
    }
}
