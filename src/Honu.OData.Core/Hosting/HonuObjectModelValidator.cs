using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.OData.Deltas;

namespace Honu.OData.Hosting;

/// <summary>
/// Skips MVC validation of OData deltas and of models a provider marks as not validatable
/// (e.g. XPO objects with Session/ClassInfo graphs); delegates everything else.
/// </summary>
internal sealed class HonuObjectModelValidator : IObjectModelValidator
{
    private readonly IObjectModelValidator _inner;
    private readonly HonuODataServiceRegistry _registry;

    public HonuObjectModelValidator(IObjectModelValidator inner, HonuODataServiceRegistry registry)
    {
        _inner = inner;
        _registry = registry;
    }

    public void Validate(ActionContext actionContext, ValidationStateDictionary? validationState, string prefix, object? model)
    {
        if (model is IDelta || (model != null && _registry.Services.Any(s => s.SkipValidation(model))))
        {
            return;
        }

        _inner.Validate(actionContext, validationState, prefix, model);
    }
}
