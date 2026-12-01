using System.Text.RegularExpressions;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace Grant.SharedKernel.Secrets;

/// <summary>
/// The name of a secret that holds one of Grant's privileged credentials, never the credential
/// itself. A lowercase slug of at most 127 characters, so that the same name is valid as a
/// configuration key, an environment variable, an Azure Key Vault secret and an AWS Secrets
/// Manager secret.
/// </summary>
[ValueObject<string>(MaxLength = 127, Unicode = false, Description = "Name of the secret that holds Grant's credential for the server, never the credential.")]
public readonly partial struct SecretName
    : IValueObjectNormalizer<string>, IValueObjectPatternValidator, IValueObjectExample<SecretName>
{
    /// <inheritdoc />
    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex Pattern { get; }

    /// <inheritdoc />
    public static SecretName Example => Create("sales-production");

    /// <inheritdoc />
    public static string NormalizeValue(string value) => value.Trim().ToLowerInvariant();
}
