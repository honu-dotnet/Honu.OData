using Honu.OData.Controllers;
using Microsoft.AspNetCore.OData.Extensions;
using Microsoft.AspNetCore.OData.Routing.Conventions;
using Microsoft.AspNetCore.OData.Routing.Template;
using Microsoft.OData.Edm;

namespace Honu.OData.Routing;

/// <summary>
/// Routes <see cref="ODataEntityController{TEntity}"/> actions. Unlike the built-in name based conventions it does not
/// depend on the controller name, so one CLR type may be published by several services (route prefixes) and the same
/// entity set name may exist in several models without routes leaking between them.
/// </summary>
/// <remarks>
/// The convention runs before the built-in conventions. For a route prefix whose service does not publish the
/// controller's entity it claims every action without adding a selector, which prevents the built-in conventions
/// from routing a hand written controller (e.g. <c>CustomersController</c>) into a foreign model. Actions it does
/// not know (custom functions/actions) are left to the built-in conventions.
/// </remarks>
internal sealed class HonuODataRoutingConvention : IODataControllerActionConvention
{
    private readonly HonuODataServiceRegistry _registry;

    public HonuODataRoutingConvention(HonuODataServiceRegistry registry)
    {
        _registry = registry;
    }

    /// <summary>
    /// Before the attribute routing convention (-100) and all name based conventions.
    /// </summary>
    public int Order => -1000;

    public bool AppliesToController(ODataControllerActionContext context)
        => typeof(IHonuODataController).IsAssignableFrom(context.Controller.ControllerType);

    public bool AppliesToAction(ODataControllerActionContext context)
    {
        var controllerType = context.Controller.ControllerType.AsType();
        var service = _registry.FindByRoutePrefix(context.Prefix);
        var clrType = HonuODataControllerTypes.GetEntityType(controllerType);
        var entitySetInfo = clrType != null ? service?.FindEntitySet(clrType) : null;

        if (service == null || entitySetInfo == null || !HonuODataControllerTypes.Serves(controllerType, service, entitySetInfo))
        {
            // not ours in this route prefix: claim the action so no other convention routes it here
            return true;
        }

        var entitySet = context.Model.EntityContainer.FindEntitySet(entitySetInfo.EntitySetName);
        if (entitySet == null)
        {
            return true;
        }

        var action = context.Action;
        var entityType = entitySet.EntityType;
        var options = context.Options?.RouteOptions;

        ODataSegmentTemplate Set() => new EntitySetSegmentTemplate(entitySet);
        ODataSegmentTemplate Key() => KeyTemplate(entityType, entitySet, "key");

        void Add(string httpMethods, params ODataSegmentTemplate[] segments)
            => action.AddSelector(httpMethods, context.Prefix, context.Model, new ODataPathTemplate(segments), options);

        switch (action.ActionName)
        {
            case "Get":
                Add("Get", Set());
                Add("Get", Set(), CountSegmentTemplate.Instance);
                return true;

            case "GetByKey":
                Add("Get", Set(), Key());
                return true;

            case "GetNavigation":
                foreach (var navigation in entityType.NavigationProperties())
                {
                    Add("Get", Set(), Key(), new NavigationSegmentTemplate(navigation, entitySet.FindNavigationTarget(navigation)));
                }
                return true;

            case "Post":
                Add("Post", Set());
                return true;

            case "Patch":
                Add("Patch", Set(), Key());
                return true;

            case "Put":
                Add("Put", Set(), Key());
                return true;

            case "Delete":
                Add("Delete", Set(), Key());
                return true;

            case "CreateRef":
                foreach (var navigation in entityType.NavigationProperties())
                {
                    Add("Post,Put", Set(), Key(), new NavigationLinkSegmentTemplate(navigation, entitySet.FindNavigationTarget(navigation)));
                }
                return true;

            case "DeleteRef":
                foreach (var navigation in entityType.NavigationProperties())
                {
                    var target = entitySet.FindNavigationTarget(navigation);
                    Add("Delete", Set(), Key(), new NavigationLinkSegmentTemplate(navigation, target));

                    if (navigation.Type.IsCollection() && target is IEdmEntitySet)
                    {
                        Add("Delete", Set(), Key(), new NavigationLinkSegmentTemplate(navigation, target)
                        {
                            Key = KeyTemplate(navigation.ToEntityType(), target, "relatedKey"),
                        });
                    }
                }
                return true;

            default:
                // custom action of a hand written controller - let the built-in conventions handle it
                return false;
        }
    }

    /// <summary>
    /// Key segment template. Single key: <c>Set(1)</c> or <c>Set(Id=1)</c>, composite key: <c>Set(A=1,B='x')</c>.
    /// The controller reads key values from the parsed OData path, the route value names only need to be unique.
    /// </summary>
    private static KeySegmentTemplate KeyTemplate(IEdmEntityType entityType, IEdmNavigationSource navigationSource, string routeValuePrefix)
    {
        var keys = entityType.Key().ToArray();
        var mapping = keys.Length == 1
            ? new Dictionary<string, string> { [keys[0].Name] = $"{{{routeValuePrefix}}}" }
            : keys.ToDictionary(k => k.Name, k => $"{{{routeValuePrefix}{k.Name}}}");

        return new KeySegmentTemplate(mapping, entityType, navigationSource);
    }
}
