using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.AspNetCore.OData.Formatter.Deserialization;
using Microsoft.OData;
using Microsoft.OData.Edm;
using Microsoft.OData.ModelBuilder;

namespace Honu.OData.Formatter;

/// <summary>
/// Resource deserializer of Honu OData services.
/// <list type="bullet">
/// <item>Nested resources of an abstract type (typically <c>Nav@odata.bind</c> to an abstract entity type, which only
/// carries the key) are created as a concrete derived type of the model. The request body itself is not changed,
/// so creating an abstract type without <c>@odata.type</c> is still refused.</item>
/// <item>Providers can create resources of another CLR type (<see cref="GetInstanceType"/>), e.g. a subclass with a
/// parameterless constructor.</item>
/// </list>
/// </summary>
public class HonuODataResourceDeserializer : ODataResourceDeserializer
{
    private static readonly AsyncLocal<ODataDeserializerContext?> RootContext = new();

    public HonuODataResourceDeserializer(IODataDeserializerProvider deserializerProvider)
        : base(deserializerProvider)
    {
    }

    public override async Task<object?> ReadAsync(ODataMessageReader messageReader, Type type, ODataDeserializerContext readContext)
    {
        var previous = RootContext.Value;
        RootContext.Value = readContext;
        try
        {
            return await base.ReadAsync(messageReader, type, readContext);
        }
        finally
        {
            RootContext.Value = previous;
        }
    }

    public override object CreateResourceInstance(IEdmStructuredTypeReference structuredType, ODataDeserializerContext readContext)
    {
        var model = readContext.Model;
        var edmType = structuredType.StructuredDefinition();

        if (edmType.IsAbstract && !ReferenceEquals(readContext, RootContext.Value)
            && model.FindAllDerivedTypes(edmType).OfType<IEdmStructuredType>().FirstOrDefault(t => !t.IsAbstract) is { } concrete)
        {
            edmType = concrete;
        }

        var clrType = model.GetAnnotationValue<ClrTypeAnnotation>(edmType)?.ClrType;
        var instanceType = clrType == null ? null : GetInstanceType(clrType) ?? clrType;

        if (instanceType == null || (ReferenceEquals(edmType, structuredType.Definition) && instanceType == clrType))
        {
            return base.CreateResourceInstance(structuredType, readContext);
        }

        var resourceType = readContext.ResourceType;
        if (resourceType is { IsGenericType: true } && resourceType.GetGenericTypeDefinition() == typeof(Delta<>))
        {
            var properties = edmType.Properties().Select(p => p.Name).ToArray();
            return Activator.CreateInstance(resourceType, instanceType, properties)!;
        }

        return Activator.CreateInstance(instanceType)!;
    }

    /// <summary>
    /// The CLR type to instantiate for a resource of <paramref name="clrType"/> (it must derive from it),
    /// or null to use <paramref name="clrType"/>.
    /// </summary>
    protected virtual Type? GetInstanceType(Type clrType) => null;
}
