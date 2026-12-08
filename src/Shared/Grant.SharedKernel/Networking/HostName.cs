using System.Text.RegularExpressions;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.SharedKernel.Networking;

/// <summary>The DNS name or IP address of a database server.</summary>
[ValueObject<string>(MaxLength = 253, Unicode = false, Description = "DNS name or IP address of the database server.")]
public readonly partial struct HostName
    : IValueObjectNormalizer<string>, IValueObjectPatternValidator, IValueObjectExample<HostName>
{
    /// <summary>
    /// A DNS name or an IPv4 address (letters, digits, dots and hyphens), or an IPv6 address
    /// (hexadecimal digits, dots and at least two colons, so <c>::1</c> and <c>fd00::</c> too).
    /// </summary>
    [GeneratedRegex("^(?:[a-z0-9]([a-z0-9.-]*[a-z0-9])?|[0-9a-f.]*(?::[0-9a-f.]*){2,})$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex Pattern { get; }

    /// <inheritdoc />
    public static HostName Example => Create("sales-db.internal.example");

    /// <inheritdoc />
    public static string NormalizeValue(string value) => value.Trim().ToLowerInvariant();
}
