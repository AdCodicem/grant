using System.Net.Http.Json;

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

    public static async Task DefineEnvironmentAsync(HttpClient client, string name, string kind)
    {
        using var response = await client.PutAsJsonAsync($"{Environments}/{name}", new { kind }, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private static Dictionary<string, object?> Payload(Dictionary<string, object?> payload, Action<Dictionary<string, object?>>? change)
    {
        change?.Invoke(payload);
        return payload;
    }
}
