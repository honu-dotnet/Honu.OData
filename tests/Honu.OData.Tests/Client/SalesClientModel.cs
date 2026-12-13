// Client (mobile) POCO model of the sales service, as a generator would emit it for the app.
// Namespaces differ from the server model on purpose: the contract matches types by name.

namespace Honu.OData.Tests.Client.Sales
{
    public enum OrderStatus { New, InProgress, Completed, Cancelled }

    public class Customer
    {
        public string CustomerID { get; set; } = "";
        public string? CompanyName { get; set; }
        public List<Order> Orders { get; set; } = new();
        public List<Contract> Contracts { get; set; } = new();
    }

    public abstract class BaseDocument
    {
        public int ID { get; set; }
        public DateTimeOffset? Date { get; set; }
        public List<BaseDocument> LinkedDocuments { get; set; } = new();
        public BaseDocument? ParentDocument { get; set; }
    }

    public class Order : BaseDocument
    {
        public OrderStatus OrderStatus { get; set; }
        public Customer? Customer { get; set; }
        public List<OrderDetail> OrderDetails { get; set; } = new();
    }

    public class Contract : BaseDocument
    {
        public string? Number { get; set; }
        public Customer? Customer { get; set; }
    }

    public class OrderDetail
    {
        public int OrderDetailID { get; set; }
        public short Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public Order? Order { get; set; }
        public Product? Product { get; set; }
    }

    public class Product
    {
        public int ProductID { get; set; }
        public string? ProductName { get; set; }
        public decimal? UnitPrice { get; set; }
        public byte[]? Picture { get; set; }
        public List<OrderDetail> OrderDetails { get; set; } = new();
    }
}

// A client model that drifted away from the server.
namespace Honu.OData.Tests.Client.Broken
{
    public enum OrderStatus { New, InProgress, Completed }           // Cancelled is missing

    public class Product
    {
        public int ProductID { get; set; }
        public int UnitPrice { get; set; }                            // server: Edm.Decimal, nullable
        public string? Color { get; set; }                            // not published by the server
        // ProductName, Picture, OrderDetails are missing
    }

    public class Order                                                // server: derives from BaseDocument
    {
        public int ID { get; set; }
        public OrderStatus OrderStatus { get; set; }
        public DateTime? Date { get; set; }                           // server: Edm.DateTimeOffset
    }

    public class Invoice                                              // unknown to the server
    {
        public int Id { get; set; }
    }
}
