using Microsoft.EntityFrameworkCore.Metadata;

namespace Honu.OData.EntityFrameworkCore;

/// <summary>
/// Configuration of an Entity Framework Core OData service. All entity types of the <c>DbContext</c> model are
/// published unless filtered; the default entity set name is the <c>DbSet</c> property name (else the class name).
/// </summary>
public sealed class EntityFrameworkODataServiceOptions : HonuODataServiceOptions
{
    internal EntityFrameworkODataServiceOptions(string name, Type contextType)
        : base(name)
    {
        ContextType = contextType;
    }

    /// <summary>
    /// The <c>DbContext</c> type of the service.
    /// </summary>
    public Type ContextType { get; }

    /// <summary>
    /// Filter of published entity types. Return false to hide the type (and navigations to it).
    /// </summary>
    public Func<IReadOnlyEntityType, bool>? EntityTypeFilter { get; set; }

    /// <summary>
    /// Filter of published properties, complex properties and navigations.
    /// </summary>
    public Func<IReadOnlyPropertyBase, bool>? PropertyFilter { get; set; }

    /// <summary>
    /// Register the <c>DbContext</c> with <c>AddDbContext</c> (default). Set to false when the application registers
    /// the context itself; the configuration action is then only used to build the EDM model at startup.
    /// </summary>
    public bool RegisterDbContext { get; set; } = true;
}
