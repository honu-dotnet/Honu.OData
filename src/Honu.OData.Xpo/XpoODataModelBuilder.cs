using System.Collections;
using System.Reflection;
using DevExpress.Data.Filtering;
using DevExpress.Xpo;
using DevExpress.Xpo.Metadata;
using DevExpress.Xpo.Metadata.Helpers;
using Microsoft.OData.Edm;
using Microsoft.OData.ModelBuilder;

namespace Honu.OData.Xpo;

/// <summary>
/// Builds an EDM model from XPO metadata (<see cref="XPDictionary"/>).
/// Only explicitly published classes (and their persistent base classes) become entity types;
/// XPO infrastructure members (Session, ClassInfo, This, GCRecord, OptimisticLockField, ...) are never published.
/// </summary>
public class XpoODataModelBuilder : ODataModelBuilder
{
    private readonly Dictionary<XPClassInfo, EntityTypeConfiguration> _entityTypes = new();
    private readonly Dictionary<Type, EnumTypeConfiguration> _enumTypes = new();
    private readonly Dictionary<Type, EntitySetConfiguration> _entitySets = new();
    private readonly Dictionary<Type, PropertyInfo> _keyProperties = new();
    private IEdmModel? _model;

    public XpoODataModelBuilder(XPDictionary dictionary, IEnumerable<Type> publishedTypes, XpoODataServiceOptions options)
    {
        Dictionary = dictionary;
        Options = options;
        Namespace = options.Namespace;
        ContainerName = options.ContainerName;

        PublishedClasses = ResolvePublishedClasses(publishedTypes);
    }

    public XPDictionary Dictionary { get; }

    public XpoODataServiceOptions Options { get; }

    /// <summary>
    /// Published classes, base classes first.
    /// </summary>
    public IReadOnlyList<XPClassInfo> PublishedClasses { get; }

    /// <summary>
    /// Entity set configuration per published CLR type.
    /// </summary>
    public IReadOnlyDictionary<Type, EntitySetConfiguration> PublishedEntitySets => _entitySets;

    /// <summary>
    /// EDM key property per published CLR type (inherited keys are resolved).
    /// </summary>
    public IReadOnlyDictionary<Type, PropertyInfo> KeyProperties => _keyProperties;

    public override IEdmModel GetEdmModel()
    {
        if (_model != null)
        {
            return _model;
        }

        foreach (var classInfo in PublishedClasses)
        {
            InitializeEntityType(classInfo);
        }

        foreach (var classInfo in PublishedClasses)
        {
            InitializeEntitySet(classInfo);
        }

        foreach (var classInfo in PublishedClasses)
        {
            InitializeNavigationBindings(classInfo);
        }

        Options.ConfigureModel?.Invoke(this);

        _model = base.GetEdmModel();
        return _model;
    }

    #region Published classes and members

    protected virtual IReadOnlyList<XPClassInfo> ResolvePublishedClasses(IEnumerable<Type> publishedTypes)
    {
        var result = new List<XPClassInfo>();

        foreach (var type in publishedTypes)
        {
            for (XPClassInfo? classInfo = Dictionary.GetClassInfo(type); classInfo != null; classInfo = classInfo.BaseClass)
            {
                if (!classInfo.IsPersistent || result.Contains(classInfo))
                {
                    continue;
                }

                // an explicitly requested class must be publishable, base classes are added silently
                if (!IsClassPublishable(classInfo))
                {
                    if (classInfo.ClassType == type)
                    {
                        throw new InvalidOperationException(
                            $"XPO class {type.FullName} can not be published by OData service '{Options.Name}': it has no single public key property or it is excluded by ClassFilter.");
                    }

                    continue;
                }

                result.Add(classInfo);
            }
        }

        // base classes must be configured before derived ones
        return result
            .OrderBy(c => Depth(c))
            .ThenBy(c => c.FullName, StringComparer.Ordinal)
            .ToArray();

        static int Depth(XPClassInfo classInfo)
        {
            int depth = 0;
            for (var c = classInfo.BaseClass; c != null; c = c.BaseClass) { depth++; }
            return depth;
        }
    }

    protected virtual bool IsClassPublishable(XPClassInfo classInfo)
    {
        if (!classInfo.IsPersistent || classInfo.ClassType == null || classInfo.ClassType.IsGenericTypeDefinition)
        {
            return false;
        }

        if (classInfo.KeyProperty == null || classInfo.KeyProperty.SubMembers.Count > 0)
        {
            // no key or compound (struct) key
            return false;
        }

        if (FindKeyProperty(classInfo) == null)
        {
            return false;
        }

        return Options.ClassFilter?.Invoke(classInfo) ?? true;
    }

    /// <summary>
    /// Finds the public CLR property representing the XPO key. When the key is mapped to a field,
    /// a <see cref="PersistentAliasAttribute"/> property pointing to the key is used (DevExpress sample approach).
    /// </summary>
    protected virtual PropertyInfo? FindKeyProperty(XPClassInfo classInfo)
    {
        var keyMember = classInfo.KeyProperty;
        var property = classInfo.ClassType.GetProperty(keyMember.Name, BindingFlags.Public | BindingFlags.Instance);

        if (property != null && property.GetIndexParameters().Length == 0)
        {
            return property;
        }

        foreach (XPMemberInfo member in classInfo.Members)
        {
            if (!member.IsAliased) { continue; }

            var alias = (PersistentAliasAttribute?)member.GetAttributeInfo(typeof(PersistentAliasAttribute));
            if (alias != null
                && CriteriaOperator.Parse(alias.AliasExpression) is OperandProperty operand
                && operand.PropertyName == keyMember.Name)
            {
                return classInfo.ClassType.GetProperty(member.Name, BindingFlags.Public | BindingFlags.Instance);
            }
        }

        return null;
    }

    protected bool IsPublished(XPClassInfo? classInfo) => classInfo != null && PublishedClasses.Contains(classInfo);

    /// <summary>
    /// Members declared on the class itself or on a non-published ancestor
    /// (e.g. <c>Oid</c> of <see cref="XPObject"/> ends up on the first published class).
    /// </summary>
    protected virtual IEnumerable<XPMemberInfo> GetDeclaredMembers(XPClassInfo classInfo)
    {
        foreach (XPMemberInfo member in classInfo.Members)
        {
            var owner = member.Owner;

            if (owner != classInfo && IsPublished(owner) && IsAncestor(owner, classInfo))
            {
                continue; // published by an ancestor entity type
            }

            yield return member;
        }

        static bool IsAncestor(XPClassInfo ancestor, XPClassInfo classInfo)
        {
            for (var c = classInfo.BaseClass; c != null; c = c.BaseClass)
            {
                if (c == ancestor) { return true; }
            }
            return false;
        }
    }

    protected virtual bool IsMemberPublishable(XPMemberInfo member)
    {
        if (!member.IsPublic || member is ServiceField || member.IsStruct)
        {
            return false;
        }

        if (member.IsCollection || member.IsAssociationList || member.IsNonAssociationList)
        {
            if (!IsPublished(member.CollectionElementType)) { return false; }
        }
        else if (member.ReferenceType != null)
        {
            if (!IsPublished(member.ReferenceType)) { return false; }
            if (!member.IsPersistent && !member.IsAliased && !member.IsAssociation) { return false; }
        }
        else
        {
            var type = Nullable.GetUnderlyingType(member.MemberType) ?? member.MemberType;

            bool isSimple = type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal)
                || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(DateOnly) || type == typeof(TimeOnly)
                || type == typeof(TimeSpan) || type == typeof(Guid) || type == typeof(byte[]);

            if (!isSimple) { return false; }

            // persistent columns and persistent aliases (calculated, read only)
            if (!member.IsPersistent && !member.IsAliased && !member.IsKey) { return false; }
        }

        return Options.MemberFilter?.Invoke(member) ?? true;
    }

    #endregion

    #region EDM initialization

    protected virtual EntityTypeConfiguration InitializeEntityType(XPClassInfo classInfo)
    {
        if (_entityTypes.TryGetValue(classInfo, out var existing))
        {
            return existing;
        }

        var entityType = AddEntityType(classInfo.ClassType);
        entityType.Namespace = Namespace;
        _entityTypes[classInfo] = entityType;

        if (classInfo.ClassType.IsAbstract)
        {
            entityType.Abstract();
        }

        var publishedBase = FindPublishedBase(classInfo);
        if (publishedBase != null)
        {
            entityType.DerivesFrom(InitializeEntityType(publishedBase));
            _keyProperties[classInfo.ClassType] = _keyProperties[publishedBase.ClassType];
        }
        else
        {
            var keyProperty = FindKeyProperty(classInfo)!;
            entityType.HasKey(keyProperty);
            _keyProperties[classInfo.ClassType] = keyProperty;
        }

        InitializeProperties(classInfo, entityType);

        return entityType;
    }

    private XPClassInfo? FindPublishedBase(XPClassInfo classInfo)
    {
        for (var c = classInfo.BaseClass; c != null; c = c.BaseClass)
        {
            if (IsPublished(c)) { return c; }
        }
        return null;
    }

    protected virtual void InitializeProperties(XPClassInfo classInfo, EntityTypeConfiguration entityType)
    {
        var keyProperty = _keyProperties[classInfo.ClassType];

        foreach (var member in GetDeclaredMembers(classInfo).OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            if (!IsMemberPublishable(member))
            {
                continue;
            }

            var property = classInfo.ClassType.GetProperty(member.Name, BindingFlags.Public | BindingFlags.Instance);
            if (property == null || property.GetIndexParameters().Length > 0 || property.Name == keyProperty.Name)
            {
                continue;
            }

            if (member.IsCollection || member.IsAssociationList || member.IsNonAssociationList)
            {
                entityType.AddNavigationProperty(property, EdmMultiplicity.Many);
            }
            else if (member.ReferenceType != null)
            {
                entityType.AddNavigationProperty(property, EdmMultiplicity.ZeroOrOne);
            }
            else
            {
                var type = Nullable.GetUnderlyingType(member.MemberType) ?? member.MemberType;

                if (type.IsEnum)
                {
                    InitializeEnum(type);
                    entityType.AddEnumProperty(property);
                }
                else
                {
                    var configuration = entityType.AddProperty(property);

                    // [Nullable(false)] on a reference type (string, byte[]) = required in the EDM, as EF Core does
                    if (!type.IsValueType && member.FindAttributeInfo(typeof(NullableAttribute)) is NullableAttribute { IsNullable: false })
                    {
                        configuration.IsRequired();
                    }
                }
            }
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

    protected virtual void InitializeEntitySet(XPClassInfo classInfo)
    {
        string name = (Options.EntitySetNameResolver ?? (t => t.Name))(classInfo.ClassType);
        var entitySet = AddEntitySet(name, _entityTypes[classInfo]);
        _entitySets[classInfo.ClassType] = entitySet;
    }

    /// <summary>
    /// Binds navigation properties of the entity set's type hierarchy to the entity set of the target type,
    /// so links, $expand and $ref resolve to the right navigation source.
    /// </summary>
    protected virtual void InitializeNavigationBindings(XPClassInfo classInfo)
    {
        var entitySet = _entitySets[classInfo.ClassType];

        for (var type = _entityTypes[classInfo]; type != null; type = type.BaseType)
        {
            foreach (var navigation in type.NavigationProperties)
            {
                var targetType = navigation.RelatedClrType;
                var targetClass = Dictionary.QueryClassInfo(targetType);

                if (targetClass != null && _entitySets.TryGetValue(targetClass.ClassType, out var targetSet))
                {
                    entitySet.AddBinding(navigation, targetSet);
                }
            }
        }
    }

    #endregion
}
