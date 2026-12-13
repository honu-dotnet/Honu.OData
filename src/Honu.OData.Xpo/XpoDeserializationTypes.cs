
using System.ComponentModel;
using System.Reflection;
using System.Reflection.Emit;
using DevExpress.Xpo;
using DevExpress.Xpo.DB;
using DevExpress.Xpo.Metadata;

namespace Honu.OData.Xpo;

/// <summary>
/// OData deserializes request bodies into <c>Delta&lt;T&gt;</c>, which creates its value holder through a parameterless
/// constructor. XPO classes usually have only a <c>(Session)</c> constructor, so for every such class a subclass with a
/// parameterless constructor is emitted. Its instances live in their own detached session (never saved) and only
/// carry the deserialized values; the controller copies them to the real object of the service's unit of work.
/// </summary>
internal sealed class XpoDeserializationTypes
{
    private static readonly ModuleBuilder Module = AssemblyBuilder
        .DefineDynamicAssembly(new AssemblyName("Honu.OData.Xpo.DeserializationTypes"), AssemblyBuilderAccess.Run)
        .DefineDynamicModule("Honu.OData.Xpo.DeserializationTypes");

    private static readonly Dictionary<Type, Type?> Subclasses = new();

    private readonly Dictionary<Type, Type> _types = new();

    public XpoDeserializationTypes(IEnumerable<Type> entityTypes)
    {
        foreach (var type in entityTypes)
        {
            if (GetOrCreateSubclass(type) is { } subclass)
            {
                _types[type] = subclass;
            }
        }
    }

    /// <summary>
    /// The type to instantiate for <paramref name="clrType"/>, or null when OData can create it itself.
    /// </summary>
    public Type? Find(Type clrType) => _types.GetValueOrDefault(clrType);

    private static Type? GetOrCreateSubclass(Type t)
    {
        var sessionConstructor = t.GetConstructor(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, new[] { typeof(Session) });
        if (t.IsAbstract || t.IsSealed || !t.IsVisible || t.IsGenericTypeDefinition
            || sessionConstructor == null || !(sessionConstructor.IsPublic || sessionConstructor.IsFamily || sessionConstructor.IsFamilyOrAssembly))
        {
            return null;
        }

        lock (Subclasses)
        {
            if (Subclasses.TryGetValue(t, out var existing))
            {
                return existing;
            }

            var builder = Module.DefineType(
                $"{t.Namespace}.{t.Name}__HonuODataValues",
                TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Sealed,
                t);

            // [NonPersistent]: never mapped, even if somebody passes it to a dictionary
            builder.SetCustomAttribute(new CustomAttributeBuilder(typeof(NonPersistentAttribute).GetConstructor(Type.EmptyTypes)!, Array.Empty<object>()));

            var constructor = builder.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, Type.EmptyTypes);
            var il = constructor.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call, typeof(XpoDetachedSession).GetMethod(nameof(XpoDetachedSession.Create))!);
            il.Emit(OpCodes.Call, sessionConstructor);
            il.Emit(OpCodes.Ret);

            var subclass = builder.CreateType();
            Subclasses[t] = subclass;
            return subclass;
        }
    }
}

/// <summary>
/// Infrastructure of Honu.OData.Xpo, not for use in code: sessions of the deserialization value holders
/// (see <see cref="XpoDeserializationTypes"/>). Public because the emitted types call it.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class XpoDetachedSession
{
    private static readonly IDataLayer DataLayer =
        new SimpleDataLayer(new ReflectionDictionary(), new InMemoryDataStore(AutoCreateOption.None));

    /// <summary>
    /// The session shared by the value holders of one request body (references between them need one session).
    /// </summary>
    internal static readonly AsyncLocal<Session?> Current = new();

    internal static Session CreateNew() => new(DataLayer);

    public static Session Create() => Current.Value ?? CreateNew();
}
