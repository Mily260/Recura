namespace Recura.Domain.Users;

public sealed class OidcProvider
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public string Slug { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Issuer { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string? ClientSecretEncrypted { get; set; }
    public string Scopes { get; set; } = "openid profile email";
    public bool IsEnabled { get; set; } = true;
    public bool AutoRegister { get; set; } = true;
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class UserExternalLogin
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public Guid ProviderId { get; init; }
    public string Subject { get; init; } = string.Empty;
    public string? Email { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public User User { get; init; } = null!;
    public OidcProvider Provider { get; init; } = null!;
}
