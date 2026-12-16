# Honu.OData

[![NuGet](https://img.shields.io/nuget/vpre/Honu.OData.Core.svg)](https://www.nuget.org/packages/Honu.OData.Core/)
[![Downloads](https://img.shields.io/nuget/dt/Honu.OData.Core.svg)](https://www.nuget.org/packages/Honu.OData.Core/)

Generic OData v4 endpoints for **DevExpress XPO** and **Entity Framework Core** models, on
`Microsoft.AspNetCore.OData` 9.x. One ASP.NET Core app can host several OData services, each with its own
model, database and route prefix.

| Package | NuGet | Content |
|---|---|---|
| `Honu.OData.Core` | [![NuGet](https://img.shields.io/nuget/vpre/Honu.OData.Core.svg)](https://www.nuget.org/packages/Honu.OData.Core/) | generic controller, routing, `AddHonuOData`, `ODataContract` |
| `Honu.OData.Xpo` | [![NuGet](https://img.shields.io/nuget/vpre/Honu.OData.Xpo.svg)](https://www.nuget.org/packages/Honu.OData.Xpo/) | XPO provider: `AddXpoService`, `XpoODataController<T>` |
| `Honu.OData.EntityFrameworkCore` | [![NuGet](https://img.shields.io/nuget/vpre/Honu.OData.EntityFrameworkCore.svg)](https://www.nuget.org/packages/Honu.OData.EntityFrameworkCore/) | EF Core provider: `AddEntityFrameworkService<TContext>`, `EntityFrameworkODataController<T>` |

Documentation: [wiki](https://github.com/honu-dotnet/Honu.OData/wiki) – [getting started](https://github.com/honu-dotnet/Honu.OData/wiki/Getting-Started), [endpoints](https://github.com/honu-dotnet/Honu.OData/wiki/Endpoints),
[customization](https://github.com/honu-dotnet/Honu.OData/wiki/Customization), [contracts](https://github.com/honu-dotnet/Honu.OData/wiki/Contracts), [samples](https://github.com/honu-dotnet/Honu.OData/wiki/Samples).

## Install

The packages are in preview:

```
dotnet add package Honu.OData.Xpo --prerelease
dotnet add package Honu.OData.EntityFrameworkCore --prerelease
```

## Usage

```csharp
builder.Services.AddControllers().AddHonuOData(odata => odata
    .AddXpoService("sales", s =>
    {
        s.RoutePrefix = "odata/sales";
        s.ConnectionString = builder.Configuration.GetConnectionString("Sales");
        s.AddEntityTypesFromNamespaceOf<Customer>();
    })
    .AddEntityFrameworkService<CrmDbContext>("crm", db => db.UseSqlite(connection), s =>
    {
        s.RoutePrefix = "odata/crm";
    }));

app.MapControllers();
```

Every published entity type gets `GET` (with `$filter $select $expand $orderby $top $skip $count`), `POST`,
`PATCH`, `PUT`, `DELETE`, navigation properties and `$ref` links.

To customize one type, write a controller: `class CompanyController : EntityFrameworkODataController<Company>`
(or `XpoODataController<Customer>`) and override `CreateQuery`, `OnCreatingAsync`, `OnUpdatingAsync`, ...

`ODataContract` checks in a unit test that client types (e.g. POCOs of a mobile app) still fit the service model:

```csharp
ODataContract.AssertCompatible(model, ODataContract.TypesInNamespaceOf<Mobile.Customer>());
```

## Compatibility

| Honu.OData | Microsoft.AspNetCore.OData | .NET | EF Core | DevExpress.Xpo |
|---|---|---|---|---|
| 1.x | 9.x (≥ 9.7.0, < 10) | net10.0+ | ≥ 10.0.16 | ≥ 26.1.7 |

All three packages share one version, see [versions and compatibility](https://github.com/honu-dotnet/Honu.OData/wiki/Versions-And-Compatibility).

## Samples

`samples/Honu.OData.Sample.EfCore` (port 5000) and `samples/Honu.OData.Sample.Xpo` (port 5001) publish two
versions of a generated model as `odata/v1` and `odata/v2`:

* put the generated code into `Models/V1` and `Models/V2`, set its namespace in `appsettings.json`
  (`Models:V1:Namespace`); a version without a model is skipped
* initial data go to `Data/V1DatabaseInitializer.cs` and `Data/V2DatabaseInitializer.cs`

## Known limitations

* XPO: reading a collection navigation loads the collection and applies the query in memory.
* Deep insert/update of collections is not supported (use `$ref`). No ETag/concurrency support yet.

## License

Honu.OData is licensed under the [MIT License](https://github.com/honu-dotnet/Honu.OData/blob/main/LICENSE).

The packages do not bundle third-party code; their dependencies come from NuGet under their own licenses.
`Microsoft.AspNetCore.OData` and `Microsoft.EntityFrameworkCore` are MIT licensed. `DevExpress.Xpo`, which
`Honu.OData.Xpo` depends on, is distributed by DevExpress under the
[DevExpress EULA](https://www.devexpress.com/Support/EULAs); using `Honu.OData.Xpo` means accepting it.
