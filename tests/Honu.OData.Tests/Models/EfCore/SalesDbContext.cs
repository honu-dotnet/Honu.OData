#nullable disable
using Microsoft.EntityFrameworkCore;

namespace Honu.OData.Tests.Models.EfCore;

public class SalesDbContext : DbContext
{
    public SalesDbContext(DbContextOptions<SalesDbContext> options) : base(options) { }

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<BaseDocument> BaseDocuments => Set<BaseDocument>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Contract> Contracts => Set<Contract>();
    public DbSet<OrderDetail> OrderDetails => Set<OrderDetail>();
    public DbSet<Product> Products => Set<Product>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // SQLite has no decimal type: stored as REAL, so $orderby, $filter and aggregates run in the database.
        // The OData model still publishes Edm.Decimal (it is built from the CLR types).
        if (Database.IsSqlite())
        {
            // explicit converter: since .NET 11 (decimal)double is exact (400.13999...), read through the shortest round-trip string
            configurationBuilder.Properties<decimal>().HaveConversion<DecimalToRealConverter>();
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>(e =>
        {
            e.HasKey(c => c.CustomerID);
            e.Property(c => c.CustomerID).HasMaxLength(5);
            e.Property(c => c.CompanyName).HasMaxLength(40);
        });

        // TPH, like the XPO BaseDocument hierarchy
        modelBuilder.Entity<BaseDocument>(e =>
        {
            e.HasKey(d => d.ID);
            e.HasMany(d => d.LinkedDocuments).WithOne(d => d.ParentDocument).HasForeignKey("ParentDocumentID");
        });

        modelBuilder.Entity<Order>().HasOne(o => o.Customer).WithMany(c => c.Orders).HasForeignKey("CustomerID");
        modelBuilder.Entity<Contract>().HasOne(o => o.Customer).WithMany(c => c.Contracts).HasForeignKey("CustomerID");

        modelBuilder.Entity<OrderDetail>(e =>
        {
            e.HasKey(d => d.OrderDetailID);
            e.HasOne(d => d.Order).WithMany(o => o.OrderDetails).HasForeignKey("OrderID").OnDelete(DeleteBehavior.Cascade);
            e.HasOne(d => d.Product).WithMany(p => p.OrderDetails).HasForeignKey("ProductID");
        });

        modelBuilder.Entity<Product>(e =>
        {
            e.HasKey(p => p.ProductID);
            e.Property(p => p.ProductName).HasMaxLength(40);
        });
    }
}


/// <summary>
/// decimal stored as SQLite REAL, read back through the shortest round-trip string of the double (400.14, not 400.13999...).
/// </summary>
public sealed class DecimalToRealConverter : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<decimal, double>
{
    public DecimalToRealConverter()
        : base(d => (double)d, d => decimal.Parse(d.ToString(System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)) { }
}
