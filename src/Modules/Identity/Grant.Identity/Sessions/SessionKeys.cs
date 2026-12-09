using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Grant.Identity.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Grant.Identity.Sessions;

/// <summary>
/// The ASP.NET Core Data Protection keys that encrypt the session cookie (and the tokens in it):
/// kept in the <c>identity</c> schema, so that sessions survive a restart and every replica reads
/// the same key ring without a shared volume, and encrypted at rest with an RSA certificate the
/// platform provides (section <c>DataProtection:Certificate</c>), the way Kestrel reads one: a
/// PFX (<c>Path</c>, <c>Password</c>), or PEM files (<c>Path</c> for the certificate,
/// <c>KeyPath</c> for its private key, <c>Password</c> when that key is encrypted).
/// </summary>
internal static class SessionKeys
{
    /// <summary>Fixed, so that every replica and every version of Grant shares one key ring.</summary>
    public const string ApplicationName = "grant";

    public const string PathKey = "DataProtection:Certificate:Path";
    public const string KeyPathKey = "DataProtection:Certificate:KeyPath";
    public const string PasswordKey = "DataProtection:Certificate:Password";

    /// <summary>Registers Data Protection; fails outside Development when no certificate is configured.</summary>
    /// <exception cref="InvalidOperationException">No certificate outside Development, or one that cannot protect keys.</exception>
    public static void AddSessionKeys(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var dataProtection = services.AddDataProtection()
            .SetApplicationName(ApplicationName)
            .PersistKeysToDbContext<IdentityDbContext>();

        if (configuration[PathKey] is { Length: > 0 } path)
        {
            dataProtection.ProtectKeysWithCertificate(LoadCertificate(path, configuration[KeyPathKey], configuration[PasswordKey]));
        }
        else if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                $"Set {PathKey} (and {PasswordKey}, or {KeyPathKey} for PEM files) to the certificate that encrypts the "
                + "Data Protection keys at rest: Grant keeps them in its database and refuses to store them unencrypted "
                + "outside Development.");
        }

        // In Development without a certificate, the keys are stored unencrypted and Data Protection logs a warning.
    }

    /// <summary>Loads a PFX, or PEM files when <paramref name="keyPath"/> is set, and checks it can protect keys.</summary>
    /// <exception cref="InvalidOperationException">The files cannot be read, or the certificate is not RSA with its private key.</exception>
    internal static X509Certificate2 LoadCertificate(string path, string? keyPath, string? password)
    {
        X509Certificate2 certificate;
        try
        {
            certificate = keyPath is { Length: > 0 }
                ? password is { Length: > 0 }
                    ? X509Certificate2.CreateFromEncryptedPemFile(path, password, keyPath)
                    : X509Certificate2.CreateFromPemFile(path, keyPath)
                : X509CertificateLoader.LoadPkcs12FromFile(path, password);
        }
        catch (Exception exception) when (exception is CryptographicException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                $"The certificate that encrypts the Data Protection keys could not be loaded from {PathKey} ('{path}'): {exception.Message}",
                exception);
        }

        using var publicKey = certificate.GetRSAPublicKey();
        if (publicKey is null || !certificate.HasPrivateKey)
        {
            var subject = certificate.Subject;
            certificate.Dispose();
            throw new InvalidOperationException(
                $"The certificate at {PathKey} ('{subject}') must be an RSA certificate with its private key: Data Protection "
                + "encrypts its keys with the public key and needs the private key to read them back.");
        }

        return certificate;
    }
}
