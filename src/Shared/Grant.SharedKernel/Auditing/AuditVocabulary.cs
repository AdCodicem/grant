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

/// <summary>Where a call came from.</summary>
/// <param name="ClientAddress">The client's IP address, as the host saw it.</param>
/// <param name="UserAgent">The client's user agent, cut to 500 characters.</param>
/// <param name="TraceId">The call's W3C trace identifier.</param>
public sealed record AuditSource(string? ClientAddress, string? UserAgent, string? TraceId);

/// <summary>Where the current call came from; <see langword="null"/> outside a call.</summary>
public interface IAuditSourceAccessor
{
    /// <summary>The current call's source, if any.</summary>
    AuditSource? Current { get; }
}
