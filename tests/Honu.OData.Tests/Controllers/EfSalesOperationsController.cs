#nullable disable
using Honu.OData.Tests.Data;
using Honu.OData.Tests.Models.EfCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OData.Routing.Controllers;
using Microsoft.EntityFrameworkCore;

namespace Honu.OData.Tests.Controllers;

/// <summary>
/// Unbound operations of the Entity Framework Core sales service (declared in <c>ConfigureModel</c>).
/// </summary>
public class EfSalesOperationsController : ODataController
{
    private readonly SalesDbContext _db;

    public EfSalesOperationsController(SalesDbContext db)
    {
        _db = db;
    }

    [HttpPost("odata/ef/InitializeDatabase")]
    public IActionResult InitializeDatabase()
    {
        EfDemoData.CleanupDatabase(_db);
        EfDemoData.CreateDemoData(_db);
        return NoContent();
    }

    [HttpGet("odata/ef/TotalSalesByYear(year={year})")]
    public async Task<IActionResult> TotalSalesByYear(int year)
    {
        // SQLite can not aggregate decimals, so the sum is computed in memory
        var details = await _db.OrderDetails
            .Where(d => d.Order.Date.HasValue && d.Order.Date.Value.Year == year)
            .Select(d => new { d.Quantity, d.UnitPrice })
            .ToListAsync();

        return Ok(details.Sum(d => d.Quantity * d.UnitPrice));
    }
}
