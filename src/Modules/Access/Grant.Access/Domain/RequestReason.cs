using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.Access.Domain;

/// <summary>Why a requester asks for access: free text, required, trimmed.</summary>
[ValueObject<string>(MaxLength = 1000, Description = "Why the requester asks for access.")]
public readonly partial struct RequestReason : IValueObjectNormalizer<string>, IValueObjectExample<RequestReason>
{
    /// <inheritdoc />
    public static RequestReason Example => Create("Investigate the failed invoices of ticket INC-4211.");

    /// <inheritdoc />
    public static string NormalizeValue(string value) => value.Trim();
}
