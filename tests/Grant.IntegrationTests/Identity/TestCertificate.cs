using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Grant.IntegrationTests.Identity;

/// <summary>
/// The certificate the test hosts encrypt their Data Protection keys with, as a platform would
/// mount it: one RSA certificate, written both as a PFX and as PEM files, made once per test run.
/// </summary>
public sealed record TestCertificate(string PfxPath, string Password, string CertificatePemPath, string KeyPemPath)
{
    private static readonly Lazy<TestCertificate> SharedCertificate = new(Create);

    public static TestCertificate Shared => SharedCertificate.Value;

    private static TestCertificate Create()
    {
        var directory = Directory.CreateTempSubdirectory("grant-tests-").FullName;
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Grant Data Protection (tests)", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2036, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

        var pfx = Path.Combine(directory, "data-protection.pfx");
        File.WriteAllBytes(pfx, certificate.Export(X509ContentType.Pkcs12, password));
        var certificatePem = Path.Combine(directory, "data-protection.crt");
        File.WriteAllText(certificatePem, certificate.ExportCertificatePem());
        var keyPem = Path.Combine(directory, "data-protection.key");
        File.WriteAllText(keyPem, rsa.ExportPkcs8PrivateKeyPem());
        return new TestCertificate(pfx, password, certificatePem, keyPem);
    }
}
