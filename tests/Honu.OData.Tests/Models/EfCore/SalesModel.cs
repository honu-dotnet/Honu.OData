#nullable disable
// The sales model as Entity Framework Core entities. It is the same model as Models/Xpo:
// both OData services (odata/xpo, odata/ef) publish an equivalent $metadata.
// Foreign keys are shadow properties, so they are not published - like in XPO.

namespace Honu.OData.Tests.Models.EfCore;

public enum OrderStatus
{
    New,
    InProgress,
    Completed,
    Cancelled,
}

public class Customer
{
    public string CustomerID { get; set; }
    public string CompanyName { get; set; }
    public List<Order> Orders { get; set; } = new();
    public List<Contract> Contracts { get; set; } = new();
}

public abstract class BaseDocument
{
    public int ID { get; set; }
    public DateTime? Date { get; set; }
    public List<BaseDocument> LinkedDocuments { get; set; } = new();
    public BaseDocument ParentDocument { get; set; }
}

public class Order : BaseDocument
{
    public OrderStatus OrderStatus { get; set; }
    public Customer Customer { get; set; }
    public List<OrderDetail> OrderDetails { get; set; } = new();
}

public class Contract : BaseDocument
{
    public string Number { get; set; }
    public Customer Customer { get; set; }
}

public class OrderDetail
{
    public int OrderDetailID { get; set; }
    public Order Order { get; set; }
    public Product Product { get; set; }
    public decimal UnitPrice { get; set; }
    public short Quantity { get; set; }
}

public class Product
{
    public int ProductID { get; set; }
    public string ProductName { get; set; }
    public decimal? UnitPrice { get; set; }
    public byte[] Picture { get; set; }
    public List<OrderDetail> OrderDetails { get; set; } = new();
}
