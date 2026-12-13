#nullable enable
using DevExpress.Xpo;
using DevExpress.Xpo.DB;
using Honu.OData.Sample.Xpo.Data;
using Honu.OData.Xpo;

// Two versions of a DevExpress XPO model, each generated into its own folder (see MODELHERE there),
// each with its own database and OData service:
//   Models/V1 -> OData service "v1" at odata/v1, connection string "V1"
//   Models/V2 -> OData service "v2" at odata/v2, connection string "V2"
// The model of a version is found by namespace (appsettings.json, "Models:<version>:Namespace"),
// so a regenerated model needs no change here. Initial data: Data/V<n>DatabaseInitializer.cs.

var builder = WebApplication.CreateBuilder(args);

var versions = new[]
{
    new ModelVersion("v1", "V1", V1DatabaseInitializer.Seed),
    new ModelVersion("v2", "V2", V2DatabaseInitializer.Seed),
};

var published = new List<ModelVersion>();
var skipped = new List<string>();

builder.Services
    .AddControllers()
    .AddHonuOData(odata =>
    {
        foreach (var version in versions)
        {
            string @namespace = ModelNamespace(version.Key);
            if (!HasXpoClasses(@namespace))
            {
                skipped.Add(version.Key); // no model generated yet
                continue;
            }

            string connectionString = ConnectionString(version.Key);
            odata.AddXpoService(version.Name, s =>
            {
                s.RoutePrefix = $"odata/{version.Name}";
                s.ConnectionString = connectionString;
                s.AutoCreateOption = AutoCreateOption.DatabaseAndSchema;
                s.AddEntityTypesFromNamespace(typeof(ModelVersion).Assembly, @namespace);
            });

            published.Add(version);
        }
    });

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    foreach (var version in published)
    {
        var service = scope.ServiceProvider.GetRequiredKeyedService<XpoODataService>(version.Name);
        var uow = scope.ServiceProvider.GetRequiredKeyedService<UnitOfWork>(version.Name);
        bool databaseCreated = service.UpdateSchema(uow);

        version.Seed(uow, databaseCreated);
        uow.CommitChanges();

        app.Logger.LogInformation("OData service {Name}: odata/{Name}, XPO {Count} classes, database created: {Created}.",
            version.Name, version.Name, service.XpoOptions.EntityTypes.Count, databaseCreated);
    }

    foreach (var key in skipped)
    {
        app.Logger.LogInformation("OData service {Name}: skipped, no model in Models/{Key}.", key.ToLowerInvariant(), key);
    }
}

app.UseRouting();
app.MapControllers();

app.Run();

string ModelNamespace(string key) => builder.Configuration[$"Models:{key}:Namespace"]
    ?? throw new InvalidOperationException($"Models:{key}:Namespace is missing (appsettings.json).");

string ConnectionString(string key) => builder.Configuration.GetConnectionString(key) is { Length: > 0 } value
    ? value
    : throw new InvalidOperationException($"Connection string '{key}' is missing (appsettings.json).");

static bool HasXpoClasses(string @namespace) => typeof(ModelVersion).Assembly.GetExportedTypes().Any(t =>
    t.IsClass
    && typeof(IXPSimpleObject).IsAssignableFrom(t)
    && (t.Namespace == @namespace || t.Namespace?.StartsWith(@namespace + ".") == true));

/// <summary>A model version: service name (route odata/{Name}), configuration key and its initial data.</summary>
internal sealed record ModelVersion(string Name, string Key, Action<UnitOfWork, bool> Seed);

namespace Honu.OData.Sample.Xpo
{
    /// <summary>
    /// Marks this sample for <c>WebApplicationFactory&lt;XpoSample&gt;</c> in the tests: the samples both have
    /// a top-level <c>Program</c>, which a project referencing both could not tell apart.
    /// </summary>
    public sealed class XpoSample;
}
