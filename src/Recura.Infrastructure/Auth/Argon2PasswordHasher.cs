using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace Recura.Infrastructure.Auth;

public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string password, string passwordHash);
}

public sealed class Argon2PasswordHasher : IPasswordHasher
{
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const int MemorySizeKb = 19456;
    private const int Iterations = 3;
    private const int DegreeOfParallelism = 1;
    private const int MinMemorySizeKb = 8192;
    private const int MaxMemorySizeKb = 131072;
    private const int MaxIterations = 10;
    private const int MaxParallelism = 16;
    private const string AlgorithmPrefix = "argon2id";
    private const string VersionSegment = "v=19";

    // Cap concurrent Argon2id allocations (~19 MiB each) so bursts cannot OOM the container.
    private static readonly SemaphoreSlim HashConcurrencyGate =
        new(Math.Max(2, Environment.ProcessorCount), Math.Max(2, Environment.ProcessorCount));

    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);

        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] hash = ComputeHash(password, salt, MemorySizeKb, Iterations, DegreeOfParallelism, HashSize);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"${AlgorithmPrefix}${VersionSegment}$m={MemorySizeKb},t={Iterations},p={DegreeOfParallelism}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}");
    }

    public bool Verify(string password, string passwordHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrWhiteSpace(passwordHash))
        {
            return false;
        }

        string[] parts = passwordHash.Split('$');
        if (parts.Length != 6 ||
            !string.IsNullOrEmpty(parts[0]) ||
            !string.Equals(parts[1], AlgorithmPrefix, StringComparison.Ordinal) ||
            !string.Equals(parts[2], VersionSegment, StringComparison.Ordinal))
        {
            return false;
        }

        if (!TryParseParameters(parts[3], out int memorySizeKb, out int iterations, out int parallelism))
        {
            return false;
        }

        byte[] salt;
        byte[] expectedHash;
        try
        {
            salt = Convert.FromBase64String(parts[4]);
            expectedHash = Convert.FromBase64String(parts[5]);
        }
        catch (FormatException)
        {
            return false;
        }

        if (salt.Length is < 8 or > 64 || expectedHash.Length is < 16 or > 128)
        {
            return false;
        }

        byte[] actualHash = ComputeHash(password, salt, memorySizeKb, iterations, parallelism, expectedHash.Length);
        return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
    }

    private static byte[] ComputeHash(
        string password,
        byte[] salt,
        int memorySizeKb,
        int iterations,
        int parallelism,
        int hashSize)
    {
        HashConcurrencyGate.Wait();
        try
        {
            using Argon2id argon2 = new(Encoding.UTF8.GetBytes(password))
            {
                Salt = salt,
                MemorySize = memorySizeKb,
                Iterations = iterations,
                DegreeOfParallelism = parallelism,
            };

            return argon2.GetBytes(hashSize);
        }
        finally
        {
            HashConcurrencyGate.Release();
        }
    }

    private static bool TryParseParameters(
        string segment,
        out int memorySizeKb,
        out int iterations,
        out int parallelism)
    {
        memorySizeKb = 0;
        iterations = 0;
        parallelism = 0;

        string[] parameters = segment.Split(',');
        if (parameters.Length != 3)
        {
            return false;
        }

        return TryParseParam(parameters[0], "m=", out memorySizeKb) &&
               memorySizeKb is >= MinMemorySizeKb and <= MaxMemorySizeKb &&
               TryParseParam(parameters[1], "t=", out iterations) &&
               iterations is >= 1 and <= MaxIterations &&
               TryParseParam(parameters[2], "p=", out parallelism) &&
               parallelism is >= 1 and <= MaxParallelism;
    }

    private static bool TryParseParam(string token, string prefix, out int value)
    {
        value = 0;
        if (!token.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        return int.TryParse(
            token.AsSpan(prefix.Length),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out value);
    }
}
