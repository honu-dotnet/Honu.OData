using System.Reflection;
using Microsoft.OData.Edm;
using Microsoft.OData.ModelBuilder;

namespace Honu.OData;

/// <summary>
/// Information about one published entity set.
/// </summary>
/// <param name="ClrType">
/// The CLR type of the entity set.
/// </param>
/// <param name="EntitySetName">
/// Entity set name in the EDM model.
/// </param>
/// <param name="KeyProperties">
/// CLR properties forming the key, in key order.
/// </param>
public sealed record ODataEntitySetInfo(Type ClrType, string EntitySetName, IReadOnlyList<PropertyInfo> KeyProperties);

/// <summary>
/// Runtime descriptor of one OData service: EDM model, published entity sets and route prefix.
/// Providers derive from it and register their data access services.
/// </summary>
public abstract class HonuODataService
{
    private IReadOnlyDictionary<Type, ODataEntitySetInfo> _entitySets = new Dictionary<Type, ODataEntitySetInfo>();
    private IReadOnlyDictionary<Type, IEdmStructuredType> _edmTypes = new Dictionary<Type, IEdmStructuredType>();
    private IEdmModel? _model;

    protected HonuODataService(HonuODataServiceOptions options)
    {
        options.Validate();
        Options = options;
    }

    public HonuODataServiceOptions Options { get; }

    public string Name => Options.Name;

    public string RoutePrefix => Options.RoutePrefix;

    public IEdmModel Model => _model ?? throw new InvalidOperationException($"OData service '{Name}' is not initialized.");

    public IReadOnlyCollection<ODataEntitySetInfo> EntitySets => _entitySets.Values.ToArray();

    /// <summary>
    /// Open generic controller type used when <see cref="HonuODataServiceOptions.GenericControllerType"/> is not set.
    /// </summary>
    protected abstract Type DefaultGenericControllerType { get; }

    public ODataEntitySetInfo? FindEntitySet(Type clrType)
        => _entitySets.TryGetValue(clrType, out var entitySet) ? entitySet : null;

    public ODataEntitySetInfo GetEntitySet(Type clrType)
        => FindEntitySet(clrType) ?? throw new InvalidOperationException($"Type {clrType.FullName} is not published by OData service '{Name}'.");

    /// <summary>
    /// EDM type (entity or complex) of a CLR type, or null when it is not part of the model.
    /// </summary>
    public IEdmStructuredType? FindEdmType(Type clrType)
        => _edmTypes.TryGetValue(clrType, out var type) ? type : null;

    /// <summary>
    /// Controller serving the entity set when there is no hand written one.
    /// </summary>
    public virtual Type GetGenericControllerType(ODataEntitySetInfo entitySet)
        => (Options.GenericControllerType ?? DefaultGenericControllerType).MakeGenericType(entitySet.ClrType);

    /// <summary>
    /// Called by the provider once the model is built.
    /// </summary>
    protected void Initialize(IEdmModel model, IEnumerable<ODataEntitySetInfo> entitySets)
    {
        _model = model;
        _entitySets = entitySets.ToDictionary(e => e.ClrType);

        var edmTypes = new Dictionary<Type, IEdmStructuredType>();
        foreach (var schemaType in model.SchemaElements.OfType<IEdmStructuredType>())
        {
            var clrType = model.GetAnnotationValue<ClrTypeAnnotation>((IEdmElement)schemaType)?.ClrType;
            if (clrType != null)
            {
                edmTypes[clrType] = schemaType;
            }
        }

        _edmTypes = edmTypes;
    }

    /// <summary>
    /// Registers provider services (data layers, contexts, units of work) of this OData service.
    /// </summary>
    protected internal abstract void RegisterServices(IServiceCollection services);

    /// <summary>
    /// Whether MVC must not validate the given model (e.g. ORM objects with infrastructure graphs).
    /// </summary>
    protected internal virtual bool SkipValidation(object model) => false;

    /// <summary>
    /// Adds provider services to the OData route container of this service (e.g. deserializers).
    /// Called before <see cref="HonuODataServiceOptions.ConfigureRouteServices"/>, so the application can override them.
    /// </summary>
    /// <summary>
    /// The resource deserializer (request bodies) of this service; providers may return their own subclass.
    /// </summary>
    protected internal virtual Formatter.HonuODataResourceDeserializer CreateResourceDeserializer(
        Microsoft.AspNetCore.OData.Formatter.Deserialization.IODataDeserializerProvider deserializerProvider)
        => new(deserializerProvider);

    protected internal virtual void ConfigureRouteServices(IServiceCollection routeServices)
    {
    }
}
