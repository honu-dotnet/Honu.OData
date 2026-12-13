#nullable disable
using Honu.OData.Tests.Data;
using DevExpress.Xpo;
using Honu.OData.Tests.Models.Xpo;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.OData.Routing.Controllers;

namespace Honu.OData.Tests.Controllers;

/// <summary>
/// Unbound operations of the XPO sales service (declared in <c>ConfigureModel</c>).
/// Uses OData attribute routing; the unit of work of the service is a keyed scoped service.
/// </summary>
public class XpoSalesOperationsController : ODataController
{
    private readonly UnitOfWork _uow;

    public XpoSalesOperationsController([FromKeyedServices(TestApp.SalesXpo)] UnitOfWork uow)
    {
        _uow = uow;
    }

    [HttpPost("odata/xpo/InitializeDatabase")]
    public IActionResult InitializeDatabase()
    {
        XpoDemoData.CleanupDatabase(_uow);
        XpoDemoData.CreateDemoData(_uow);
        return NoContent();
    }

    [HttpGet("odata/xpo/TotalSalesByYear(year={year})")]
    public IActionResult TotalSalesByYear(int year)
    {
        decimal result = _uow.Query<Order>()
            .Where(o => o.Date.Value.Year == year)
            .Sum(o => o.OrderDetails.Sum(d => d.Quantity * d.UnitPrice));

        return Ok(result);
    }
}
