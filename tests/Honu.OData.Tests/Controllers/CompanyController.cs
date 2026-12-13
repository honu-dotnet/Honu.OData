#nullable disable
using Honu.OData.EntityFrameworkCore;
using Honu.OData.Tests.Models.Crm;

namespace Honu.OData.Tests.Controllers;

/// <summary>
/// Hand written controller for one entity set: the generic controller is not generated for <see cref="Company"/>,
/// routing still comes from Honu.OData. Override any member of the generic controller.
/// </summary>
public class CompanyController : EntityFrameworkODataController<Company>
{
    protected override Task OnCreatingAsync(Company entity, CancellationToken cancellationToken)
    {
        entity.CreatedAt = DateTime.UtcNow;
        return Task.CompletedTask;
    }
}
