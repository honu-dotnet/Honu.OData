using Microsoft.OData.Edm;

namespace Honu.OData.Contracts;

/// <summary>
/// Structural comparison of two EDM models, see <see cref="ODataContract.CompareModels"/>.
/// </summary>
internal sealed class ModelComparer
{
    private readonly List<ODataContractDifference> _differences = new();

    public static IReadOnlyList<ODataContractDifference> Compare(IEdmModel expected, IEdmModel actual)
    {
        var comparer = new ModelComparer();
        comparer.CompareTypes(expected, actual);
        comparer.CompareContainers(expected.EntityContainer, actual.EntityContainer);
        comparer.CompareOperations(expected, actual);
        return comparer._differences;
    }

    private void CompareTypes(IEdmModel expected, IEdmModel actual)
    {
        var expectedTypes = SchemaTypes(expected);
        var actualTypes = SchemaTypes(actual);

        foreach (var name in expectedTypes.Keys.Except(actualTypes.Keys))
        {
            Error(name, null, "Type is missing.");
        }

        foreach (var name in actualTypes.Keys.Except(expectedTypes.Keys))
        {
            Error(name, null, "Type is not expected.");
        }

        foreach (var (name, expectedType) in expectedTypes)
        {
            if (!actualTypes.TryGetValue(name, out var actualType))
            {
                continue;
            }

            if (expectedType.TypeKind != actualType.TypeKind)
            {
                Error(name, null, $"Type kind differs: {expectedType.TypeKind} vs {actualType.TypeKind}.");
                continue;
            }

            switch (expectedType)
            {
                case IEdmEnumType expectedEnum:
                    CompareNames(name, "enum member",
                        expectedEnum.Members.Select(m => m.Name),
                        ((IEdmEnumType)actualType).Members.Select(m => m.Name));
                    break;

                case IEdmStructuredType expectedStructured:
                    CompareStructured(name, expectedStructured, (IEdmStructuredType)actualType);
                    break;
            }
        }
    }

    private void CompareStructured(string name, IEdmStructuredType expected, IEdmStructuredType actual)
    {
        var expectedBase = (expected.BaseType as IEdmSchemaType)?.FullName();
        var actualBase = (actual.BaseType as IEdmSchemaType)?.FullName();
        if (expectedBase != actualBase)
        {
            Error(name, null, $"Base type differs: '{expectedBase ?? "(none)"}' vs '{actualBase ?? "(none)"}'.");
        }

        if (expected.IsAbstract != actual.IsAbstract)
        {
            Error(name, null, $"Abstract differs: {expected.IsAbstract} vs {actual.IsAbstract}.");
        }

        if (expected is IEdmEntityType expectedEntity && actual is IEdmEntityType actualEntity)
        {
            var expectedKey = string.Join(",", expectedEntity.Key().Select(k => k.Name));
            var actualKey = string.Join(",", actualEntity.Key().Select(k => k.Name));
            if (expectedKey != actualKey)
            {
                Error(name, null, $"Key differs: ({expectedKey}) vs ({actualKey}).");
            }
        }

        var expectedProperties = expected.DeclaredProperties.ToDictionary(p => p.Name);
        var actualProperties = actual.DeclaredProperties.ToDictionary(p => p.Name);

        CompareNames(name, "property", expectedProperties.Keys, actualProperties.Keys);

        foreach (var (propertyName, expectedProperty) in expectedProperties)
        {
            if (!actualProperties.TryGetValue(propertyName, out var actualProperty))
            {
                continue;
            }

            if (expectedProperty.PropertyKind != actualProperty.PropertyKind)
            {
                Error(name, propertyName, $"Property kind differs: {expectedProperty.PropertyKind} vs {actualProperty.PropertyKind}.");
                continue;
            }

            string expectedType = Describe(expectedProperty.Type);
            string actualType = Describe(actualProperty.Type);
            if (expectedType != actualType)
            {
                Error(name, propertyName, $"Type differs: {expectedType} vs {actualType}.");
            }
        }
    }

    private void CompareContainers(IEdmEntityContainer? expected, IEdmEntityContainer? actual)
    {
        if (expected == null || actual == null)
        {
            if (expected != actual)
            {
                Error("EntityContainer", null, "Entity container is missing in one of the models.");
            }
            return;
        }

        var expectedSets = expected.EntitySets().ToDictionary(s => s.Name);
        var actualSets = actual.EntitySets().ToDictionary(s => s.Name);

        CompareNames(expected.Name, "entity set", expectedSets.Keys, actualSets.Keys);

        foreach (var (setName, expectedSet) in expectedSets)
        {
            if (!actualSets.TryGetValue(setName, out var actualSet))
            {
                continue;
            }

            if (expectedSet.EntityType.FullName() != actualSet.EntityType.FullName())
            {
                Error(expected.Name, setName, $"Entity type differs: {expectedSet.EntityType.FullName()} vs {actualSet.EntityType.FullName()}.");
            }
        }
    }

    private void CompareOperations(IEdmModel expected, IEdmModel actual)
    {
        static IEnumerable<string> Signatures(IEdmModel model) => model.SchemaElements
            .OfType<IEdmOperation>()
            .Select(o => $"{(o is IEdmFunction ? "function" : "action")} {o.FullName()}"
                         + $"({string.Join(",", o.Parameters.Select(p => $"{p.Name}:{Describe(p.Type)}"))})"
                         + (o.GetReturn()?.Type is { } returnType ? ":" + Describe(returnType) : ""));

        CompareNames("Operations", "operation", Signatures(expected), Signatures(actual));
    }

    private void CompareNames(string owner, string what, IEnumerable<string> expected, IEnumerable<string> actual)
    {
        var expectedSet = expected.ToHashSet();
        var actualSet = actual.ToHashSet();

        foreach (var missing in expectedSet.Except(actualSet))
        {
            Error(owner, missing, $"The {what} is missing.");
        }

        foreach (var extra in actualSet.Except(expectedSet))
        {
            Error(owner, extra, $"The {what} is not expected.");
        }
    }

    private static Dictionary<string, IEdmSchemaType> SchemaTypes(IEdmModel model)
        => model.SchemaElements
            .OfType<IEdmSchemaType>()
            .Where(t => t is IEdmStructuredType or IEdmEnumType)
            .ToDictionary(t => t.FullName());

    private static string Describe(IEdmTypeReference type)
        => type.IsCollection()
            ? $"Collection({Describe(type.AsCollection().ElementType())})"
            : type.FullName() + (type.IsNullable ? "?" : "");

    private void Error(string type, string? member, string message)
        => _differences.Add(new ODataContractDifference(ODataContractSeverity.Error, type, member, message));
}
