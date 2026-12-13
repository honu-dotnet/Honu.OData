#nullable disable
using Microsoft.EntityFrameworkCore;

namespace Honu.OData.Tests.Models.Crm;

public class Company
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public DateTime? CreatedAt { get; set; }

    /// <summary>
    /// Owned type, published as an EDM complex type.
    /// </summary>
    public Address Address { get; set; } = new();

    public List<Contact> Contacts { get; set; } = new();
    public List<Note> Notes { get; set; } = new();
}

[Owned]
public class Address
{
    public string Street { get; set; }
    public string City { get; set; }
}

public class Contact
{
    public int Id { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; }

    public int? CompanyId { get; set; }
    public Company Company { get; set; }

    /// <summary>
    /// Many-to-many (skip navigation).
    /// </summary>
    public List<Tag> Tags { get; set; } = new();
}

/// <summary>
/// Derived type (TPH), published without its own DbSet - entity set name is the class name.
/// </summary>
public class Lead : Contact
{
    public string Source { get; set; }
}

public class Tag
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public List<Contact> Contacts { get; set; } = new();
}

/// <summary>
/// Composite key: Notes(CompanyId=1,Number=2).
/// </summary>
public class Note
{
    public int CompanyId { get; set; }
    public int Number { get; set; }
    public string Text { get; set; } = "";
    public Company Company { get; set; }
}

public class CrmDbContext : DbContext
{
    public CrmDbContext(DbContextOptions<CrmDbContext> options) : base(options) { }

    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<Note> Notes => Set<Note>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Lead>();
        modelBuilder.Entity<Note>().HasKey(n => new { n.CompanyId, n.Number });
        modelBuilder.Entity<Note>().Property(n => n.Number).ValueGeneratedNever();
    }

    public static void Seed(CrmDbContext db)
    {
        db.Database.EnsureCreated();
        if (db.Companies.Any())
        {
            return;
        }

        var vip = new Tag { Name = "VIP" };
        var dev = new Tag { Name = "Developer" };
        var honu = new Company { Name = "Honu", Address = new Address { Street = "Hlavní 1", City = "Brno" } };
        var acme = new Company { Name = "Acme", Address = new Address { Street = "Main St 5", City = "Springfield" } };

        honu.Contacts.Add(new Contact { FirstName = "Jana", LastName = "Nováková", Email = "jana@example.com", Tags = { vip, dev } });
        honu.Contacts.Add(new Contact { FirstName = "Petr", LastName = "Svoboda", Tags = { dev } });
        acme.Contacts.Add(new Lead { FirstName = "Wile", LastName = "Coyote", Source = "Web" });
        honu.Notes.Add(new Note { Number = 1, Text = "First meeting" });
        honu.Notes.Add(new Note { Number = 2, Text = "Contract signed" });

        db.AddRange(honu, acme);
        db.SaveChanges();
    }
}
