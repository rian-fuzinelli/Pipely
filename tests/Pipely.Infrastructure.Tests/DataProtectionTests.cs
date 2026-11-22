using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Pipely.Infrastructure.Tests;

public sealed class DataProtectionTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("pipely-keys-").FullName;

    private string KeysPath => Path.Combine(_dir, "keys");

    private IDataProtector Protector(Dictionary<string, string?> settings)
    {
        settings["DataProtection:KeysPath"] = KeysPath;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection().AddLogging().AddPipelyCredentials(configuration).BuildServiceProvider();
        return services.GetRequiredService<IDataProtectionProvider>().CreateProtector("test");
    }

    private string KeyXml() => File.ReadAllText(Directory.EnumerateFiles(KeysPath, "key-*.xml").Single());

    [Fact]
    public void WithACertificate_KeysAreEncryptedAtRest_AndStillUsableAfterRestart()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Pipely keys", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        var pfx = Path.Combine(_dir, "keys.pfx");
        var pfxSecret = Guid.NewGuid().ToString("N");
        File.WriteAllBytes(pfx, certificate.Export(X509ContentType.Pfx, pfxSecret));
        var settings = () => new Dictionary<string, string?> { ["DataProtection:CertificatePath"] = pfx, ["DataProtection:CertificatePassword"] = pfxSecret };

        var secret = Protector(settings()).Protect("smtp-password");
        var restarted = Protector(settings()).Unprotect(secret);

        Assert.Equal("smtp-password", restarted);
        Assert.Contains("encryptedSecret", KeyXml(), StringComparison.Ordinal);
        Assert.DoesNotContain("<masterKey", KeyXml(), StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutACertificate_KeysAreStoredInPlainXml()
    {
        Protector([]).Protect("x");

        Assert.Contains("<masterKey", KeyXml(), StringComparison.Ordinal);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}
