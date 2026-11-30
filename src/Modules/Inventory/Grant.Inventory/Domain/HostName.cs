using System.Text.RegularExpressions;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.Inventory.Domain;

/// <summary>The DNS name or IP address of a database server.</summary>
[ValueObject<string>(MaxLength = 253, Unicode = false, Description = "DNS name or IP address of the database server.")]
public readonly partial struct HostName
    : IValueObjectNormalizer<string>, IValueObjectPatternValidator, IValueObjectExample<HostName>
{
    /// <summary>Letters, digits, dots, hyphens and colons: a DNS name, an IPv4 or an IPv6 address.</summary>
    [GeneratedRegex("^[a-z0-9]([a-z0-9.:-]*[a-z0-9])?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex Pattern { get; }

    /// <inheritdoc />
    public static HostName Example => Create("sales-db.internal.example");

    /// <inheritdoc />
    public static string NormalizeValue(string value) => value.Trim().ToLowerInvariant();
}
