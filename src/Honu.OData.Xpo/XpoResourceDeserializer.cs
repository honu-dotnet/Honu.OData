using Honu.OData.Formatter;
using Microsoft.AspNetCore.OData.Formatter.Deserialization;
using Microsoft.OData;

namespace Honu.OData.Xpo;

/// <summary>
/// Creates resources of XPO types through <see cref="XpoDeserializationTypes"/>: <c>Delta&lt;T&gt;</c> value holders
/// and entity references (<c>Nav@odata.bind</c>) need neither a parameterless constructor nor <c>XpoDefault.Session</c>.
/// All value holders of one request body share one detached session, so they can reference each other.
/// </summary>
internal sealed class XpoResourceDeserializer : HonuODataResourceDeserializer
{
    private readonly XpoDeserializationTypes _types;

    public XpoResourceDeserializer(IODataDeserializerProvider deserializerProvider, XpoDeserializationTypes types)
        : base(deserializerProvider)
    {
        _types = types;
    }

    public override async Task<object?> ReadAsync(ODataMessageReader messageReader, Type type, ODataDeserializerContext readContext)
    {
        var previous = XpoDetachedSession.Current.Value;
        XpoDetachedSession.Current.Value = XpoDetachedSession.CreateNew();
        try
        {
            return await base.ReadAsync(messageReader, type, readContext);
        }
        finally
        {
            XpoDetachedSession.Current.Value = previous;
        }
    }

    protected override Type? GetInstanceType(Type clrType) => _types.Find(clrType);
}
