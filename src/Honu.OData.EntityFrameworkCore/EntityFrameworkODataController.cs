using Honu.OData.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.OData.Edm;

namespace Honu.OData.EntityFrameworkCore;

/// <summary>
/// Generic OData controller for one Entity Framework Core entity type. It is created automatically for every
/// published entity type; derive from it (non-generic class, e.g. <c>CompanyController : EntityFrameworkODataController&lt;Company&gt;</c>)
/// to customize one entity set, or set <see cref="HonuODataServiceOptions.GenericControllerType"/> to an own open
/// generic subclass to customize all of them.
/// </summary>
/// <remarks>
/// Reads are no-tracking queries; writes load tracked entities by primary key.
/// </remarks>
public class EntityFrameworkODataController<TEntity> : ODataEntityController<TEntity>
    where TEntity : class
{
    private DbContext? _context;
    private object? _pendingNew;

    /// <summary>
    /// DbContext of the current service (scoped).
    /// </summary>
    protected DbContext Context
        => _context ??= (DbContext)HttpContext.RequestServices.GetRequiredService(((EntityFrameworkODataService)Service).ContextType);

    protected override IQueryable<TEntity> CreateQuery() => Context.Set<TEntity>().AsNoTracking();

    protected override async Task<TEntity?> FindAsync(IReadOnlyDictionary<string, object?> key, CancellationToken cancellationToken)
        => (TEntity?)await FindRelatedAsync(typeof(TEntity), key, cancellationToken);

    protected override async Task<object?> FindRelatedAsync(Type clrType, IReadOnlyDictionary<string, object?> key, CancellationToken cancellationToken)
    {
        var entityType = Context.Model.FindEntityType(clrType)
            ?? throw new InvalidOperationException($"Type {clrType.FullName} is not part of {Context.GetType().Name}.");

        var keyValues = entityType.FindPrimaryKey()!.Properties
            .Select(p => key.TryGetValue(p.Name, out var value) ? ConvertKeyValue(value, p.ClrType) : null)
            .ToArray();

        if (keyValues.Any(v => v == null))
        {
            return null;
        }

        var entity = await Context.FindAsync(clrType, keyValues, cancellationToken);

        // FindAsync on a base type returns derived instances too, but a derived set must not return a base instance
        return entity != null && clrType.IsInstanceOfType(entity) ? entity : null;
    }

    /// <summary>
    /// Creates the instance; it is added to the context in <see cref="SaveChangesAsync"/>, after the payload was
    /// applied, so client supplied keys are set before the entity is tracked.
    /// </summary>
    protected override TEntity CreateEntity(Type clrType)
    {
        var entity = (TEntity)Activator.CreateInstance(clrType)!;
        _pendingNew = entity;
        return entity;
    }

    protected override void DeleteEntity(TEntity entity) => Context.Remove(entity);

    protected override async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (_pendingNew != null)
        {
            Context.Add(_pendingNew);
            _pendingNew = null;
        }

        await Context.SaveChangesAsync(cancellationToken);
    }

    protected override bool IsKeyGenerated(Type clrType)
        => Context.Model.FindEntityType(clrType)?.FindPrimaryKey()?.Properties.Any(p => p.ValueGenerated.HasFlag(ValueGenerated.OnAdd)) ?? false;

    protected override async Task<object?> GetNavigationValueAsync(TEntity entity, IEdmNavigationProperty navigation, CancellationToken cancellationToken)
    {
        var entry = Context.Entry(entity).Navigation(navigation.Name);

        if (entry is CollectionEntry collection)
        {
            // server side query, $filter/$top/... are translated to SQL
            return collection.Query();
        }

        await entry.LoadAsync(cancellationToken);
        return entry.CurrentValue;
    }

    protected override async Task SetReferenceAsync(TEntity entity, IEdmNavigationProperty navigation, object? related, CancellationToken cancellationToken)
    {
        if (ReferenceEquals(entity, _pendingNew))
        {
            // not tracked yet: Add() later attaches the graph, the related entity is already tracked as Unchanged
            entity.GetType().GetProperty(navigation.Name)!.SetValue(entity, related);
            return;
        }

        var reference = Context.Entry(entity).Reference(navigation.Name);

        // the current value must be known, otherwise clearing an unloaded reference is not detected
        await reference.LoadAsync(cancellationToken);
        reference.CurrentValue = related;
    }

    protected override async Task AddToCollectionAsync(TEntity entity, IEdmNavigationProperty navigation, object related, CancellationToken cancellationToken)
    {
        var collection = Context.Entry(entity).Collection(navigation.Name);
        await collection.LoadAsync(cancellationToken);
        GetAccessor(collection).Add(entity, related, forMaterialization: false);
    }

    protected override async Task RemoveFromCollectionAsync(TEntity entity, IEdmNavigationProperty navigation, object related, CancellationToken cancellationToken)
    {
        var collection = Context.Entry(entity).Collection(navigation.Name);
        await collection.LoadAsync(cancellationToken);
        GetAccessor(collection).Remove(entity, related);
    }

    private static IClrCollectionAccessor GetAccessor(CollectionEntry collection)
        => collection.Metadata.GetCollectionAccessor()
           ?? throw new InvalidOperationException($"Navigation {collection.Metadata.Name} has no collection accessor.");
}
