using System.Reflection;
using DevExpress.Xpo;
using DevExpress.Xpo.Metadata;
using Honu.OData.Controllers;
using Microsoft.OData.Edm;

namespace Honu.OData.Xpo;

/// <summary>
/// Generic OData controller for one XPO class. It is created automatically for every published class;
/// derive from it (non-generic class, e.g. <c>CustomerController : XpoODataController&lt;Customer&gt;</c>)
/// to customize one entity set, or set <see cref="HonuODataServiceOptions.GenericControllerType"/> to an own
/// open generic subclass to customize all of them.
/// </summary>
public class XpoODataController<TEntity> : ODataEntityController<TEntity>
    where TEntity : class, IXPSimpleObject
{
    private UnitOfWork? _unitOfWork;

    /// <summary>
    /// Unit of work of the current service, one per request.
    /// </summary>
    protected UnitOfWork UnitOfWork
        => _unitOfWork ??= HttpContext.RequestServices.GetRequiredKeyedService<UnitOfWork>(Service.Name);

    protected override IQueryable<TEntity> CreateQuery() => UnitOfWork.Query<TEntity>();

    protected override Task<TEntity?> FindAsync(IReadOnlyDictionary<string, object?> key, CancellationToken cancellationToken)
        => Task.FromResult(CreateQuery().Where(KeyPredicate<TEntity>(key)).FirstOrDefault());

    protected override Task<object?> FindRelatedAsync(Type clrType, IReadOnlyDictionary<string, object?> key, CancellationToken cancellationToken)
    {
        var keyValue = key.Values.Single();
        return Task.FromResult(keyValue == null ? null : (object?)UnitOfWork.GetObjectByKey(UnitOfWork.GetClassInfo(clrType), keyValue));
    }

    protected override TEntity CreateEntity(Type clrType)
        => (TEntity)UnitOfWork.GetClassInfo(clrType).CreateNewObject(UnitOfWork);

    protected override void DeleteEntity(TEntity entity) => UnitOfWork.Delete(entity);

    protected override Task SaveChangesAsync(CancellationToken cancellationToken) => UnitOfWork.CommitChangesAsync(cancellationToken);

    protected override bool IsKeyGenerated(Type clrType) => UnitOfWork.GetClassInfo(clrType).KeyProperty.IsAutoGenerate;

    protected override void SetPropertyValue(TEntity entity, PropertyInfo property, object? value)
    {
        var member = entity.ClassInfo.FindMember(property.Name);
        if (member != null)
        {
            member.SetValue(entity, value);
        }
        else
        {
            base.SetPropertyValue(entity, property, value);
        }
    }

    protected override Task<object?> GetNavigationValueAsync(TEntity entity, IEdmNavigationProperty navigation, CancellationToken cancellationToken)
        => Task.FromResult<object?>(GetMember(entity, navigation).GetValue(entity));

    protected override Task SetReferenceAsync(TEntity entity, IEdmNavigationProperty navigation, object? related, CancellationToken cancellationToken)
    {
        GetMember(entity, navigation).SetValue(entity, related);
        return Task.CompletedTask;
    }

    protected override Task AddToCollectionAsync(TEntity entity, IEdmNavigationProperty navigation, object related, CancellationToken cancellationToken)
    {
        ((XPBaseCollection)GetMember(entity, navigation).GetValue(entity)).BaseAdd(related);
        return Task.CompletedTask;
    }

    protected override Task RemoveFromCollectionAsync(TEntity entity, IEdmNavigationProperty navigation, object related, CancellationToken cancellationToken)
    {
        ((XPBaseCollection)GetMember(entity, navigation).GetValue(entity)).BaseRemove(related);
        return Task.CompletedTask;
    }

    private static XPMemberInfo GetMember(TEntity entity, IEdmNavigationProperty navigation)
        => entity.ClassInfo.GetMember(navigation.Name);
}
