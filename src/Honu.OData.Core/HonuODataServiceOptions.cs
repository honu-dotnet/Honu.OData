using Microsoft.OData.ModelBuilder;

namespace Honu.OData;

/// <summary>
/// Provider independent configuration of one OData service: one EDM model, one route prefix.
/// Providers (XPO, Entity Framework Core) derive their own options from it.
/// </summary>
public abstract class HonuODataServiceOptions
{
    protected HonuODataServiceOptions(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Name = name;
        RoutePrefix = name;
        Namespace = name;
    }

    /// <summary>
    /// Unique service name. Default route prefix and EDM namespace.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// OData route prefix, e.g. <c>odata</c> or <c>odata/sales</c>. Defaults to <see cref="Name"/>.
    /// </summary>
    public string RoutePrefix { get; set; }

    /// <summary>
    /// EDM namespace of the published types. Defaults to <see cref="Name"/>.
    /// </summary>
    public string Namespace { get; set; }

    /// <summary>
    /// EDM entity container name.
    /// </summary>
    public string ContainerName { get; set; } = "Container";

    /// <summary>
    /// Entity set name for a published CLR type. When null the provider default is used
    /// (XPO: class name, Entity Framework Core: DbSet property name, else class name).
    /// </summary>
    public Func<Type, string>? EntitySetNameResolver { get; set; }

    /// <summary>
    /// Hook to extend the EDM model (bound/unbound actions and functions, complex types, ...)
    /// after all entity types were added.
    /// </summary>
    public Action<ODataModelBuilder>? ConfigureModel { get; set; }

    /// <summary>
    /// Additional services for this route component (custom serializers, URI resolvers, ...).
    /// </summary>
    public Action<IServiceCollection>? ConfigureRouteServices { get; set; }

    /// <summary>
    /// Open generic controller type (one parameter: the entity type) used for entity sets without a hand written
    /// controller. When null the provider default is used. Must derive from the provider's controller.
    /// </summary>
    public Type? GenericControllerType { get; set; }

    /// <summary>
    /// Validates provider independent settings.
    /// </summary>
    protected internal virtual void Validate()
    {
        if (GenericControllerType != null
            && (!GenericControllerType.IsGenericTypeDefinition || GenericControllerType.GetGenericArguments().Length != 1))
        {
            throw new InvalidOperationException(
                $"GenericControllerType of OData service '{Name}' must be an open generic type with one parameter (TEntity).");
        }
    }
}
