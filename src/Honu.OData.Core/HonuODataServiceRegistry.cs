namespace Honu.OData;

/// <summary>
/// All OData services registered in the application (any provider).
/// </summary>
public sealed class HonuODataServiceRegistry
{
    private readonly List<HonuODataService> _services = new();

    public IReadOnlyList<HonuODataService> Services => _services;

    internal void Add(HonuODataService service)
    {
        if (_services.Any(s => string.Equals(s.Name, service.Name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"OData service '{service.Name}' is already registered.");
        }

        if (_services.Any(s => string.Equals(s.RoutePrefix.Trim('/'), service.RoutePrefix.Trim('/'), StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"OData route prefix '{service.RoutePrefix}' is already used.");
        }

        _services.Add(service);
    }

    public HonuODataService GetByName(string name)
        => _services.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
           ?? throw new KeyNotFoundException($"OData service '{name}' is not registered.");

    public HonuODataService? FindByRoutePrefix(string? prefix)
        => _services.FirstOrDefault(s => string.Equals(s.RoutePrefix.Trim('/'), (prefix ?? string.Empty).Trim('/'), StringComparison.OrdinalIgnoreCase));
}
