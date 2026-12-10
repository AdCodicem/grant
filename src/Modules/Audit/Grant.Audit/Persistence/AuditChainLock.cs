namespace Grant.Audit.Persistence;

/// <summary>
/// The PostgreSQL advisory lock that serializes appends and purges, so the chain has one end:
/// a constant shared by the code and the purge function of the migration.
/// </summary>
internal static class AuditChainLock
{
    /// <summary>The lock's key.</summary>
    public const long Key = 0x4752_414E_5441_5544; // "GRANTAUD"
}
