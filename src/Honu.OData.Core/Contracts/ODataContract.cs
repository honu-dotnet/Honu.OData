using System.Collections;
using System.Reflection;
using System.Text;
using System.Xml;
using Microsoft.OData.Edm;
using Microsoft.OData.Edm.Csdl;
using Microsoft.OData.Edm.Validation;

namespace Honu.OData.Contracts;

public enum ODataContractSeverity
{
    /// <summary>
    /// The client may lose data or behave unexpectedly, but deserialization works.
    /// </summary>
    Warning,

    /// <summary>
    /// The client can not read (or does not get) data the way it expects.
    /// </summary>
    Error,
}

/// <summary>
/// One difference between an EDM model and the client types.
/// </summary>
public sealed record ODataContractDifference(ODataContractSeverity Severity, string TypeName, string? MemberName, string Message)
{
    public override string ToString()
        => $"{Severity}: {TypeName}{(MemberName != null ? "." + MemberName : "")}: {Message}";
}

/// <summary>
/// Thrown by <see cref="ODataContract.AssertCompatible(IEdmModel, IEnumerable{Type}, ODataContractOptions?)"/>.
/// </summary>
public sealed class ODataContractException : Exception
{
    public ODataContractException(IReadOnlyList<ODataContractDifference> differences)
        : base(BuildMessage(differences))
    {
        Differences = differences;
    }

    public IReadOnlyList<ODataContractDifference> Differences { get; }

    private static string BuildMessage(IReadOnlyList<ODataContractDifference> differences)
    {
        var sb = new StringBuilder("The client types are not compatible with the OData model:");
        foreach (var difference in differences)
        {
            sb.AppendLine().Append("  ").Append(difference);
        }
        return sb.ToString();
    }
}

public sealed class ODataContractOptions
{
    /// <summary>
    /// EDM type name for a client type. Default: the CLR class name (namespaces are ignored).
    /// </summary>
    public Func<Type, string> TypeNameResolver { get; set; } = type => type.Name;

    /// <summary>
    /// EDM property name for a client property. Default: the CLR property name.
    /// </summary>
    public Func<PropertyInfo, string> PropertyNameResolver { get; set; } = property => property.Name;

    /// <summary>
    /// Client properties to ignore (e.g. client-only computed or UI state properties).
    /// </summary>
    public Func<PropertyInfo, bool>? IgnoreProperty { get; set; }

    /// <summary>
    /// Report EDM types (entity, complex, enum) without a client type. Default: false, a client may use a subset.
    /// </summary>
    public bool RequireAllModelTypes { get; set; }

    /// <summary>
    /// Make <see cref="ODataContract.AssertCompatible(IEdmModel, IEnumerable{Type}, ODataContractOptions?)"/> fail on warnings too.
    /// </summary>
    public bool TreatWarningsAsErrors { get; set; }
}

/// <summary>
/// Checks that client types (e.g. POCOs of a mobile application generated from the same model) can read and write
/// the data of an OData service: type and property names, property types, nullability, enum members, inheritance
/// and navigations. Types are matched by name, namespaces are ignored.
/// </summary>
/// <example>
/// <code>
/// // server side test: the service model of the running application
/// var model = app.Services.GetRequiredService&lt;HonuODataServiceRegistry&gt;().GetByName("sales").Model;
/// ODataContract.AssertCompatible(model, ODataContract.TypesInNamespaceOf&lt;Mobile.Customer&gt;());
///
/// // client side test: $metadata of a deployed service
/// var model = ODataContract.ParseMetadata(await http.GetStringAsync("https://host/odata/sales/$metadata"));
/// </code>
/// </example>
public static class ODataContract
{
    /// <summary>
    /// Finds all differences.
    /// </summary>
    public static IReadOnlyList<ODataContractDifference> Compare(IEdmModel model, IEnumerable<Type> clientTypes, ODataContractOptions? options = null)
        => new Comparer(model, clientTypes, options ?? new ODataContractOptions()).Run();

    /// <summary>
    /// Throws <see cref="ODataContractException"/> when there are errors (or warnings with <see cref="ODataContractOptions.TreatWarningsAsErrors"/>).
    /// </summary>
    public static void AssertCompatible(IEdmModel model, IEnumerable<Type> clientTypes, ODataContractOptions? options = null)
    {
        options ??= new ODataContractOptions();
        var failures = Compare(model, clientTypes, options)
            .Where(d => d.Severity == ODataContractSeverity.Error || options.TreatWarningsAsErrors)
            .ToArray();

        if (failures.Length > 0)
        {
            throw new ODataContractException(failures);
        }
    }

    /// <summary>
    /// Compares two service models (e.g. the same model served by XPO and by Entity Framework Core):
    /// entity sets, types, properties with their types and nullability, keys, navigations, enum members and operations.
    /// Every difference is an error: a client written against one model may fail on the other.
    /// </summary>
    public static IReadOnlyList<ODataContractDifference> CompareModels(IEdmModel expected, IEdmModel actual)
        => ModelComparer.Compare(expected, actual);

    /// <summary>
    /// Throws <see cref="ODataContractException"/> when the models differ.
    /// </summary>
    public static void AssertSameModel(IEdmModel expected, IEdmModel actual)
    {
        var differences = CompareModels(expected, actual);
        if (differences.Count > 0)
        {
            throw new ODataContractException(differences);
        }
    }

    /// <summary>
    /// Parses a CSDL document (<c>$metadata</c>).
    /// </summary>
    public static IEdmModel ParseMetadata(string csdl)
    {
        using var reader = XmlReader.Create(new StringReader(csdl));
        if (!CsdlReader.TryParse(reader, out IEdmModel model, out IEnumerable<EdmError> errors))
        {
            throw new InvalidOperationException("Invalid $metadata: " + string.Join("; ", errors));
        }
        return model;
    }

    /// <summary>
    /// Public classes and enums declared in the namespace of <typeparamref name="TMarker"/>.
    /// </summary>
    public static IReadOnlyList<Type> TypesInNamespaceOf<TMarker>()
        => typeof(TMarker).Assembly.GetExportedTypes()
            .Where(t => t.Namespace == typeof(TMarker).Namespace && (t.IsEnum || (t.IsClass && !t.IsGenericTypeDefinition)))
            .ToArray();

    private sealed class Comparer
    {
        private readonly IEdmModel _model;
        private readonly Type[] _clientTypes;
        private readonly ODataContractOptions _options;
        private readonly Dictionary<string, IEdmSchemaType> _edmTypes;
        private readonly List<ODataContractDifference> _differences = new();
        private readonly NullabilityInfoContext _nullability = new();

        public Comparer(IEdmModel model, IEnumerable<Type> clientTypes, ODataContractOptions options)
        {
            _model = model;
            _clientTypes = clientTypes.Distinct().ToArray();
            _options = options;
            _edmTypes = model.SchemaElements
                .OfType<IEdmSchemaType>()
                .Where(t => t is IEdmStructuredType or IEdmEnumType)
                .GroupBy(t => t.Name)
                .ToDictionary(g => g.Key, g => g.First());
        }

        public IReadOnlyList<ODataContractDifference> Run()
        {
            var matched = new HashSet<string>();

            foreach (var clientType in _clientTypes)
            {
                string name = _options.TypeNameResolver(clientType);

                if (!_edmTypes.TryGetValue(name, out var edmType))
                {
                    Error(name, null, $"Client type {clientType.FullName} has no counterpart in the model.");
                    continue;
                }

                matched.Add(name);

                switch (edmType)
                {
                    case IEdmEnumType edmEnum:
                        CompareEnum(name, clientType, edmEnum);
                        break;
                    case IEdmStructuredType structured:
                        CompareStructured(name, clientType, structured);
                        break;
                }
            }

            if (_options.RequireAllModelTypes)
            {
                foreach (var edmType in _edmTypes.Values.Where(t => !matched.Contains(t.Name)))
                {
                    Error(edmType.Name, null, $"Model type {edmType.FullName()} has no client type.");
                }
            }

            return _differences;
        }

        private void CompareEnum(string name, Type clientType, IEdmEnumType edmEnum)
        {
            if (!clientType.IsEnum)
            {
                Error(name, null, $"Model type is an enum, client type {clientType.Name} is not.");
                return;
            }

            var clientMembers = Enum.GetNames(clientType).ToHashSet();
            var edmMembers = edmEnum.Members.Select(m => m.Name).ToHashSet();

            foreach (var missing in edmMembers.Except(clientMembers))
            {
                Error(name, missing, "Enum member is missing in the client; the server may send it.");
            }

            foreach (var extra in clientMembers.Except(edmMembers))
            {
                Warning(name, extra, "Enum member is unknown to the server.");
            }
        }

        private void CompareStructured(string name, Type clientType, IEdmStructuredType edmType)
        {
            if (!clientType.IsClass)
            {
                Error(name, null, $"Model type is a structured type, client type {clientType.Name} is not a class.");
                return;
            }

            CompareBaseType(name, clientType, edmType);

            var clientProperties = clientType
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.GetIndexParameters().Length == 0)
                .Where(p => _options.IgnoreProperty?.Invoke(p) != true)
                .ToDictionary(p => _options.PropertyNameResolver(p));

            foreach (var (propertyName, clientProperty) in clientProperties)
            {
                var edmProperty = edmType.FindProperty(propertyName);
                if (edmProperty == null)
                {
                    Error(name, propertyName, "Client property is not published by the server.");
                    continue;
                }

                if (!clientProperty.CanWrite)
                {
                    Warning(name, propertyName, "Client property is read only and can not be deserialized.");
                }

                CompareProperty(name, clientProperty, edmProperty);
            }

            foreach (var edmProperty in edmType.DeclaredProperties.Concat(BaseProperties(edmType)))
            {
                if (!clientProperties.ContainsKey(edmProperty.Name))
                {
                    var isKey = edmType is IEdmEntityType entityType && entityType.Key().Any(k => k.Name == edmProperty.Name);
                    if (isKey)
                    {
                        Error(name, edmProperty.Name, "Key property is missing in the client.");
                    }
                    else
                    {
                        Warning(name, edmProperty.Name, "Server property is missing in the client (its value is lost on read).");
                    }
                }
            }
        }

        private static IEnumerable<IEdmProperty> BaseProperties(IEdmStructuredType edmType)
        {
            for (var t = edmType.BaseType; t != null; t = t.BaseType)
            {
                foreach (var property in t.DeclaredProperties)
                {
                    yield return property;
                }
            }
        }

        private void CompareBaseType(string name, Type clientType, IEdmStructuredType edmType)
        {
            var edmBase = (edmType.BaseType as IEdmSchemaType)?.Name;
            var clientBase = clientType.BaseType;
            string? clientBaseName = clientBase != null && clientBase != typeof(object) && _clientTypes.Contains(clientBase)
                ? _options.TypeNameResolver(clientBase)
                : null;

            if (edmBase != clientBaseName)
            {
                Error(name, null, $"Base type differs: model '{edmBase ?? "(none)"}', client '{clientBaseName ?? "(none)"}'. Polymorphic results (@odata.type) would not deserialize.");
            }

            if (edmType.IsAbstract && !clientType.IsAbstract)
            {
                Warning(name, null, "Model type is abstract, the client type is not.");
            }
        }

        private void CompareProperty(string typeName, PropertyInfo clientProperty, IEdmProperty edmProperty)
        {
            var edmTypeReference = edmProperty.Type;
            var clientType = clientProperty.PropertyType;
            string member = edmProperty.Name;

            if (edmTypeReference.IsCollection())
            {
                var elementType = ElementType(clientType);
                if (elementType == null)
                {
                    Error(typeName, member, $"Model property is a collection, client type {Describe(clientType)} is not.");
                    return;
                }

                CompareSingle(typeName, member, elementType, edmTypeReference.AsCollection().ElementType(), checkNullability: false, clientProperty);
                return;
            }

            if (ElementType(clientType) != null && clientType != typeof(string) && clientType != typeof(byte[]))
            {
                Error(typeName, member, $"Client property is a collection, model type {edmTypeReference.FullName()} is not.");
                return;
            }

            CompareSingle(typeName, member, clientType, edmTypeReference, checkNullability: true, clientProperty);
        }

        private void CompareSingle(string typeName, string member, Type clientType, IEdmTypeReference edmType, bool checkNullability, PropertyInfo clientProperty)
        {
            var underlying = Nullable.GetUnderlyingType(clientType);
            var clientCore = underlying ?? clientType;

            if (edmType.IsPrimitive())
            {
                var kind = edmType.AsPrimitive().PrimitiveKind();
                if (!IsPrimitiveCompatible(kind, clientCore, out var warning))
                {
                    Error(typeName, member, $"Type mismatch: model {edmType.FullName()}, client {Describe(clientType)}.");
                    return;
                }

                if (warning != null)
                {
                    Warning(typeName, member, warning);
                }
            }
            else if (edmType.IsEnum() || edmType.IsStructured())
            {
                var edmName = ((IEdmSchemaType)edmType.Definition).Name;
                var clientName = _clientTypes.Contains(clientCore) ? _options.TypeNameResolver(clientCore) : clientCore.Name;

                if (edmName != clientName)
                {
                    Error(typeName, member, $"Type mismatch: model {edmType.FullName()}, client {Describe(clientType)}.");
                    return;
                }

                if (!_clientTypes.Contains(clientCore))
                {
                    Warning(typeName, member, $"Client type {clientCore.FullName} is not part of the checked client types.");
                }
            }
            else
            {
                Warning(typeName, member, $"Model type {edmType.FullName()} is not checked.");
                return;
            }

            if (!checkNullability || !edmType.IsNullable)
            {
                return;
            }

            if (clientCore.IsValueType && underlying == null)
            {
                Error(typeName, member, $"Model property is nullable, client type {Describe(clientType)} is not; null values can not be read.");
            }
            else if (!clientCore.IsValueType
                     && _nullability.Create(clientProperty).WriteState == NullabilityState.NotNull
                     && !(edmType.IsStructured() && edmType.Definition is IEdmEntityType))
            {
                Warning(typeName, member, "Model property is nullable, the client property is declared as non-nullable reference.");
            }
        }

        private static bool IsPrimitiveCompatible(EdmPrimitiveTypeKind kind, Type clientType, out string? warning)
        {
            warning = null;

            switch (kind)
            {
                case EdmPrimitiveTypeKind.String: return clientType == typeof(string);
                case EdmPrimitiveTypeKind.Boolean: return clientType == typeof(bool);
                case EdmPrimitiveTypeKind.Byte: return clientType == typeof(byte);
                case EdmPrimitiveTypeKind.SByte: return clientType == typeof(sbyte);
                case EdmPrimitiveTypeKind.Int16: return clientType == typeof(short);
                case EdmPrimitiveTypeKind.Int32: return clientType == typeof(int);
                case EdmPrimitiveTypeKind.Int64: return clientType == typeof(long);
                case EdmPrimitiveTypeKind.Decimal: return clientType == typeof(decimal);
                case EdmPrimitiveTypeKind.Double: return clientType == typeof(double);
                case EdmPrimitiveTypeKind.Single: return clientType == typeof(float);
                case EdmPrimitiveTypeKind.Guid: return clientType == typeof(Guid);
                case EdmPrimitiveTypeKind.Binary: return clientType == typeof(byte[]);
                case EdmPrimitiveTypeKind.Duration: return clientType == typeof(TimeSpan);
                case EdmPrimitiveTypeKind.Date: return clientType == typeof(DateOnly) || clientType == typeof(DateTime);
                case EdmPrimitiveTypeKind.TimeOfDay: return clientType == typeof(TimeOnly) || clientType == typeof(TimeSpan);
                case EdmPrimitiveTypeKind.DateTimeOffset:
                    if (clientType == typeof(DateTime))
                    {
                        warning = "Model type is Edm.DateTimeOffset, the client uses DateTime; the offset is lost (prefer DateTimeOffset).";
                        return true;
                    }
                    return clientType == typeof(DateTimeOffset);
                default:
                    warning = $"Primitive type {kind} is not checked.";
                    return true;
            }
        }

        private static Type? ElementType(Type type)
        {
            if (type == typeof(string) || type == typeof(byte[]))
            {
                return null;
            }

            if (type.IsArray)
            {
                return type.GetElementType();
            }

            var enumerable = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>)
                ? type
                : type.GetInterfaces().FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));

            return enumerable?.GetGenericArguments()[0]
                   ?? (typeof(IEnumerable).IsAssignableFrom(type) ? typeof(object) : null);
        }

        private static string Describe(Type type)
            => Nullable.GetUnderlyingType(type) is { } u ? u.Name + "?" : type.IsGenericType
                ? $"{type.Name[..type.Name.IndexOf('`')]}<{string.Join(",", type.GetGenericArguments().Select(Describe))}>"
                : type.Name;

        private void Error(string type, string? member, string message)
            => _differences.Add(new ODataContractDifference(ODataContractSeverity.Error, type, member, message));

        private void Warning(string type, string? member, string message)
            => _differences.Add(new ODataContractDifference(ODataContractSeverity.Warning, type, member, message));
    }
}
