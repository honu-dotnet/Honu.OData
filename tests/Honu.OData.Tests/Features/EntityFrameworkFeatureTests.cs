using System.Net;
using System.Text;
using System.Text.Json;

namespace Honu.OData.Tests.Features;

/// <summary>
/// Entity Framework Core specific features (crm service of <see cref="TestApp"/>).
/// </summary>
public sealed class EntityFrameworkFeatureTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _app = await TestApp.StartAsync();
        _client = _app.Client;
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private Task<JsonElement> GetJsonAsync(string url, HttpStatusCode expected = HttpStatusCode.OK) => _client.GetJsonAsync(url, expected);

    private Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpMethod method, string url, object? payload = null) => _client.SendJsonAsync(method, url, payload);

    private async Task<int> IdOfAsync(string setAndFilter)
        => (await GetJsonAsync($"odata/crm/{setAndFilter}")).GetProperty("value")[0].GetProperty("Id").GetInt32();

    private static int Count(JsonElement collection) => collection.Count();

    private static void AssertSuccess(HttpStatusCode status) => HttpTestHelpers.AssertSuccess(status);

    [Fact]
    public async Task Model_is_built_from_the_DbContext()
    {
        var metadata = await _client.GetStringAsync("odata/crm/$metadata");

        Assert.Contains("Namespace=\"Honu.Crm\"", metadata);
        Assert.Contains("EntitySet Name=\"Companies\"", metadata);   // DbSet property names
        Assert.Contains("EntitySet Name=\"Contacts\"", metadata);
        Assert.Contains("EntitySet Name=\"Notes\"", metadata);
        Assert.Contains("EntitySet Name=\"Lead\"", metadata);        // derived type without DbSet
        Assert.Contains("EntityType Name=\"Lead\" BaseType=\"Honu.Crm.Contact\"", metadata);
        Assert.Contains("ComplexType Name=\"Address\"", metadata);   // owned type
        Assert.Contains("<PropertyRef Name=\"CompanyId\" /><PropertyRef Name=\"Number\" />", metadata); // composite key
        Assert.Contains("NavigationProperty Name=\"Tags\" Type=\"Collection(Honu.Crm.Tag)\"", metadata); // skip navigation
    }

    [Fact]
    public async Task Routes_do_not_leak_between_providers()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("odata/crm/Warehouses")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("odata/catalog/Companies")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("odata/inventory/Companies")).StatusCode);
    }

    [Fact]
    public async Task Query_options_work()
    {
        var companies = await GetJsonAsync("odata/crm/Companies?$filter=Address/City eq 'Brno'&$expand=Contacts($orderby=FirstName;$select=FirstName)");
        Assert.Equal(1, Count(companies));
        var honu = companies.GetProperty("value")[0];
        Assert.Equal("Honu", honu.GetProperty("Name").GetString());
        Assert.Equal("Hlavní 1", honu.GetProperty("Address").GetProperty("Street").GetString());
        Assert.Equal("Jana", honu.GetProperty("Contacts")[0].GetProperty("FirstName").GetString());

        Assert.Equal("3", await _client.GetStringAsync("odata/crm/Contacts/$count"));

        var leads = await GetJsonAsync("odata/crm/Contacts?$filter=isof('Honu.Crm.Lead')");
        Assert.Equal("Web", leads.GetProperty("value")[0].GetProperty("Source").GetString());

        var tagged = await GetJsonAsync("odata/crm/Contacts?$filter=Tags/any(t: t/Name eq 'VIP')&$expand=Tags");
        Assert.Equal(1, Count(tagged));
        Assert.Equal(2, tagged.GetProperty("value")[0].GetProperty("Tags").GetArrayLength());
    }

    [Fact]
    public async Task Navigation_properties_can_be_read()
    {
        int honuId = await IdOfAsync("Companies?$filter=Name eq 'Honu'");

        var contacts = await GetJsonAsync($"odata/crm/Companies({honuId})/Contacts?$filter=startswith(FirstName,'P')");
        Assert.Equal(1, Count(contacts));

        int janaId = await IdOfAsync("Contacts?$filter=FirstName eq 'Jana'");
        var company = await GetJsonAsync($"odata/crm/Contacts({janaId})/Company");
        Assert.Equal("Honu", company.GetProperty("Name").GetString());

        var tags = await GetJsonAsync($"odata/crm/Contacts({janaId})/Tags?$orderby=Name");
        Assert.Equal("Developer", tags.GetProperty("value")[0].GetProperty("Name").GetString());
    }

    [Fact]
    public async Task Create_update_replace_delete_with_hand_written_controller()
    {
        var (status, created) = await SendAsync(HttpMethod.Post, "odata/crm/Companies",
            new { Name = "Globex", Address = new { Street = "Elm 1", City = "Cypress Creek" } });
        Assert.Equal(HttpStatusCode.Created, status);
        int id = created.GetProperty("Id").GetInt32();
        Assert.NotEqual(JsonValueKind.Null, created.GetProperty("CreatedAt").ValueKind); // set by CompanyController

        // PATCH of a nested complex value keeps the other complex properties
        (status, _) = await SendAsync(HttpMethod.Patch, $"odata/crm/Companies({id})", new { Address = new { City = "Springfield" } });
        AssertSuccess(status);
        var company = await GetJsonAsync($"odata/crm/Companies({id})");
        Assert.Equal("Springfield", company.GetProperty("Address").GetProperty("City").GetString());
        Assert.Equal("Elm 1", company.GetProperty("Address").GetProperty("Street").GetString());

        // PUT replaces the structural values
        (status, _) = await SendAsync(HttpMethod.Put, $"odata/crm/Companies({id})",
            new { Id = id, Name = "Globex Corp", Address = new { Street = "Oak 2", City = "Shelbyville" } });
        AssertSuccess(status);
        company = await GetJsonAsync($"odata/crm/Companies({id})");
        Assert.Equal("Globex Corp", company.GetProperty("Name").GetString());
        Assert.Equal(JsonValueKind.Null, company.GetProperty("CreatedAt").ValueKind);

        (status, _) = await SendAsync(HttpMethod.Delete, $"odata/crm/Companies({id})");
        Assert.Equal(HttpStatusCode.NoContent, status);
        await GetJsonAsync($"odata/crm/Companies({id})", HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_derived_type_and_bind_reference()
    {
        int acmeId = await IdOfAsync("Companies?$filter=Name eq 'Acme'");

        var payload = new Dictionary<string, object>
        {
            ["@odata.type"] = "#Honu.Crm.Lead",
            ["FirstName"] = "Road",
            ["LastName"] = "Runner",
            ["Source"] = "Fair",
            ["Company@odata.bind"] = $"Companies({acmeId})",
        };

        var (status, created) = await SendAsync(HttpMethod.Post, "odata/crm/Contacts", payload);
        Assert.Equal(HttpStatusCode.Created, status);
        int id = created.GetProperty("Id").GetInt32();

        var lead = await GetJsonAsync($"odata/crm/Lead({id})?$expand=Company");
        Assert.Equal("Fair", lead.GetProperty("Source").GetString());
        Assert.Equal("Acme", lead.GetProperty("Company").GetProperty("Name").GetString());
    }

    [Fact]
    public async Task Composite_keys_work()
    {
        int honuId = await IdOfAsync("Companies?$filter=Name eq 'Honu'");

        var note = await GetJsonAsync($"odata/crm/Notes(CompanyId={honuId},Number=2)");
        Assert.Equal("Contract signed", note.GetProperty("Text").GetString());

        var (status, _) = await SendAsync(HttpMethod.Post, "odata/crm/Notes", new { CompanyId = honuId, Number = 3, Text = "Invoice sent" });
        Assert.Equal(HttpStatusCode.Created, status);

        (status, _) = await SendAsync(HttpMethod.Patch, $"odata/crm/Notes(CompanyId={honuId},Number=3)", new { Text = "Invoice paid" });
        AssertSuccess(status);
        Assert.Equal("Invoice paid", (await GetJsonAsync($"odata/crm/Notes(CompanyId={honuId},Number=3)")).GetProperty("Text").GetString());

        Assert.Equal("Honu", (await GetJsonAsync($"odata/crm/Notes(CompanyId={honuId},Number=3)/Company")).GetProperty("Name").GetString());

        (status, _) = await SendAsync(HttpMethod.Delete, $"odata/crm/Notes(CompanyId={honuId},Number=3)");
        Assert.Equal(HttpStatusCode.NoContent, status);
        await GetJsonAsync($"odata/crm/Notes(CompanyId={honuId},Number=3)", HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task References_can_be_added_and_removed()
    {
        int petrId = await IdOfAsync("Contacts?$filter=FirstName eq 'Petr'");
        int vipId = await IdOfAsync("Tags?$filter=Name eq 'VIP'");
        int acmeId = await IdOfAsync("Companies?$filter=Name eq 'Acme'");
        string root = _client.BaseAddress + "odata/crm/";

        // many-to-many: add and remove
        var (status, _) = await SendAsync(HttpMethod.Post, $"odata/crm/Contacts({petrId})/Tags/$ref",
            new Dictionary<string, object> { ["@odata.id"] = $"{root}Tags({vipId})" });
        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Equal(2, Count(await GetJsonAsync($"odata/crm/Contacts({petrId})/Tags")));

        (status, _) = await SendAsync(HttpMethod.Delete, $"odata/crm/Contacts({petrId})/Tags({vipId})/$ref");
        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Equal(1, Count(await GetJsonAsync($"odata/crm/Contacts({petrId})/Tags")));

        // single valued: change and clear
        (status, _) = await SendAsync(HttpMethod.Put, $"odata/crm/Contacts({petrId})/Company/$ref",
            new Dictionary<string, object> { ["@odata.id"] = $"{root}Companies({acmeId})" });
        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Equal("Acme", (await GetJsonAsync($"odata/crm/Contacts({petrId})/Company")).GetProperty("Name").GetString());

        (status, _) = await SendAsync(HttpMethod.Delete, $"odata/crm/Contacts({petrId})/Company/$ref");
        Assert.Equal(HttpStatusCode.NoContent, status);
        await GetJsonAsync($"odata/crm/Contacts({petrId})/Company", HttpStatusCode.NotFound);

        // one-to-many: add the contact to a company's collection
        (status, _) = await SendAsync(HttpMethod.Post, $"odata/crm/Companies({acmeId})/Contacts/$ref",
            new Dictionary<string, object> { ["@odata.id"] = $"{root}Contacts({petrId})" });
        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Equal(2, Count(await GetJsonAsync($"odata/crm/Companies({acmeId})/Contacts")));
    }

    [Fact]
    public async Task Relative_reference_needs_the_context_annotation()
    {
        int petrId = await IdOfAsync("Contacts?$filter=FirstName eq 'Petr'");
        int vipId = await IdOfAsync("Tags?$filter=Name eq 'VIP'");
        string url = $"odata/crm/Contacts({petrId})/Tags/$ref";

        // without @odata.context a relative @odata.id can not be resolved: 400 with the reason, not 500
        var (status, body) = await SendAsync(HttpMethod.Post, url, new Dictionary<string, object> { ["@odata.id"] = $"Tags({vipId})" });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("InvalidRequestBody", body.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("odata.context", body.GetProperty("error").GetProperty("message").GetString());
        Assert.Equal(1, Count(await GetJsonAsync($"odata/crm/Contacts({petrId})/Tags")));

        // with it, the relative URI is resolved against the service root
        (status, _) = await SendAsync(HttpMethod.Post, url, new Dictionary<string, object>
        {
            ["@odata.context"] = $"{_client.BaseAddress}odata/crm/$metadata#$ref",
            ["@odata.id"] = $"Tags({vipId})",
        });
        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Equal(2, Count(await GetJsonAsync($"odata/crm/Contacts({petrId})/Tags")));
    }
}
