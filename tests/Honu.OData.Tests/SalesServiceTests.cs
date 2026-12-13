using System.Net;
using System.Text.Json;
using Honu.OData.Contracts;

namespace Honu.OData.Tests;

/// <summary>
/// Two independent sales models of <see cref="TestApp"/>: XPO (odata/xpo) and Entity Framework Core (odata/ef).
/// The provider independent scenarios run against both services.
/// </summary>
public sealed class SalesServiceTests : TestAppTests
{
    private Task<JsonElement> GetJsonAsync(string url, HttpStatusCode expected = HttpStatusCode.OK) => Client.GetJsonAsync(url, expected);

    private Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpMethod method, string url, object? payload = null)
        => Client.SendJsonAsync(method, url, payload);

    [Theory]
    [InlineData("xpo", "Honu.Xpo")]
    [InlineData("ef", "Honu.EfCore")]
    public async Task Metadata_contains_only_the_model(string service, string ns)
    {
        var metadata = await Client.GetStringAsync($"odata/{service}/$metadata");

        Assert.Contains($"Namespace=\"{ns}\"", metadata);
        Assert.Contains("EntitySet Name=\"Customers\"", metadata);
        Assert.Contains($"EntityType Name=\"Order\" BaseType=\"{ns}.BaseDocument\"", metadata);

        // no XPO infrastructure, no EF shadow foreign keys / discriminator
        Assert.DoesNotContain("\"Session\"", metadata);
        Assert.DoesNotContain("ClassInfo", metadata);
        Assert.DoesNotContain("Discriminator", metadata);
        Assert.DoesNotContain("ParentDocumentID", metadata);
    }

    [Fact]
    public async Task Services_have_separate_databases()
    {
        var (status, _) = await SendAsync(HttpMethod.Post, "odata/xpo/Customers", new { CustomerID = "XPO01", CompanyName = "Only in XPO" });
        Assert.Equal(HttpStatusCode.Created, status);

        Assert.Equal(5, (await GetJsonAsync("odata/xpo/Customers")).Count());
        Assert.Equal(4, (await GetJsonAsync("odata/ef/Customers")).Count());
        await GetJsonAsync("odata/ef/Customers('XPO01')", HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("xpo", "Honu.Xpo")]
    [InlineData("ef", "Honu.EfCore")]
    public async Task Operations_work(string service, string ns)
    {
        var total = await GetJsonAsync($"odata/{service}/TotalSalesByYear(year=2018)");
        Assert.Equal(3501.55m, total.GetProperty("value").GetDecimal());

        var response = await Client.PostAsync($"odata/{service}/InitializeDatabase", null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(4, (await GetJsonAsync($"odata/{service}/Customers")).Count());
    }

    [Theory]
    [InlineData("xpo", "Honu.Xpo")]
    [InlineData("ef", "Honu.EfCore")]
    public async Task Query_options_work(string service, string ns)
    {
        var customers = await GetJsonAsync($"odata/{service}/Customers?$filter=startswith(CompanyName,'S')&$select=CustomerID");
        Assert.Equal("SANTG", customers.GetProperty("value")[0].GetProperty("CustomerID").GetString());

        Assert.Equal("4", await Client.GetStringAsync($"odata/{service}/Customers/$count"));

        var expanded = await GetJsonAsync($"odata/{service}/Customers('BSBEV')?$expand=Orders($orderby=ID;$select=OrderStatus)");
        Assert.Equal(2, expanded.GetProperty("Orders").GetArrayLength());

        var documents = await GetJsonAsync($"odata/{service}/BaseDocuments?$filter=isof('{ns}.Contract')&$count=true");
        Assert.Equal(3, documents.GetProperty("@odata.count").GetInt32());

        var orders = await GetJsonAsync($"odata/{service}/Orders?$filter=OrderStatus eq 'Cancelled'");
        Assert.Equal(1, orders.Count());

        var paged = await GetJsonAsync($"odata/{service}/Products?$orderby=UnitPrice desc&$top=2&$skip=1");
        Assert.Equal(2, paged.Count());
        Assert.Equal(400.14m, paged.GetProperty("value")[0].GetProperty("UnitPrice").GetDecimal());
    }

    [Theory]
    [InlineData("xpo", "Honu.Xpo")]
    [InlineData("ef", "Honu.EfCore")]
    public async Task Navigation_properties_can_be_read(string service, string ns)
    {
        var orders = await GetJsonAsync($"odata/{service}/Customers('BSBEV')/Orders?$select=ID");
        Assert.Equal(2, orders.Count());

        int orderId = orders.GetProperty("value")[0].GetProperty("ID").GetInt32();
        var customer = await GetJsonAsync($"odata/{service}/Orders({orderId})/Customer");
        Assert.Equal("BSBEV", customer.GetProperty("CustomerID").GetString());

        var details = await GetJsonAsync($"odata/{service}/Orders({orderId})/OrderDetails?$expand=Product");
        Assert.Equal(3, details.Count());
        Assert.Equal(JsonValueKind.Object, details.GetProperty("value")[0].GetProperty("Product").ValueKind);
    }

    [Theory]
    [InlineData("xpo", "Honu.Xpo")]
    [InlineData("ef", "Honu.EfCore")]
    public async Task Create_update_replace_delete(string service, string ns)
    {
        // POST with a client supplied string key
        var (status, created) = await SendAsync(HttpMethod.Post, $"odata/{service}/Customers", new { CustomerID = "HONU1", CompanyName = "Honu s.r.o." });
        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal("HONU1", created.GetProperty("CustomerID").GetString());

        (status, _) = await SendAsync(HttpMethod.Patch, $"odata/{service}/Customers('HONU1')", new { CompanyName = "Honu a.s." });
        HttpTestHelpers.AssertSuccess(status);
        Assert.Equal("Honu a.s.", (await GetJsonAsync($"odata/{service}/Customers('HONU1')")).GetProperty("CompanyName").GetString());

        // POST with a generated int key + PUT
        (status, created) = await SendAsync(HttpMethod.Post, $"odata/{service}/Products", new { ProductName = "Tea", UnitPrice = 10m });
        Assert.Equal(HttpStatusCode.Created, status);
        int productId = created.GetProperty("ProductID").GetInt32();
        Assert.True(productId > 0);

        (status, _) = await SendAsync(HttpMethod.Put, $"odata/{service}/Products({productId})", new { ProductID = productId, ProductName = "Green tea" });
        HttpTestHelpers.AssertSuccess(status);
        var product = await GetJsonAsync($"odata/{service}/Products({productId})");
        Assert.Equal("Green tea", product.GetProperty("ProductName").GetString());
        Assert.Equal(JsonValueKind.Null, product.GetProperty("UnitPrice").ValueKind); // PUT resets unspecified values

        (status, _) = await SendAsync(HttpMethod.Delete, $"odata/{service}/Products({productId})");
        Assert.Equal(HttpStatusCode.NoContent, status);
        await GetJsonAsync($"odata/{service}/Products({productId})", HttpStatusCode.NotFound);

        (status, _) = await SendAsync(HttpMethod.Delete, $"odata/{service}/Products(123456)");
        Assert.Equal(HttpStatusCode.NotFound, status);
    }

    [Theory]
    [InlineData("xpo", "Honu.Xpo")]
    [InlineData("ef", "Honu.EfCore")]
    public async Task Create_derived_type_and_bind_reference(string service, string ns)
    {
        var payload = new Dictionary<string, object>
        {
            ["@odata.type"] = $"#{ns}.Contract",
            ["Number"] = "2026-0001",
            ["Customer@odata.bind"] = "Customers('OCEAN')",
        };

        var (status, created) = await SendAsync(HttpMethod.Post, $"odata/{service}/BaseDocuments", payload);
        Assert.Equal(HttpStatusCode.Created, status);
        int id = created.GetProperty("ID").GetInt32();

        var contract = await GetJsonAsync($"odata/{service}/Contracts({id})?$expand=Customer");
        Assert.Equal("2026-0001", contract.GetProperty("Number").GetString());
        Assert.Equal("OCEAN", contract.GetProperty("Customer").GetProperty("CustomerID").GetString());
    }

    [Theory]
    [InlineData("xpo", "Honu.Xpo")]
    [InlineData("ef", "Honu.EfCore")]
    public async Task References_can_be_added_and_removed(string service, string ns)
    {
        string root = Client.BaseAddress + $"odata/{service}/";

        var (_, order) = await SendAsync(HttpMethod.Post, $"odata/{service}/Orders", new { OrderStatus = "New" });
        int orderId = order.GetProperty("ID").GetInt32();

        // single valued: set and clear
        var (status, _) = await SendAsync(HttpMethod.Put, $"odata/{service}/Orders({orderId})/Customer/$ref",
            new Dictionary<string, object> { ["@odata.id"] = $"{root}Customers('WARTH')" });
        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Equal("WARTH", (await GetJsonAsync($"odata/{service}/Orders({orderId})/Customer")).GetProperty("CustomerID").GetString());

        (status, _) = await SendAsync(HttpMethod.Delete, $"odata/{service}/Orders({orderId})/Customer/$ref");
        Assert.Equal(HttpStatusCode.NoContent, status);
        await GetJsonAsync($"odata/{service}/Orders({orderId})/Customer", HttpStatusCode.NotFound);

        // collection: add and remove by related key
        (status, _) = await SendAsync(HttpMethod.Post, $"odata/{service}/Customers('WARTH')/Orders/$ref",
            new Dictionary<string, object> { ["@odata.id"] = $"{root}Orders({orderId})" });
        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Equal(1, (await GetJsonAsync($"odata/{service}/Customers('WARTH')/Orders")).Count());

        (status, _) = await SendAsync(HttpMethod.Delete, $"odata/{service}/Customers('WARTH')/Orders({orderId})/$ref");
        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Equal(0, (await GetJsonAsync($"odata/{service}/Customers('WARTH')/Orders")).Count());
    }

    [Theory]
    [InlineData("xpo", "Honu.Xpo")]
    [InlineData("ef", "Honu.EfCore")]
    public async Task Reference_to_an_abstract_type_can_be_bound(string service, string ns)
    {
        var parent = await GetJsonAsync($"odata/{service}/Contracts?$top=1&$select=ID");
        int parentId = parent.GetProperty("value")[0].GetProperty("ID").GetInt32();

        // ParentDocument is a BaseDocument (abstract)
        var payload = new Dictionary<string, object>
        {
            ["@odata.type"] = $"#{ns}.Order",
            ["OrderStatus"] = "New",
            ["ParentDocument@odata.bind"] = $"BaseDocuments({parentId})",
        };

        var (status, created) = await SendAsync(HttpMethod.Post, $"odata/{service}/BaseDocuments", payload);
        Assert.Equal(HttpStatusCode.Created, status);

        int id = created.GetProperty("ID").GetInt32();
        var parentOfNew = await GetJsonAsync($"odata/{service}/Orders({id})/ParentDocument");
        Assert.Equal(parentId, parentOfNew.GetProperty("ID").GetInt32());

        // the request body itself still needs a concrete type
        (status, _) = await SendAsync(HttpMethod.Post, $"odata/{service}/BaseDocuments", new { Date = "2026-01-01T00:00:00Z" });
        Assert.Equal(HttpStatusCode.BadRequest, status);
    }

    [Theory]
    [InlineData("xpo", "Honu.Xpo")]
    [InlineData("ef", "Honu.EfCore")]
    public async Task Invalid_request_body_reports_the_reason(string service, string ns)
    {
        var (status, body) = await SendAsync(HttpMethod.Post, $"odata/{service}/Orders", new { OrderStatus = "Bogus" });

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("Bogus", body.GetProperty("error").GetProperty("message").GetString());
        Assert.NotNull(ns);
    }
}
