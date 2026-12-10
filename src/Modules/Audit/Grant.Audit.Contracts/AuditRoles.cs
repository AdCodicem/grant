namespace Grant.Audit.Contracts;

/// <summary>The roles of the identity provider that the Audit module reads.</summary>
public static class AuditRoles
{
    /// <summary>
    /// Auditors: they read every record of the audit trail, check its integrity and export it. The
    /// role grants no write.
    /// </summary>
    public const string Auditor = "grant-auditor";
}
