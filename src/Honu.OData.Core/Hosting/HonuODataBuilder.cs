namespace Honu.OData.Hosting;

/// <summary>
/// Collects OData services in <c>AddHonuOData</c>. Providers add extension methods
/// (<c>AddXpoService</c>, <c>AddEntityFrameworkService</c>) that call <see cref="AddService"/>.
/// </summary>
public sealed class HonuODataBuilder
{
    internal HonuODataBuilder(IServiceCollection services)
    {
        Services = services;
    }

    /// <summary>
    /// Application services.
    /// </summary>
    public IServiceCollection Services { get; }

    internal HonuODataServiceRegistry Registry { get; } = new();

    /// <summary>
    /// Adds an OData service (EDM model + route prefix) built by a provider.
    /// </summary>
    public HonuODataBuilder AddService(HonuODataService service)
    {
        ArgumentNullException.ThrowIfNull(service);

        Registry.Add(service);
        service.RegisterServices(Services);

        return this;
    }
}
