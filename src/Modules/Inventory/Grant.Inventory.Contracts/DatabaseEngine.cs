using System.Text.Json.Serialization;

namespace Grant.Inventory.Contracts;

/// <summary>The database engines Grant can govern.</summary>
public enum DatabaseEngine
{
    /// <summary>PostgreSQL.</summary>
    [JsonStringEnumMemberName("postgresql")]
    PostgreSql = 1,

    /// <summary>Microsoft SQL Server and Azure SQL.</summary>
    [JsonStringEnumMemberName("sqlserver")]
    SqlServer = 2,
}
