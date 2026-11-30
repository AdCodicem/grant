namespace Grant.Inventory.Contracts;

/// <summary>The database engines Grant can govern.</summary>
public enum DatabaseEngine
{
    /// <summary>PostgreSQL.</summary>
    PostgreSql = 1,

    /// <summary>Microsoft SQL Server and Azure SQL.</summary>
    SqlServer = 2,
}
