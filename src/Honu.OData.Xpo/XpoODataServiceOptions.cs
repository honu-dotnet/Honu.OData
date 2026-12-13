using System.Reflection;
using DevExpress.Xpo;
using DevExpress.Xpo.DB;
using DevExpress.Xpo.Metadata;

namespace Honu.OData.Xpo;

/// <summary>
/// Configuration of an XPO OData service: published XPO classes and the XPO data layer.
/// The default entity set name is the class name (DevExpress XPO OData sample convention).
/// </summary>
public sealed class XpoODataServiceOptions : HonuODataServiceOptions
{
    private readonly List<Type> _entityTypes = new();

    internal XpoODataServiceOptions(string name)
        : base(name)
    {
    }

    /// <summary>
    /// XPO connection string (with the <c>XpoProvider=...</c> part). Ignored when <see cref="DataLayerFactory"/> is set.
    /// </summary>
    public string? ConnectionString { get; set; }

    /// <summary>
    /// Schema auto-creation mode used with <see cref="ConnectionString"/>.
    /// </summary>
    public AutoCreateOption AutoCreateOption { get; set; } = AutoCreateOption.SchemaAlreadyExists;

    /// <summary>
    /// Custom data layer factory. Receives the root service provider and the service's
    /// <see cref="XPDictionary"/> (already filled with all published classes).
    /// </summary>
    public Func<IServiceProvider, XPDictionary, IDataLayer>? DataLayerFactory { get; set; }

    /// <summary>
    /// Additional filter for published classes. Return false to hide the class.
    /// </summary>
    public Func<XPClassInfo, bool>? ClassFilter { get; set; }

    /// <summary>
    /// Additional filter for published members. Return false to hide the member.
    /// </summary>
    public Func<XPMemberInfo, bool>? MemberFilter { get; set; }

    /// <summary>
    /// Published persistent classes (their persistent base classes are added automatically).
    /// </summary>
    public IReadOnlyList<Type> EntityTypes => _entityTypes;

    public XpoODataServiceOptions AddEntityType<T>() => AddEntityTypes(typeof(T));

    public XpoODataServiceOptions AddEntityTypes(params Type[] types)
    {
        foreach (var type in types)
        {
            if (!typeof(IXPSimpleObject).IsAssignableFrom(type))
            {
                throw new ArgumentException($"Type {type.FullName} is not an XPO persistent class.", nameof(types));
            }

            if (!_entityTypes.Contains(type))
            {
                _entityTypes.Add(type);
            }
        }

        return this;
    }

    /// <summary>
    /// Adds all non-generic XPO classes from the assembly that pass the optional filter.
    /// </summary>
    public XpoODataServiceOptions AddEntityTypesFromAssembly(Assembly assembly, Func<Type, bool>? filter = null)
    {
        var types = assembly.GetExportedTypes()
            .Where(t => t.IsClass && !t.IsGenericTypeDefinition && typeof(IXPSimpleObject).IsAssignableFrom(t))
            .Where(t => t.GetCustomAttribute<NonPersistentAttribute>(inherit: false) == null)
            .Where(t => filter == null || filter(t))
            .ToArray();

        return AddEntityTypes(types);
    }

    /// <summary>
    /// Adds all XPO classes from the namespace of <typeparamref name="TMarker"/>.
    /// </summary>
    public XpoODataServiceOptions AddEntityTypesFromNamespaceOf<TMarker>()
        => AddEntityTypesFromAssembly(typeof(TMarker).Assembly, t => t.Namespace == typeof(TMarker).Namespace);

    /// <summary>
    /// Adds all XPO classes from a namespace (and its sub-namespaces) of the assembly, e.g. a folder with generated code.
    /// </summary>
    public XpoODataServiceOptions AddEntityTypesFromNamespace(Assembly assembly, string @namespace)
        => AddEntityTypesFromAssembly(assembly, t => t.Namespace == @namespace || t.Namespace?.StartsWith(@namespace + ".") == true);

    protected override void Validate()
    {
        base.Validate();

        if (_entityTypes.Count == 0)
        {
            throw new InvalidOperationException($"OData service '{Name}' does not publish any entity type.");
        }

        if (DataLayerFactory == null && string.IsNullOrWhiteSpace(ConnectionString))
        {
            throw new InvalidOperationException($"OData service '{Name}' needs either ConnectionString or DataLayerFactory.");
        }
    }
}
