#nullable enable
using Honu.OData.Sample.EfCore.Data;
using Microsoft.EntityFrameworkCore;

// Two versions of an Entity Framework Core model, each generated into its own folder (see MODELHERE there),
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

var published = new List<(ModelVersion Version, Type ContextType)>();
var skipped = new List<string>();

builder.Services
    .AddControllers()
    .AddHonuOData(odata =>
    {
        foreach (var version in versions)
        {
            string @namespace = ModelNamespace(version.Key);
            var contextType = EntityFrameworkHonuODataBuilderExtensions.FindDbContextType(typeof(ModelVersion).Assembly, @namespace);
            if (contextType == null)
            {
                skipped.Add(version.Key); // no model generated yet
                continue;
            }

            string connectionString = ConnectionString(version.Key);
            odata.AddEntityFrameworkService(contextType, version.Name, db => db.UseSqlite(connectionString), s =>
            {
                s.RoutePrefix = $"odata/{version.Name}";
            });

            published.Add((version, contextType));
        }
    });

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    foreach (var (version, contextType) in published)
    {
        var db = (DbContext)scope.ServiceProvider.GetRequiredService(contextType);
        bool databaseCreated = db.Database.EnsureCreated();

        version.Seed(db, databaseCreated);
        db.SaveChanges();

        app.Logger.LogInformation("OData service {Name}: odata/{Name}, EF Core {Context}, database created: {Created}.",
            version.Name, version.Name, contextType.FullName, databaseCreated);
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

/// <summary>A model version: service name (route odata/{Name}), configuration key and its initial data.</summary>
internal sealed record ModelVersion(string Name, string Key, Action<DbContext, bool> Seed);

namespace Honu.OData.Sample.EfCore
{
    /// <summary>
    /// Marks this sample for <c>WebApplicationFactory&lt;EfCoreSample&gt;</c> in the tests: the samples both have
    /// a top-level <c>Program</c>, which a project referencing both could not tell apart.
    /// </summary>
    public sealed class EfCoreSample;
}
