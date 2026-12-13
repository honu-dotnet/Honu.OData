using Honu.OData.Hosting;
using Honu.OData.Xpo;

// ReSharper disable once CheckNamespace
namespace Microsoft.Extensions.DependencyInjection;

public static class XpoHonuODataBuilderExtensions
{
    /// <summary>
    /// Adds an XPO OData service with its own EDM model, XPO data layer and route prefix.
    /// </summary>
    /// <param name="builder">
    /// The Honu OData builder.
    /// </param>
    /// <param name="name">
    /// Unique service name; default route prefix and EDM namespace; key of the keyed UnitOfWork.
    /// </param>
    /// <param name="configure">
    /// Service configuration.
    /// </param>
    public static HonuODataBuilder AddXpoService(this HonuODataBuilder builder, string name, Action<XpoODataServiceOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        var options = new XpoODataServiceOptions(name);
        configure(options);

        return builder.AddService(new XpoODataService(options));
    }
}
