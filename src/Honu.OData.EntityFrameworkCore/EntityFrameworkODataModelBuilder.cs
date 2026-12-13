using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.OData.Edm;
using Microsoft.OData.ModelBuilder;

namespace Honu.OData.EntityFrameworkCore;

/// <summary>
/// Builds an EDM model from Entity Framework Core metadata (<see cref="IModel"/>).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Entity types with a primary key whose properties all have CLR properties (shadow keys are not supported).</item>
/// <item>Keyless, shared-type (property bag) and owned entity types are not entity types.</item>
/// <item>Owned types and complex properties become EDM complex types (single or collection).</item>
/// <item>Shadow and indexer properties are not published. Navigations and skip navigations (many-to-many) are.</item>
/// <item>Inheritance (TPH, TPT, TPC) is mapped to EDM type inheritance.</item>
/// </list>
/// </remarks>
public class EntityFrameworkODataModelBuilder : ODataModelBuilder
{
    private readonly Dictionary<IReadOnlyEntityType, EntityTypeConfiguration> _entityTypes = new();
    private readonly Dictionary<Type, ComplexTypeConfiguration> _complexTypes = new();
    private readonly Dictionary<Type, EnumTypeConfiguration> _enumTypes = new();
    private readonly Dictionary<Type, EntitySetConfiguration> _entitySets = new();
    private readonly Dictionary<Type, PropertyInfo[]> _keyProperties = new();
    private readonly Dictionary<Type, string> _dbSetNames;
    private IEdmModel? _model;

    public EntityFrameworkODataModelBuilder(IModel efModel, EntityFrameworkODataServiceOptions options)
    {
        EfModel = efModel;
        Options = options;
        Namespace = options.Namespace;
        ContainerName = options.ContainerName;

        _dbSetNames = options.ContextType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>))
            .GroupBy(p => p.PropertyType.GetGenericArguments()[0])
            .ToDictionary(g => g.Key, g => g.First().Name);

        PublishedEntityTypes = efModel.GetEntityTypes()
            .Where(IsEntityTypePublishable)
            .OrderBy(Depth)
            .ThenBy(e => e.Name, StringComparer.Ordinal)
            .ToArray();
    }

    public IModel EfModel { get; }

    public EntityFrameworkODataServiceOptions Options { get; }

    /// <summary>
    /// Published entity types, base types first.
    /// </summary>
    public IReadOnlyList<IEntityType> PublishedEntityTypes { get; }

    public IReadOnlyDictionary<Type, EntitySetConfiguration> PublishedEntitySets => _entitySets;

    public IReadOnlyDictionary<Type, PropertyInfo[]> KeyProperties => _keyProperties;

    public override IEdmModel GetEdmModel()
    {
        if (_model != null)
        {
            return _model;
        }

        foreach (var entityType in PublishedEntityTypes)
        {
            InitializeEntityType(entityType);
        }

        foreach (var entityType in PublishedEntityTypes)
        {
            string name = Options.EntitySetNameResolver?.Invoke(entityType.ClrType)
                ?? (_dbSetNames.TryGetValue(entityType.ClrType, out var dbSetName) ? dbSetName : entityType.ClrType.Name);

            _entitySets[entityType.ClrType] = AddEntitySet(name, _entityTypes[entityType]);
        }

        foreach (var entityType in PublishedEntityTypes)
        {
            InitializeNavigationBindings(entityType);
        }

        Options.ConfigureModel?.Invoke(this);

        _model = base.GetEdmModel();
        return _model;
    }

    #region Filters

    protected virtual bool IsEntityTypePublishable(IEntityType entityType)
    {
        if (entityType.IsOwned() || entityType.HasSharedClrType || entityType.IsPropertyBag || entityType.ClrType.IsGenericTypeDefinition)
        {
            return false;
        }

        var key = entityType.FindPrimaryKey();
        if (key == null || key.Properties.Any(p => p.PropertyInfo == null))
        {
            return false;
        }

        return Options.EntityTypeFilter?.Invoke(entityType) ?? true;
    }

    protected bool IsPublished(IReadOnlyEntityType? entityType)
        => entityType != null && PublishedEntityTypes.Contains(entityType);

    protected virtual bool IsMemberPublishable(IReadOnlyPropertyBase member)
    {
        if (member.PropertyInfo == null || member.IsShadowProperty() || member.IsIndexerProperty())
        {
            return false;
        }

        return Options.PropertyFilter?.Invoke(member) ?? true;
    }

    private static int Depth(IReadOnlyEntityType entityType)
    {
        int depth = 0;
        for (var t = entityType.BaseType; t != null; t = t.BaseType) { depth++; }
        return depth;
    }

    #endregion

    #region EDM initialization

    protected virtual EntityTypeConfiguration InitializeEntityType(IEntityType entityType)
    {
        if (_entityTypes.TryGetValue(entityType, out var existing))
        {
            return existing;
        }

        var configuration = AddEntityType(entityType.ClrType);
        configuration.Namespace = Namespace;
        _entityTypes[entityType] = configuration;

        if (entityType.IsAbstract())
        {
            configuration.Abstract();
        }

        var publishedBase = FindPublishedBase(entityType);
        var keyProperties = entityType.FindPrimaryKey()!.Properties.Select(p => Declared(p.PropertyInfo!)).ToArray();
        _keyProperties[entityType.ClrType] = keyProperties;

        if (publishedBase != null)
        {
            configuration.DerivesFrom(InitializeEntityType(publishedBase));
        }
        else
        {
            foreach (var keyProperty in keyProperties)
            {
                configuration.HasKey(keyProperty);
            }
        }

        // members declared on this type or on non-published ancestors
        bool IsOwnMember(IReadOnlyPropertyBase member)
            => member.DeclaringType == entityType
               || (publishedBase == null || !IsAncestorOrSelf(publishedBase, member.DeclaringType));

        foreach (var property in entityType.GetProperties().Where(IsOwnMember))
        {
            if (!property.IsPrimaryKey() || publishedBase == null)
            {
                AddStructuralProperty(configuration, property, isKey: property.IsPrimaryKey());
            }
        }

        foreach (var complex in entityType.GetComplexProperties().Where(IsOwnMember))
        {
            AddComplexProperty(configuration, complex.PropertyInfo, complex.ComplexType.ClrType, complex.IsCollection,
                complex.ComplexType.GetProperties(), complex.ComplexType.GetComplexProperties(), Array.Empty<INavigation>(), complex);
        }

        foreach (var navigation in entityType.GetNavigations().Where(IsOwnMember))
        {
            if (!IsMemberPublishable(navigation))
            {
                continue;
            }

            if (navigation.TargetEntityType.IsOwned())
            {
                var owned = navigation.TargetEntityType;
                AddComplexProperty(configuration, navigation.PropertyInfo, owned.ClrType, navigation.IsCollection,
                    owned.GetProperties(), owned.GetComplexProperties(), owned.GetNavigations(), navigation);
            }
            else if (IsPublished(navigation.TargetEntityType))
            {
                configuration.AddNavigationProperty(Declared(navigation.PropertyInfo!), navigation.IsCollection ? EdmMultiplicity.Many : EdmMultiplicity.ZeroOrOne);
            }
        }

        foreach (var skipNavigation in entityType.GetSkipNavigations().Where(IsOwnMember))
        {
            if (IsMemberPublishable(skipNavigation) && IsPublished(skipNavigation.TargetEntityType))
            {
                configuration.AddNavigationProperty(Declared(skipNavigation.PropertyInfo!), EdmMultiplicity.Many);
            }
        }

        return configuration;
    }

    private IEntityType? FindPublishedBase(IEntityType entityType)
    {
        for (var t = entityType.BaseType; t != null; t = t.BaseType)
        {
            if (IsPublished(t)) { return t; }
        }
        return null;
    }

    private static bool IsAncestorOrSelf(IReadOnlyTypeBase ancestor, IReadOnlyTypeBase type)
    {
        for (var t = type as IReadOnlyEntityType; t != null; t = t.BaseType)
        {
            if (t == ancestor) { return true; }
        }
        return false;
    }

    private void AddStructuralProperty(StructuralTypeConfiguration configuration, IReadOnlyProperty property, bool isKey = false)
    {
        if (!isKey && !IsMemberPublishable(property))
        {
            return;
        }

        if (property.PropertyInfo == null)
        {
            return;
        }

        var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        StructuralPropertyConfiguration added;

        if (type.IsEnum)
        {
            InitializeEnum(type);
            added = configuration.AddEnumProperty(Declared(property.PropertyInfo));
        }
        else
        {
            added = configuration.AddProperty(Declared(property.PropertyInfo));
        }

        added.NullableProperty = property.IsNullable && !isKey;
    }

    private void AddComplexProperty(
        StructuralTypeConfiguration owner,
        PropertyInfo? propertyInfo,
        Type clrType,
        bool isCollection,
        IEnumerable<IReadOnlyProperty> properties,
        IEnumerable<IReadOnlyComplexProperty> complexProperties,
        IEnumerable<IReadOnlyNavigation> ownedNavigations,
        IReadOnlyPropertyBase member)
    {
        if (propertyInfo == null || !IsMemberPublishable(member))
        {
            return;
        }

        propertyInfo = Declared(propertyInfo);

        if (!_complexTypes.TryGetValue(clrType, out var complexType))
        {
            complexType = AddComplexType(clrType);
            complexType.Namespace = Namespace;
            _complexTypes[clrType] = complexType;

            foreach (var property in properties)
            {
                // keys of owned types are usually shadow properties and are skipped by IsMemberPublishable
                AddStructuralProperty(complexType, property);
            }

            foreach (var complex in complexProperties)
            {
                AddComplexProperty(complexType, complex.PropertyInfo, complex.ComplexType.ClrType, complex.IsCollection,
                    complex.ComplexType.GetProperties(), complex.ComplexType.GetComplexProperties(), Array.Empty<IReadOnlyNavigation>(), complex);
            }

            foreach (var navigation in ownedNavigations.Where(n => n.TargetEntityType.IsOwned()))
            {
                var owned = navigation.TargetEntityType;
                AddComplexProperty(complexType, navigation.PropertyInfo, owned.ClrType, navigation.IsCollection,
                    owned.GetProperties(), owned.GetComplexProperties(), owned.GetNavigations(), navigation);
            }
        }

        if (isCollection)
        {
            owner.AddCollectionProperty(propertyInfo);
        }
        else
        {
            owner.AddComplexProperty(propertyInfo);
        }
    }

    protected virtual EnumTypeConfiguration InitializeEnum(Type enumType)
    {
        if (_enumTypes.TryGetValue(enumType, out var existing))
        {
            return existing;
        }

        var configuration = AddEnumType(enumType);
        configuration.Namespace = Namespace;

        foreach (var value in Enum.GetValues(enumType))
        {
            configuration.AddMember((Enum)value);
        }

        _enumTypes[enumType] = configuration;
        return configuration;
    }

    /// <summary>
    /// Binds navigation properties of the entity set's type hierarchy to the entity set of the target type.
    /// </summary>
    protected virtual void InitializeNavigationBindings(IEntityType entityType)
    {
        var entitySet = _entitySets[entityType.ClrType];

        for (var type = _entityTypes[entityType]; type != null; type = type.BaseType)
        {
            foreach (var navigation in type.NavigationProperties)
            {
                var target = EfModel.FindEntityType(navigation.RelatedClrType);

                // the target type itself or its nearest published base type
                for (var t = target; t != null; t = t.BaseType)
                {
                    if (_entitySets.TryGetValue(t.ClrType, out var targetSet))
                    {
                        entitySet.AddBinding(navigation, targetSet);
                        break;
                    }
                }
            }
        }
    }


    /// <summary>
    /// EF may return a property of a base type reflected from a derived type (TPH); the ODataModelBuilder
    /// requires the reflected type to be the configured type or its base.
    /// </summary>
    private static PropertyInfo Declared(PropertyInfo property)
        => property.ReflectedType == property.DeclaringType
            ? property
            : property.DeclaringType!.GetProperty(property.Name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly) ?? property;

    #endregion
}
