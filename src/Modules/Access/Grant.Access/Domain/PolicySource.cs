using System.Text.Json.Serialization;

namespace Grant.Access.Domain;

/// <summary>Where a database's policy comes from.</summary>
public enum PolicySource
{
    /// <summary>The database follows its environment kind's policy.</summary>
    [JsonStringEnumMemberName("environment-kind")]
    EnvironmentKind = 1,

    /// <summary>The database has its own policy.</summary>
    [JsonStringEnumMemberName("database")]
    Database = 2,
}
