using System.Text.Json.Serialization;

namespace Grant.Inventory.Contracts;

/// <summary>
/// What a request asks for on a database, inside its catalog only. The profiles are ordered:
/// each allows everything the one before it allows, so comparing them compares their rights.
/// </summary>
public enum AccessProfile
{
    /// <summary>Read every table and view.</summary>
    [JsonStringEnumMemberName("read")]
    Read = 1,

    /// <summary><see cref="Read"/>, plus insert, update and delete rows.</summary>
    [JsonStringEnumMemberName("write")]
    Write = 2,

    /// <summary><see cref="Write"/>, plus create, alter and drop objects; no role, login or server setting.</summary>
    [JsonStringEnumMemberName("admin")]
    Admin = 3,
}
