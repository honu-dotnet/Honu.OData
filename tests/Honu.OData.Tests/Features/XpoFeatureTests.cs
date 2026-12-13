using System.Net;

namespace Honu.OData.Tests.Features;

/// <summary>
/// XPO specific features (inventory and catalog services of <see cref="TestApp"/>).
/// </summary>
public sealed class XpoFeatureTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _app = await TestApp.StartAsync();
        _client = _app.Client;
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Shared_clr_type_has_its_own_model_and_database_per_service()
    {
        var inventory = await _client.GetStringAsync("odata/inventory/$metadata");
        var catalog = await _client.GetStringAsync("odata/catalog/$metadata");

        Assert.Contains("EntitySet Name=\"Products\"", inventory);
        Assert.Contains("Namespace=\"Honu.Inventory\"", inventory);
        Assert.Contains("EntitySet Name=\"Product\"", catalog);
        Assert.Contains("Namespace=\"catalog\"", catalog);

        // navigations to types the service does not publish are dropped
        Assert.DoesNotContain("OrderDetails", inventory);
        Assert.DoesNotContain("Warehouse", catalog);

        var (status, _) = await _client.SendJsonAsync(HttpMethod.Post, "odata/inventory/Products", new { ProductName = "Inventory only" });
        Assert.Equal(HttpStatusCode.Created, status);

        Assert.Equal(1, (await _client.GetJsonAsync("odata/inventory/Products")).Count());
        Assert.Equal(0, (await _client.GetJsonAsync("odata/catalog/Product")).Count());

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("odata/catalog/Products")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("odata/inventory/Product")).StatusCode);
    }

    [Fact]
    public async Task XPObject_keys_and_references_work()
    {
        var (_, warehouse) = await _client.SendJsonAsync(HttpMethod.Post, "odata/inventory/Warehouses", new { Name = "Main" });
        var (_, item) = await _client.SendJsonAsync(HttpMethod.Post, "odata/inventory/StockItems", new { Quantity = 7 });

        int warehouseId = warehouse.GetProperty("Oid").GetInt32();   // XPObject.Oid
        int itemId = item.GetProperty("Oid").GetInt32();
        string root = _client.BaseAddress + "odata/inventory/";

        var (status, _) = await _client.SendJsonAsync(HttpMethod.Post, $"odata/inventory/Warehouses({warehouseId})/Items/$ref",
            new Dictionary<string, object> { ["@odata.id"] = $"{root}StockItems({itemId})" });
        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Equal(1, (await _client.GetJsonAsync($"odata/inventory/Warehouses({warehouseId})/Items")).Count());

        var metadata = await _client.GetStringAsync("odata/inventory/$metadata");
        Assert.DoesNotContain("GCRecord", metadata);
        Assert.DoesNotContain("OptimisticLockField", metadata);
    }
}
