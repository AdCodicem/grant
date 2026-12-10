using System.Text.Json.Serialization;

namespace Grant.SharedKernel.Auditing;

/// <summary>What kind of action an audit record holds.</summary>
public enum AuditCategory
{
    /// <summary>A change of state.</summary>
    [JsonStringEnumMemberName("change")]
    Change,

    /// <summary>A sign-in, a sign-out, a refused session or call.</summary>
    [JsonStringEnumMemberName("security")]
    Security,

    /// <summary>A use of Grant's privileged credential on a governed server.</summary>
    [JsonStringEnumMemberName("privileged")]
    Privileged,

    /// <summary>A read of the API.</summary>
    [JsonStringEnumMemberName("read")]
    Read,
}

/// <summary>How an action ended.</summary>
public enum AuditOutcome
{
    /// <summary>It did what was asked.</summary>
    [JsonStringEnumMemberName("succeeded")]
    Succeeded,

    /// <summary>It was attempted and failed: a server unreachable, a credential refused.</summary>
    [JsonStringEnumMemberName("failed")]
    Failed,

    /// <summary>Grant refused it: no session, no right, no CSRF header.</summary>
    [JsonStringEnumMemberName("refused")]
    Refused,
}

/// <summary>What an action concerns: a database, an environment, a request, a policy, a person.</summary>
/// <param name="Type">The kind of thing, such as <c>database</c>.</param>
/// <param name="Id">Its identifier or name.</param>
public sealed record AuditTarget(string Type, string Id)
{
    /// <summary>A database, by its identifier.</summary>
    public const string Database = "database";

    /// <summary>An environment, by its name.</summary>
    public const string Environment = "environment";

    /// <summary>An environment kind's policy, by the kind.</summary>
    public const string EnvironmentKind = "environment-kind";

    /// <summary>An access request or grant, by its identifier.</summary>
    public const string Request = "request";

    /// <summary>A person, by their subject.</summary>
    public const string Person = "person";
}
