namespace Recura.Domain.Subscriptions;

public static class DefaultCategories
{
    private static readonly (string Name, string ColorHex, string Icon)[] Definitions =
    [
        ("Streaming", "#00D2FF", "tv"),
        ("Software & Cloud", "#6366F1", "cloud"),
        ("Gaming", "#A855F7", "gamepad"),
        ("Utilities & Telecom", "#F59E0B", "bolt"),
        ("News & Education", "#10B981", "book"),
        ("Health & Fitness", "#EC4899", "heart"),
        ("Other", "#64748B", "tag"),
    ];

    public static IReadOnlyList<Category> CreateForUser(Guid userId, DateTimeOffset utcNow) =>
        Definitions
            .Select(definition => new Category
            {
                UserId = userId,
                Name = definition.Name,
                ColorHex = definition.ColorHex,
                Icon = definition.Icon,
                UpdatedAt = utcNow,
            })
            .ToArray();
}
