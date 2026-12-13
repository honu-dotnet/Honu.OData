using System.Reflection;
using Honu.OData.Controllers;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace Honu.OData.Routing;

/// <summary>
/// Adds the service's closed generic controller for every published entity type that has no hand written
/// controller (a non-generic subclass of <see cref="ODataEntityController{TEntity}"/>).
/// </summary>
internal sealed class HonuODataControllerFeatureProvider : IApplicationFeatureProvider<ControllerFeature>
{
    private readonly HonuODataServiceRegistry _registry;

    public HonuODataControllerFeatureProvider(HonuODataServiceRegistry registry)
    {
        _registry = registry;
    }

    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        var handWritten = feature.Controllers
            .Where(c => !c.IsGenericType && typeof(IHonuODataController).IsAssignableFrom(c))
            .Select(c => HonuODataControllerTypes.GetEntityType(c))
            .Where(t => t != null)
            .ToHashSet();

        foreach (var service in _registry.Services)
        {
            foreach (var entitySet in service.EntitySets)
            {
                if (handWritten.Contains(entitySet.ClrType))
                {
                    continue;
                }

                var controller = service.GetGenericControllerType(entitySet).GetTypeInfo();
                if (!feature.Controllers.Contains(controller))
                {
                    feature.Controllers.Add(controller);
                }
            }
        }
    }
}

internal static class HonuODataControllerTypes
{
    /// <summary>
    /// TEntity of the <see cref="ODataEntityController{TEntity}"/> the controller derives from.
    /// </summary>
    public static Type? GetEntityType(Type controllerType)
    {
        for (var type = controllerType; type != null && type != typeof(object); type = type.BaseType)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ODataEntityController<>))
            {
                return type.GetGenericArguments()[0];
            }
        }

        return null;
    }

    /// <summary>
    /// Whether the controller serves the entity set in the given service: either the service's generic
    /// controller, or a hand written controller for the CLR type.
    /// </summary>
    public static bool Serves(Type controllerType, HonuODataService service, ODataEntitySetInfo entitySet)
    {
        if (controllerType.IsGenericType)
        {
            return controllerType == service.GetGenericControllerType(entitySet);
        }

        return GetEntityType(controllerType) == entitySet.ClrType;
    }
}
