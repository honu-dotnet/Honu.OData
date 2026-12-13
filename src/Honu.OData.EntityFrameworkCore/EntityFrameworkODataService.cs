using Microsoft.EntityFrameworkCore.Metadata;

namespace Honu.OData.EntityFrameworkCore;

/// <summary>
/// Entity Framework Core OData service: EDM model built from the <c>DbContext</c> model.
/// Controllers resolve the context from DI (<see cref="ContextType"/>, scoped).
/// </summary>
public sealed class EntityFrameworkODataService : HonuODataService
{
    private readonly Action<IServiceCollection>? _registerContext;

    internal EntityFrameworkODataService(EntityFrameworkODataServiceOptions options, IModel efModel, Action<IServiceCollection>? registerContext)
        : base(options)
    {
        EntityFrameworkOptions = options;
        EfModel = efModel;
        _registerContext = registerContext;

        var builder = new EntityFrameworkODataModelBuilder(efModel, options);
        var model = builder.GetEdmModel();

        Initialize(model, builder.PublishedEntitySets.Select(kv =>
            new ODataEntitySetInfo(kv.Key, kv.Value.Name, builder.KeyProperties[kv.Key])));
    }

    public EntityFrameworkODataServiceOptions EntityFrameworkOptions { get; }

    public Type ContextType => EntityFrameworkOptions.ContextType;

    /// <summary>
    /// EF Core model the EDM model was built from.
    /// </summary>
    public IModel EfModel { get; }

    protected override Type DefaultGenericControllerType => typeof(EntityFrameworkODataController<>);

    protected override void RegisterServices(IServiceCollection services)
    {
        services.AddKeyedSingleton(Name, this);
        _registerContext?.Invoke(services);
    }
}
