using DevExpress.Xpo;
using DevExpress.Xpo.DB;
using Honu.OData.Tests.Data;
using Honu.OData.Tests.Models.Crm;
using Honu.OData.Tests.Models.EfCore;
using Honu.OData.Tests.Models.Inventory;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OData.ModelBuilder;
using XpoModel = Honu.OData.Tests.Models.Xpo;

namespace Honu.OData.Tests;

/// <summary>
/// Test host with its own models (independent of the sample):
/// <list type="bullet">
/// <item>sales-xpo (odata/xpo, in-memory XPO) and sales-ef (odata/ef, SQLite): two independent models of a sales domain
/// with demo data and operations</item>
/// <item>crm (EF Core): owned types, composite keys, many-to-many, TPH without DbSet, hand written controller</item>
/// <item>inventory + catalog (XPO): the same CLR type (Product) published by two services with different databases</item>
/// </list>
/// </summary>
public sealed class TestApp : IAsyncDisposable
{
    public const string SalesXpo = "sales-xpo";
    public const string SalesEf = "sales-ef";

    private readonly WebApplication _app;
    private readonly string[] _databases;

    private TestApp(WebApplication app, string[] databases)
    {
        _app = app;
        _databases = databases;
        Client = app.GetTestClient();
    }

    public HttpClient Client { get; }

    public IServiceProvider Services => _app.Services;

    public static async Task<TestApp> StartAsync()
    {
        string salesDatabase = Path.Combine(Path.GetTempPath(), $"honu-sales-{Guid.NewGuid():N}.db");
        string crmDatabase = Path.Combine(Path.GetTempPath(), $"honu-crm-{Guid.NewGuid():N}.db");

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();

        builder.Services
            .AddControllers()
            .AddApplicationPart(typeof(TestApp).Assembly) // operations, CompanyController
            .AddApplicationPart(typeof(Microsoft.AspNetCore.OData.Routing.Controllers.MetadataController).Assembly) // $metadata (the entry assembly is the test host)
            .AddHonuOData(odata => odata
                .AddXpoService(SalesXpo, s =>
                {
                    s.RoutePrefix = "odata/xpo";
                    s.Namespace = "Honu.Xpo";
                    s.EntitySetNameResolver = type => type.Name + "s";
                    s.ConfigureModel = AddSalesOperations;
                    s.ConnectionString = InMemoryDataStore.GetConnectionStringInMemory(true);
                    s.AutoCreateOption = AutoCreateOption.DatabaseAndSchema;
                    s.AddEntityTypesFromNamespace(typeof(XpoModel.Customer).Assembly, typeof(XpoModel.Customer).Namespace!);
                })
                .AddEntityFrameworkService<SalesDbContext>(SalesEf, db => db.UseSqlite($"Data Source={salesDatabase}"), s =>
                {
                    s.RoutePrefix = "odata/ef";
                    s.Namespace = "Honu.EfCore";
                    s.ConfigureModel = AddSalesOperations;
                })
                // non-generic registration, as the sample does with a generated DbContext
                .AddEntityFrameworkService(typeof(CrmDbContext), "crm", db => db.UseSqlite($"Data Source={crmDatabase}"), s =>
                {
                    s.RoutePrefix = "odata/crm";
                    s.Namespace = "Honu.Crm";
                })
                .AddXpoService("inventory", s =>
                {
                    s.RoutePrefix = "odata/inventory";
                    s.Namespace = "Honu.Inventory";
                    s.ConnectionString = InMemoryDataStore.GetConnectionStringInMemory(true);
                    s.AutoCreateOption = AutoCreateOption.DatabaseAndSchema;
                    s.AddEntityTypesFromNamespaceOf<Warehouse>();
                    s.AddEntityType<XpoModel.Product>();
                    s.EntitySetNameResolver = type => type.Name + "s";
                })
                .AddXpoService("catalog", s =>
                {
                    s.RoutePrefix = "odata/catalog";
                    s.ConnectionString = InMemoryDataStore.GetConnectionStringInMemory(true);
                    s.AutoCreateOption = AutoCreateOption.DatabaseAndSchema;
                    s.AddEntityType<XpoModel.Product>();
                }));

        var app = builder.Build();
        app.UseRouting();
        app.MapControllers();

        using (var scope = app.Services.CreateScope())
        {
            var uow = scope.ServiceProvider.GetRequiredKeyedService<UnitOfWork>(SalesXpo);
            XpoDemoData.CreateDemoData(uow);

            var sales = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
            sales.Database.EnsureCreated();
            EfDemoData.CreateDemoData(sales);

            CrmDbContext.Seed(scope.ServiceProvider.GetRequiredService<CrmDbContext>());
        }

        await app.StartAsync();
        return new TestApp(app, new[] { salesDatabase, crmDatabase });
    }

    private static void AddSalesOperations(ODataModelBuilder model)
    {
        model.Action("InitializeDatabase");
        model.Function("TotalSalesByYear").Returns<decimal>().Parameter<int>("year");
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();

        SqliteConnection.ClearAllPools();
        foreach (var database in _databases)
        {
            try { File.Delete(database); } catch (IOException) { }
        }
    }
}

/// <summary>
/// Base for tests that run against a fresh <see cref="TestApp"/>.
/// </summary>
public abstract class TestAppTests : IAsyncLifetime
{
    protected TestApp App { get; private set; } = null!;

    protected HttpClient Client => App.Client;

    public async ValueTask InitializeAsync() => App = await TestApp.StartAsync();

    public ValueTask DisposeAsync() => App.DisposeAsync();
}
