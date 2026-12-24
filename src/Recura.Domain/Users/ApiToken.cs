namespace Recura.Domain.Users;

public enum ApiTokenScope
{
    ReadOnly = 0,
    ReadWrite = 1,
}

public sealed class ApiToken
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public string Name { get; set; } = string.Empty;
    public string TokenPrefix { get; init; } = string.Empty;
    public string TokenHash { get; init; } = string.Empty;
    public ApiTokenScope Scope { get; init; } = ApiTokenScope.ReadOnly;
    public DateTimeOffset? ExpiresAt { get; init; }
    public DateTimeOffset? LastUsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public User User { get; init; } = null!;
}
