namespace Recura.Infrastructure.Catalog;

public static class CatalogPathResolver
{
    public static string? ResolveServicesDirectory(
        string? configuredPath,
        string contentRootPath,
        string baseDirectory)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            string fullPath = Path.GetFullPath(configuredPath, contentRootPath);
            string nestedServices = Path.Combine(fullPath, "services");
            if (Directory.Exists(nestedServices))
            {
                return nestedServices;
            }

            if (Directory.Exists(fullPath))
            {
                return fullPath;
            }
        }

        return WalkUpForSubdirectory(contentRootPath, "catalog", "services")
            ?? WalkUpForSubdirectory(baseDirectory, "catalog", "services");
    }

    public static string? ResolveIconsDirectory(
        string? configuredPath,
        string contentRootPath,
        string baseDirectory)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            string fullPath = Path.GetFullPath(configuredPath, contentRootPath);
            string nestedIcons = Path.Combine(fullPath, "icons");
            if (Directory.Exists(nestedIcons))
            {
                return nestedIcons;
            }

            string? parent = Directory.GetParent(fullPath)?.FullName;
            if (parent is not null)
            {
                string siblingIcons = Path.Combine(parent, "icons");
                if (Directory.Exists(siblingIcons))
                {
                    return siblingIcons;
                }
            }
        }

        return WalkUpForSubdirectory(contentRootPath, "catalog", "icons")
            ?? WalkUpForSubdirectory(baseDirectory, "catalog", "icons");
    }

    private static string? WalkUpForSubdirectory(string startPath, string firstSegment, string secondSegment)
    {
        if (string.IsNullOrWhiteSpace(startPath))
        {
            return null;
        }

        DirectoryInfo? current = new(Path.GetFullPath(startPath));
        while (current is not null)
        {
            string candidate = Path.Combine(current.FullName, firstSegment, secondSegment);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            current = current.Parent;
        }

        return null;
    }
}
