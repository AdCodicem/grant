using System.Text.Json.Serialization;

namespace Grant.Inventory.Contracts;

/// <summary>
/// Who runs a database's server. A managed service runs the same engine; later milestones read
/// the hosting to choose cloud identity and audit collection.
/// </summary>
public enum DatabaseHosting
{
    /// <summary>A server the organization runs itself, on premises or on virtual machines.</summary>
    [JsonStringEnumMemberName("self-managed")]
    SelfManaged = 1,

    /// <summary>Amazon RDS (Aurora included).</summary>
    [JsonStringEnumMemberName("amazon-rds")]
    AmazonRds = 2,

    /// <summary>Azure SQL Database, Azure SQL Managed Instance or Azure Database for PostgreSQL.</summary>
    [JsonStringEnumMemberName("azure")]
    Azure = 3,

    /// <summary>Google Cloud SQL.</summary>
    [JsonStringEnumMemberName("cloud-sql")]
    CloudSql = 4,
}
