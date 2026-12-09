using System.Globalization;
using System.Text.RegularExpressions;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.SharedKernel.Concurrency;

/// <summary>
/// The version of a resource that can be changed, as a client reads it (<c>version</c> in a body,
/// <c>ETag</c> on a single read) and sends it back with a change (<c>If-Match</c>), so that a change
/// made from a version someone else has since replaced is refused instead of overwriting theirs.
/// Opaque to clients; Grant writes it as the row's PostgreSQL <c>xmin</c> in decimal, without
/// leading zeros, so that one row version has one spelling.
/// </summary>
[ValueObject<string>(MaxLength = 10, Unicode = false, Description = "Version of the resource as read, opaque: sent back in If-Match with a change.")]
public readonly partial struct ResourceVersion
    : IValueObjectPatternValidator, IValueObjectValidator<string>, IValueObjectExample<ResourceVersion>
{
    /// <summary>Decimal digits, without leading zeros.</summary>
    [GeneratedRegex("^(0|[1-9][0-9]*)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex Pattern { get; }

    /// <inheritdoc />
    public static ResourceVersion Example => Create("1234");

    /// <summary>The row version it stands for.</summary>
    public uint RowVersion => uint.Parse(Value, NumberStyles.None, CultureInfo.InvariantCulture);

    /// <summary>A row version fits PostgreSQL's 32-bit <c>xmin</c>.</summary>
    public static ValidationResult ValidateValue(in string value)
        => uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _)
            ? ValidationResult.Success
            : ValidationResult.OutOfRange($"A version is at most {uint.MaxValue}.");

    /// <summary>The version of a row whose <c>xmin</c> is <paramref name="rowVersion"/>.</summary>
    public static ResourceVersion FromRowVersion(uint rowVersion) => Create(rowVersion.ToString(CultureInfo.InvariantCulture));
}
