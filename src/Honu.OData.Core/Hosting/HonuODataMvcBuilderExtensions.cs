using Honu.OData;
using Honu.OData.Hosting;
using Honu.OData.Routing;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.OData;

// ReSharper disable once CheckNamespace
namespace Microsoft.Extensions.DependencyInjection;

public static class HonuODataMvcBuilderExtensions
{
    /// <summary>
    /// Registers OData services (any number, any provider), their EDM models, generic controllers and routing.
    /// </summary>
    /// <example>
    /// <code>
    /// builder.Services.AddControllers().AddHonuOData(odata => odata
    ///     .AddXpoService("sales", s => { s.RoutePrefix = "odata/sales"; ... })
    ///     .AddEntityFrameworkService&lt;CrmDbContext&gt;("crm", s => { s.RoutePrefix = "odata/crm"; ... }));
    /// </code>
    /// </example>
    /// <param name="mvc">
    /// MVC builder (<c>AddControllers()</c>).
    /// </param>
    /// <param name="configure">
    /// Service definitions.
    /// </param>
    /// <param name="configureOData">
    /// Additional <see cref="ODataOptions"/> configuration, applied after the defaults
    /// (<c>$select, $filter, $orderby, $expand, $count</c>, no $top limit).
    /// </param>
    public static IMvcBuilder AddHonuOData(
        this IMvcBuilder mvc,
        Action<HonuODataBuilder> configure,
        Action<ODataOptions>? configureOData = null)
    {
        ArgumentNullException.ThrowIfNull(configure);

        var builder = new HonuODataBuilder(mvc.Services);
        configure(builder);

        var registry = builder.Registry;
        mvc.Services.AddSingleton(registry);

        mvc.ConfigureApplicationPartManager(m => m.FeatureProviders.Add(new HonuODataControllerFeatureProvider(registry)));

        mvc.AddOData(options =>
        {
            options.Select().Filter().OrderBy().Expand().Count().SetMaxTop(null);

            foreach (var service in registry.Services)
            {
                options.AddRouteComponents(service.RoutePrefix, service.Model, routeServices =>
                {
                    routeServices.AddSingleton<Microsoft.AspNetCore.OData.Formatter.Deserialization.ODataResourceDeserializer>(sp =>
                        service.CreateResourceDeserializer(sp.GetRequiredService<Microsoft.AspNetCore.OData.Formatter.Deserialization.IODataDeserializerProvider>()));
                    service.ConfigureRouteServices(routeServices);
                    service.Options.ConfigureRouteServices?.Invoke(routeServices);
                });
            }

            options.Conventions.Add(new HonuODataRoutingConvention(registry));

            configureOData?.Invoke(options);
        });

        DecorateObjectModelValidator(mvc.Services, registry);

        return mvc;
    }

    private static void DecorateObjectModelValidator(IServiceCollection services, HonuODataServiceRegistry registry)
    {
        var descriptor = services.LastOrDefault(d => d.ServiceType == typeof(IObjectModelValidator) && !d.IsKeyedService);
        if (descriptor == null)
        {
            return;
        }

        services.Remove(descriptor);
        services.AddSingleton<IObjectModelValidator>(sp =>
        {
            IObjectModelValidator inner = descriptor switch
            {
                { ImplementationInstance: IObjectModelValidator instance } => instance,
                { ImplementationFactory: { } factory } => (IObjectModelValidator)factory(sp),
                { ImplementationType: { } type } => (IObjectModelValidator)ActivatorUtilities.CreateInstance(sp, type),
                _ => throw new InvalidOperationException("Unsupported IObjectModelValidator registration."),
            };

            return new HonuObjectModelValidator(inner, registry);
        });
    }
}
