using System.Net;
using Honu.OData.Sample.EfCore;
using Honu.OData.Sample.Xpo;
using Honu.OData.Tests.Models.EfCore;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Honu.OData.Tests;

/// <summary>
/// Smoke tests of the samples with whatever models are generated into their Models/V1 and Models/V2
/// (a folder without a model only skips its service).
/// </summary>
public sealed class SampleTests
{
    [Fact]
    public Task EfCore_sample_serves_every_entity_set_of_the_generated_models() =>
        AssertServesEveryEntitySet<EfCoreSample>(database => $"Data Source={database}");

    [Fact]
    public Task Xpo_sample_serves_every_entity_set_of_the_generated_models() =>
        AssertServesEveryEntitySet<XpoSample>(database => $"XpoProvider=SQLite;Data Source={database}");

    [Fact]
    public void Generated_DbContext_is_found_by_namespace()
    {
        var assembly = typeof(SalesDbContext).Assembly;

        Assert.Equal(typeof(SalesDbContext), EntityFrameworkHonuODataBuilderExtensions.FindDbContextType(assembly, "Honu.OData.Tests.Models.EfCore"));
        Assert.Null(EntityFrameworkHonuODataBuilderExtensions.FindDbContextType(assembly, "Honu.OData.Tests.Models.Xpo"));
        Assert.Throws<InvalidOperationException>(() => EntityFrameworkHonuODataBuilderExtensions.FindDbContextType(assembly, "Honu.OData.Tests.Models"));
    }

    /// <summary>Starts the sample on temporary databases (V1, V2) and reads $metadata and every entity set of every service.</summary>
    private static async Task AssertServesEveryEntitySet<TSample>(Func<string, string> connectionString)
        where TSample : class
    {
        string v1Database = Path.Combine(Path.GetTempPath(), $"honu-sample-v1-{Guid.NewGuid():N}.db");
        string v2Database = Path.Combine(Path.GetTempPath(), $"honu-sample-v2-{Guid.NewGuid():N}.db");

        try
        {
            await using var factory = new WebApplicationFactory<TSample>().WithWebHostBuilder(builder => builder
                .UseSetting("ConnectionStrings:V1", connectionString(v1Database))
                .UseSetting("ConnectionStrings:V2", connectionString(v2Database)));
            using var client = factory.CreateClient();

            var registry = factory.Services.GetRequiredService<HonuODataServiceRegistry>();
            foreach (var service in registry.Services)
            {
                var metadata = await client.GetAsync($"{service.RoutePrefix}/$metadata", TestContext.Current.CancellationToken);
                Assert.Equal(HttpStatusCode.OK, metadata.StatusCode);

                foreach (var entitySet in service.EntitySets)
                {
                    var response = await client.GetAsync($"{service.RoutePrefix}/{entitySet.EntitySetName}?$top=1", TestContext.Current.CancellationToken);
                    Assert.True(response.StatusCode == HttpStatusCode.OK,
                        $"{service.RoutePrefix}/{entitySet.EntitySetName}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
                }
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (var file in new[] { v1Database, v2Database })
            {
                try { File.Delete(file); } catch (IOException) { }
            }
        }
    }
}
