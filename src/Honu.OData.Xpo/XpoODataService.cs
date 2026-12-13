using DevExpress.Xpo;
using DevExpress.Xpo.DB;
using DevExpress.Xpo.Metadata;
using DevExpress.Xpo.Helpers;
using Microsoft.AspNetCore.OData.Formatter.Deserialization;

namespace Honu.OData.Xpo;

/// <summary>
/// XPO OData service: EDM model built from an <see cref="XPDictionary"/>. The data layer is registered as keyed
/// singleton <see cref="IDataLayer"/> and the unit of work as keyed scoped <see cref="UnitOfWork"/>, both under
/// <see cref="HonuODataService.Name"/> (<c>[FromKeyedServices("name")] UnitOfWork uow</c>).
/// </summary>
public sealed class XpoODataService : HonuODataService
{
    internal XpoODataService(XpoODataServiceOptions options)
        : base(options)
    {
        XpoOptions = options;

        var dictionary = new ReflectionDictionary();
        dictionary.GetDataStoreSchema(options.EntityTypes.ToArray());
        Dictionary = dictionary;

        _deserializationTypes = new XpoDeserializationTypes(options.EntityTypes);

        var builder = new XpoODataModelBuilder(dictionary, options.EntityTypes, options);
        var model = builder.GetEdmModel();

        Initialize(model, builder.PublishedEntitySets.Select(kv =>
            new ODataEntitySetInfo(kv.Key, kv.Value.Name, new[] { builder.KeyProperties[kv.Key] })));
    }

    private readonly XpoDeserializationTypes _deserializationTypes;

    public XpoODataServiceOptions XpoOptions { get; }

    public XPDictionary Dictionary { get; }

    /// <summary>
    /// Creates or updates the database schema of the published classes (only of this service, not of every XPO class
    /// in the loaded assemblies) and the XPObjectType records.
    /// </summary>
    /// <returns>
    /// True when the database had no tables before, i.e. it was just created.
    /// </returns>
    public bool UpdateSchema(UnitOfWork uow)
    {
        ArgumentNullException.ThrowIfNull(uow);

        bool created = (uow.DataLayer as BaseDataLayer)?.ConnectionProvider is not IDataStoreSchemaExplorer explorer
            || explorer.GetStorageTablesList(false).Length == 0;

        var classes = XpoOptions.EntityTypes.Select(t => Dictionary.GetClassInfo(t)).ToArray();
        uow.UpdateSchema(false, classes);
        uow.CreateObjectTypeRecords(classes);

        return created;
    }

    protected override Type DefaultGenericControllerType => typeof(XpoODataController<>);

    protected override void RegisterServices(IServiceCollection services)
    {
        string name = Name;

        services.AddKeyedSingleton(name, this);
        services.AddKeyedSingleton<IDataLayer>(name, (sp, _) => CreateDataLayer(sp));
        services.AddKeyedScoped<UnitOfWork>(name, (sp, _) => new UnitOfWork(sp.GetRequiredKeyedService<IDataLayer>(name)));
    }

    /// <summary>
    /// MVC validation must not walk XPO object graphs (Session, ClassInfo, lazy collections ...).
    /// </summary>
    protected override bool SkipValidation(object model) => model is IXPSimpleObject;

    /// <summary>
    /// Request bodies of XPO types are read without parameterless constructors (see <see cref="XpoDeserializationTypes"/>).
    /// </summary>
    protected override Formatter.HonuODataResourceDeserializer CreateResourceDeserializer(IODataDeserializerProvider deserializerProvider)
        => new XpoResourceDeserializer(deserializerProvider, _deserializationTypes);

    private IDataLayer CreateDataLayer(IServiceProvider services)
    {
        if (XpoOptions.DataLayerFactory != null)
        {
            return XpoOptions.DataLayerFactory(services, Dictionary);
        }

        IDataStore store = XpoDefault.GetConnectionProvider(XpoOptions.ConnectionString, XpoOptions.AutoCreateOption);
        return new ThreadSafeDataLayer(Dictionary, store);
    }
}
