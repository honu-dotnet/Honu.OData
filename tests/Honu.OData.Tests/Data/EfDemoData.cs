#nullable disable
using Honu.OData.Tests.Models.EfCore;
using Microsoft.EntityFrameworkCore;

namespace Honu.OData.Tests.Data;

/// <summary>
/// Demo data of the EF Core sales model (the same as <see cref="XpoDemoData"/>).
/// </summary>
public static class EfDemoData
{
    public static void CleanupDatabase(SalesDbContext db)
    {
        db.OrderDetails.RemoveRange(db.OrderDetails);
        foreach (var document in db.BaseDocuments.Include(d => d.ParentDocument))
        {
            document.ParentDocument = null;
        }
        db.SaveChanges();

        db.BaseDocuments.RemoveRange(db.BaseDocuments);
        db.Products.RemoveRange(db.Products);
        db.Customers.RemoveRange(db.Customers);
        db.SaveChanges();
    }

    public static void CreateDemoData(SalesDbContext db)
    {
        Product[] products =
        {
            new() { ProductName = "Queso Cabrales", UnitPrice = 100.11m },
            new() { ProductName = "Gumbär Gummibärchen", UnitPrice = 200.12m },
            new() { ProductName = "Perth Pasties", UnitPrice = 300.13m },
            new() { ProductName = "Guaraná Fantástica", UnitPrice = 400.14m },
            new() { ProductName = "Vegie-spread", UnitPrice = 500.15m, Picture = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 } },
        };

        Customer[] customers =
        {
            new() { CustomerID = "BSBEV", CompanyName = "B's Beverages" },
            new() { CustomerID = "OCEAN", CompanyName = "Océano Atlántico Ltda." },
            new() { CustomerID = "SANTG", CompanyName = "Santé Gourmet" },
            new() { CustomerID = "WARTH", CompanyName = "Wartian Herkku" },
        };

        Order[] orders =
        {
            new() { Customer = customers[0], Date = new DateTime(2018, 01, 22, 10, 00, 01), OrderStatus = OrderStatus.New },
            new() { Customer = customers[1], Date = new DateTime(2018, 02, 22, 23, 14, 49), OrderStatus = OrderStatus.InProgress },
            new() { Customer = customers[2], Date = new DateTime(2018, 03, 15, 17, 00, 01), OrderStatus = OrderStatus.Completed },
            new() { Customer = customers[0], Date = new DateTime(2018, 06, 01, 00, 00, 00), OrderStatus = OrderStatus.Cancelled },
            new() { Date = new DateTime(2018, 06, 14, 10, 26, 00), OrderStatus = OrderStatus.New },
        };

        for (int i = 0; i < orders.Length - 1; i++)
        {
            for (int j = 0; j < 3; j++)
            {
                var product = products[(i * 17 + j * 31) % products.Length];
                orders[i].OrderDetails.Add(new OrderDetail { Product = product, Quantity = 1, UnitPrice = product.UnitPrice!.Value });
            }
        }

        Contract[] contracts =
        {
            new() { Customer = customers[0], Date = new DateTime(2018, 01, 22, 10, 00, 01), Number = "2018-0001" },
            new() { Customer = customers[1], Date = new DateTime(2018, 02, 22, 23, 14, 49), Number = "2018-0002" },
            new() { Customer = customers[2], Date = new DateTime(2018, 03, 15, 17, 00, 01), Number = "2018-0003" },
        };

        contracts[0].LinkedDocuments.Add(orders[0]);
        contracts[0].LinkedDocuments.Add(orders[1]);
        contracts[0].LinkedDocuments.Add(contracts[2]);
        contracts[1].LinkedDocuments.Add(orders[2]);

        db.AddRange(products);
        db.AddRange(customers);
        db.AddRange(orders);
        db.AddRange(contracts);
        db.SaveChanges();
    }
}
