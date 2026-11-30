using System.Text.Json.Serialization;

namespace Grant.Inventory.Contracts;

/// <summary>
/// The class of an environment. Approval rules and policies key on the kind, never on the
/// environment's free slug, so that "lighter rules outside production" has one meaning.
/// </summary>
public enum EnvironmentKind
{
    /// <summary>Production: real data, the strictest rules.</summary>
    [JsonStringEnumMemberName("production")]
    Production = 1,

    /// <summary>Every other environment: development, test, staging, demonstration.</summary>
    [JsonStringEnumMemberName("non-production")]
    NonProduction = 2,
}
