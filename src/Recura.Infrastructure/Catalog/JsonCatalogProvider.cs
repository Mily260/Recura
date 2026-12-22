using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Recura.Application.Catalog;

namespace Recura.Infrastructure.Catalog;

public sealed partial class JsonCatalogProvider : ICatalogProvider
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly IReadOnlyList<CatalogServiceResponse> _services;

    public JsonCatalogProvider(
        IOptions<CatalogOptions> options,
        IHostEnvironment environment,
        ILogger<JsonCatalogProvider> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(logger);

        string? servicesDirectory = CatalogPathResolver.ResolveServicesDirectory(
            options.Value.Path,
            environment.ContentRootPath,
            AppContext.BaseDirectory);

        _services = LoadServices(servicesDirectory, logger);
    }

    public IReadOnlyList<CatalogServiceResponse> Search(string? query, string? category)
    {
        IEnumerable<CatalogServiceResponse> results = _services;

        if (!string.IsNullOrWhiteSpace(category))
        {
            string trimmedCategory = category.Trim();
            results = results.Where(s =>
                string.Equals(s.Category, trimmedCategory, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            string trimmedQuery = query.Trim();
            results = results.Where(s =>
                s.Name.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase)
                || s.Slug.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase)
                || s.Category.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase)
                || s.Aliases.Any(alias => alias.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase)));
        }

        return results.ToArray();
    }

    private static List<CatalogServiceResponse> LoadServices(string? servicesDirectory, ILogger logger)
    {
        if (servicesDirectory is null || !Directory.Exists(servicesDirectory))
        {
            LogCatalogDirectoryMissing(logger);
            return [];
        }

        List<CatalogServiceResponse> items = [];
        foreach (string filePath in Directory.EnumerateFiles(servicesDirectory, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                string json = File.ReadAllText(filePath);
                CatalogServiceResponse? service = JsonSerializer.Deserialize<CatalogServiceResponse>(json, SerializerOptions);
                if (service is not null && !string.IsNullOrWhiteSpace(service.Slug) && !string.IsNullOrWhiteSpace(service.Name))
                {
                    items.Add(service);
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                LogCatalogFileError(logger, filePath, ex);
            }
        }

        items.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name));
        return items;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Catalog services directory could not be resolved; returning empty catalog.")]
    private static partial void LogCatalogDirectoryMissing(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to load catalog template from {FilePath}.")]
    private static partial void LogCatalogFileError(ILogger logger, string filePath, Exception exception);
}
