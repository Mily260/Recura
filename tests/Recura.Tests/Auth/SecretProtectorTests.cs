using System.Security.Cryptography;
using Recura.Infrastructure.Auth;

namespace Recura.Tests.Auth;

public sealed class SecretProtectorTests
{
    [Fact]
    public void RoundTripsSecretWithRandomNoncesAndRejectsTampering()
    {
        AesGcmSecretProtector protector = new("a-very-strong-master-secret-at-least-32-bytes");

        string cipher1 = protector.Encrypt("my-oidc-client-secret");
        string cipher2 = protector.Encrypt("my-oidc-client-secret");

        Assert.NotEqual(cipher1, cipher2);
        Assert.DoesNotContain("my-oidc-client-secret", cipher1, StringComparison.Ordinal);
        Assert.Equal("my-oidc-client-secret", protector.Decrypt(cipher1));
        Assert.Equal("my-oidc-client-secret", protector.Decrypt(cipher2));

        // Different master key fails authentication tag.
        AesGcmSecretProtector other = new("a-different-master-secret-at-least-32-bytes!");
        Assert.ThrowsAny<CryptographicException>(() => other.Decrypt(cipher1));
    }
}
