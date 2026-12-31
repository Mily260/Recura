using System.Security.Cryptography;
using System.Text;

namespace Recura.Infrastructure.Auth;

public interface ISecretProtector
{
    string Encrypt(string plaintext);
    string Decrypt(string protectedValue);
}

public sealed class AesGcmSecretProtector : ISecretProtector
{
    private const string Prefix = "v1:";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _key;

    public AesGcmSecretProtector(string masterSecret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(masterSecret);
        _key = HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            Encoding.UTF8.GetBytes(masterSecret),
            outputLength: 32,
            info: Encoding.UTF8.GetBytes("recura-oidc-secret-v1"));
    }

    public string Encrypt(string plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);

        byte[] plainBytes = Encoding.UTF8.GetBytes(plaintext);
        byte[] nonce = RandomNumberGenerator.GetBytes(NonceSize);
        byte[] ciphertext = new byte[plainBytes.Length];
        byte[] tag = new byte[TagSize];

        using AesGcm aes = new(_key, TagSize);
        aes.Encrypt(nonce, plainBytes, ciphertext, tag);

        byte[] combined = new byte[NonceSize + TagSize + ciphertext.Length];
        Buffer.BlockCopy(nonce, 0, combined, 0, NonceSize);
        Buffer.BlockCopy(tag, 0, combined, NonceSize, TagSize);
        Buffer.BlockCopy(ciphertext, 0, combined, NonceSize + TagSize, ciphertext.Length);
        return Prefix + Convert.ToBase64String(combined);
    }

    public string Decrypt(string protectedValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedValue);
        if (!protectedValue.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new CryptographicException("Unsupported secret payload format.");
        }

        byte[] combined;
        try
        {
            combined = Convert.FromBase64String(protectedValue[Prefix.Length..]);
        }
        catch (FormatException ex)
        {
            throw new CryptographicException("Secret payload is not valid base64.", ex);
        }

        if (combined.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("Secret payload is truncated.");
        }

        ReadOnlySpan<byte> span = combined;
        ReadOnlySpan<byte> nonce = span[..NonceSize];
        ReadOnlySpan<byte> tag = span.Slice(NonceSize, TagSize);
        ReadOnlySpan<byte> ciphertext = span[(NonceSize + TagSize)..];
        byte[] plainBytes = new byte[ciphertext.Length];

        using AesGcm aes = new(_key, TagSize);
        aes.Decrypt(nonce, ciphertext, tag, plainBytes);
        return Encoding.UTF8.GetString(plainBytes);
    }
}
