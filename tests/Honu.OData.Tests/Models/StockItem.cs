#nullable disable
using DevExpress.Xpo;
using Honu.OData.Tests.Models.Xpo;

namespace Honu.OData.Tests.Models.Inventory {
    /// <summary>
    /// Stock of a product in a warehouse. <see cref="Product"/> is the same CLR type as in the sales
    /// service, but the inventory service has its own database and EDM model.
    /// </summary>
    [Persistent("StockItems")]
    public class StockItem : XPObject {
        public StockItem(Session session) : base(session) { }

        Warehouse fWarehouse;
        [Association("Warehouse-StockItems")]
        public Warehouse Warehouse {
            get { return fWarehouse; }
            set { SetPropertyValue(nameof(Warehouse), ref fWarehouse, value); }
        }

        Product fProduct;
        public Product Product {
            get { return fProduct; }
            set { SetPropertyValue(nameof(Product), ref fProduct, value); }
        }

        int fQuantity;
        public int Quantity {
            get { return fQuantity; }
            set { SetPropertyValue(nameof(Quantity), ref fQuantity, value); }
        }
    }
}
