#nullable disable
using DevExpress.Xpo;

namespace Honu.OData.Tests.Models.Inventory {
    [Persistent("Warehouses")]
    // only a (Session) constructor, like generated code: request bodies must not need a parameterless one
    public class Warehouse : XPObject {
        public Warehouse(Session session) : base(session) { }

        string fName;
        [Size(100)]
        public string Name {
            get { return fName; }
            set { SetPropertyValue(nameof(Name), ref fName, value); }
        }

        [Association("Warehouse-StockItems"), Aggregated]
        public XPCollection<StockItem> Items => GetCollection<StockItem>(nameof(Items));
    }
}
