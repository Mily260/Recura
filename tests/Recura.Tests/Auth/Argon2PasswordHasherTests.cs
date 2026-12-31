using Recura.Infrastructure.Auth;

namespace Recura.Tests.Auth;

public sealed class Argon2PasswordHasherTests
{
    private readonly Argon2PasswordHasher _hasher = new();

    [Fact]
    public void HashProducesPhcArgon2idStringWithUniqueSalts()
    {
        string first = _hasher.Hash("StrongPass123!");
        string second = _hasher.Hash("StrongPass123!");

        Assert.StartsWith("$argon2id$v=19$", first, StringComparison.Ordinal);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void VerifyAcceptsCorrectPasswordAndRejectsWrongPassword()
    {
        string hash = _hasher.Hash("StrongPass123!");

        Assert.True(_hasher.Verify("StrongPass123!", hash));
        Assert.False(_hasher.Verify("WrongPass123!", hash));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-phc-hash")]
    [InlineData("$bcrypt$v=19$m=19456,t=3,p=1$AAAA$BBBB")]
    [InlineData("$argon2id$v=19$m=abc,t=3,p=1$AAAA$BBBB")]
    [InlineData("$argon2id$v=19$m=19456,t=3,p=1$!!!$BBBB")]
    [InlineData("$argon2id$v=19$m=524288,t=3,p=1$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("$argon2id$v=19$m=19456,t=99,p=1$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    public void VerifyReturnsFalseForMalformedHash(string malformedHash)
    {
        Assert.False(_hasher.Verify("StrongPass123!", malformedHash));
    }
}
