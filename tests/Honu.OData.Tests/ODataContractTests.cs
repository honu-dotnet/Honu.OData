using Honu.OData.Contracts;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.OData.Edm;

namespace Honu.OData.Tests;

/// <summary>
/// Tests of <see cref="ODataContract"/>: client (mobile) POCO models against service models.
/// </summary>
public sealed class ODataContractTests : IAsyncLifetime
{
    private TestApp _app = null!;

    public async ValueTask InitializeAsync() => _app = await TestApp.StartAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private IEdmModel ServiceModel(string name)
        => _app.Services.GetRequiredService<HonuODataServiceRegistry>().GetByName(name).Model;

    [Theory]
    [InlineData(TestApp.SalesXpo)]
    [InlineData(TestApp.SalesEf)]
    public void Client_model_matches_the_service(string service)
    {
        var model = ServiceModel(service);
        var clientTypes = ODataContract.TypesInNamespaceOf<Client.Sales.Customer>();

        var differences = ODataContract.Compare(model, clientTypes);
        Assert.True(differences.Count == 0, string.Join(Environment.NewLine, differences));

        ODataContract.AssertCompatible(model, clientTypes, new ODataContractOptions
        {
            RequireAllModelTypes = true,
            TreatWarningsAsErrors = true,
        });
    }

    [Theory]
    [InlineData("odata/xpo/$metadata")]
    [InlineData("odata/ef/$metadata")]
    public async Task Client_model_can_be_checked_against_metadata_document(string url)
    {
        // client side scenario: only the $metadata of a deployed service is available
        var client = _app.Client;
        var model = ODataContract.ParseMetadata(await client.GetStringAsync(url));

        ODataContract.AssertCompatible(model, ODataContract.TypesInNamespaceOf<Client.Sales.Customer>());
    }

    [Fact]
    public void Drifted_client_model_is_reported()
    {
        var model = ServiceModel(TestApp.SalesEf);
        var differences = ODataContract.Compare(model, ODataContract.TypesInNamespaceOf<Client.Broken.Product>());

        void AssertHas(ODataContractSeverity severity, string type, string? member)
            => Assert.True(
                differences.Any(d => d.Severity == severity && d.TypeName == type && d.MemberName == member),
                $"Expected {severity} {type}.{member} in:{Environment.NewLine}{string.Join(Environment.NewLine, differences)}");

        AssertHas(ODataContractSeverity.Error, "OrderStatus", "Cancelled");   // missing enum member
        AssertHas(ODataContractSeverity.Error, "Product", "UnitPrice");       // decimal? vs int
        AssertHas(ODataContractSeverity.Error, "Product", "Color");           // not published
        AssertHas(ODataContractSeverity.Warning, "Product", "ProductName");   // value lost on read
        AssertHas(ODataContractSeverity.Error, "Order", null);                // base type differs
        AssertHas(ODataContractSeverity.Warning, "Order", "Date");            // DateTime loses the offset
        AssertHas(ODataContractSeverity.Error, "Invoice", null);              // unknown type

        var exception = Assert.Throws<ODataContractException>(
            () => ODataContract.AssertCompatible(model, ODataContract.TypesInNamespaceOf<Client.Broken.Product>()));
        Assert.Contains("Product.UnitPrice", exception.Message);
        Assert.DoesNotContain(exception.Differences, d => d.Severity == ODataContractSeverity.Warning);
    }

    [Fact]
    public void Model_differences_are_reported()
    {
        var model = ServiceModel(TestApp.SalesXpo);
        var other = ODataContract.ParseMetadata(
            """
            <edmx:Edmx Version="4.0" xmlns:edmx="http://docs.oasis-open.org/odata/ns/edmx">
              <edmx:DataServices>
                <Schema Namespace="Honu.Xpo" xmlns="http://docs.oasis-open.org/odata/ns/edm">
                  <EntityType Name="Customer">
                    <Key><PropertyRef Name="CustomerID" /></Key>
                    <Property Name="CustomerID" Type="Edm.Int32" Nullable="false" />
                  </EntityType>
                  <EntityContainer Name="Container">
                    <EntitySet Name="Customers" EntityType="Honu.Xpo.Customer" />
                  </EntityContainer>
                </Schema>
              </edmx:DataServices>
            </edmx:Edmx>
            """);

        var differences = ODataContract.CompareModels(model, other);

        Assert.Contains(differences, d => d.TypeName == "Honu.Xpo.Customer" && d.MemberName == "CustomerID");   // Edm.String vs Edm.Int32
        Assert.Contains(differences, d => d.TypeName == "Honu.Xpo.Customer" && d.MemberName == "CompanyName");  // missing property
        Assert.Contains(differences, d => d.TypeName == "Honu.Xpo.Order" && d.MemberName == null);              // missing type
        Assert.Contains(differences, d => d.MemberName == "Orders" && d.Message.Contains("entity set"));         // missing entity set
        Assert.Contains(differences, d => d.TypeName == "Operations");                                         // missing operations
    }
}
