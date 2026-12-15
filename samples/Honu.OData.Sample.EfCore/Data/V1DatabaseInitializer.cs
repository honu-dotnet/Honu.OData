#nullable enable
using Crm.V1;
using Microsoft.EntityFrameworkCore;

namespace Honu.OData.Sample.EfCore.Data;

/// <summary>
/// Initial data of the V1 database (connection string "V1", model in Models/V1 from crm.v1.blueprint.yaml).
/// Hand written: it is not in the model folder, so the generator does not overwrite it.
/// </summary>
public static class V1DatabaseInitializer
{
    /// <summary>
    /// Called at startup after <c>EnsureCreated</c>. The caller saves the changes.
    /// </summary>
    /// <param name="db">The generated DbContext of V1 (cast it, or use <c>db.Set&lt;T&gt;()</c>).</param>
    /// <param name="databaseCreated">True when the database was created by this start.</param>
    public static void Seed(DbContext db, bool databaseCreated)
    {
        if (!databaseCreated)
        {
            return;
        }

        var now = DateTime.UtcNow;
        var today = now.Date;

        // tags
        var decisionMaker = new Tag { Name = "Decision maker", Color = "#2E7D32" };
        var technical = new Tag { Name = "Technical", Color = "#1565C0" };
        var newsletter = new Tag { Name = "Newsletter", Color = "#F9A825" };
        var vip = new Tag { Name = "VIP", Color = "#C62828" };

        // companies, three of them with an (owned) address
        var bluewave = new Company
        {
            Name = "Bluewave Logistics", Website = "https://bluewave.example", Industry = "Logistics", CreatedAt = now.AddDays(-120),
            Address = new Address { Street = "Harbour Road 12", City = "Hamburg", Zip = "20457", Country = "DE" },
        };
        var hollis = new Company
        {
            Name = "Hollis & Grant Architects", Website = "https://hollisgrant.example", Industry = "Architecture", CreatedAt = now.AddDays(-90),
            Address = new Address { Street = "Na Poříčí 8", City = "Praha", Zip = "110 00", Country = "CZ" },
        };
        var pinecrest = new Company
        {
            Name = "Pinecrest Dental", Industry = "Healthcare", CreatedAt = now.AddDays(-45),
            Address = new Address { Street = "Elm Street 301", City = "Leeds", Zip = "LS1 4AP", Country = "GB" },
        };
        var orbitline = new Company
        {
            Name = "Orbitline Software", Website = "https://orbitline.example", Industry = "Software", CreatedAt = now.AddDays(-10),
        };

        // contacts
        var anna = new Contact { FirstName = "Anna", LastName = "Schröder", Email = "anna.schroeder@bluewave.example", Phone = "+49 40 555 0101", JobTitle = "Head of Operations", Company = bluewave, CreatedAt = now.AddDays(-118), Tags = { decisionMaker, vip } };
        var lukas = new Contact { FirstName = "Lukas", LastName = "Weber", Email = "lukas.weber@bluewave.example", JobTitle = "IT Manager", Company = bluewave, CreatedAt = now.AddDays(-100), Tags = { technical } };
        var petra = new Contact { FirstName = "Petra", LastName = "Nováková", Email = "petra.novakova@hollisgrant.example", Phone = "+420 222 555 010", JobTitle = "Managing Partner", Company = hollis, CreatedAt = now.AddDays(-88), Tags = { decisionMaker } };
        var tomas = new Contact { FirstName = "Tomáš", LastName = "Dvořák", Email = "tomas.dvorak@hollisgrant.example", JobTitle = "Project Architect", Company = hollis, CreatedAt = now.AddDays(-60), Tags = { technical, newsletter } };
        var emily = new Contact { FirstName = "Emily", LastName = "Clarke", Email = "emily.clarke@pinecrest.example", Phone = "+44 113 555 0199", JobTitle = "Practice Manager", Company = pinecrest, CreatedAt = now.AddDays(-44), Tags = { decisionMaker } };
        var raj = new Contact { FirstName = "Raj", LastName = "Patel", Email = "raj@orbitline.example", JobTitle = "CTO", Company = orbitline, CreatedAt = now.AddDays(-9), Tags = { technical, decisionMaker } };
        var mia = new Contact { FirstName = "Mia", LastName = "Jensen", Email = "mia.jensen@example.com", CreatedAt = now.AddDays(-5), Tags = { newsletter } }; // private person, no company

        // deals
        var fleetTracking = new Deal { Title = "Fleet tracking rollout", Amount = 48_000m, Stage = DealStage.Proposal, ExpectedCloseDate = today.AddDays(30), Company = bluewave, PrimaryContact = anna, CreatedAt = now.AddDays(-60) };
        var warehouseSupport = new Deal { Title = "Warehouse support contract", Amount = 12_500m, Stage = DealStage.Won, ClosedAt = now.AddDays(-20), Company = bluewave, PrimaryContact = lukas, CreatedAt = now.AddDays(-110) };
        var studioLicenses = new Deal { Title = "Design studio licenses", Amount = 9_800m, Stage = DealStage.Qualified, ExpectedCloseDate = today.AddDays(45), Company = hollis, PrimaryContact = petra, CreatedAt = now.AddDays(-30) };
        var bimTraining = new Deal { Title = "BIM training", Amount = 3_200m, Stage = DealStage.Lost, ClosedAt = now.AddDays(-15), Company = hollis, PrimaryContact = tomas, CreatedAt = now.AddDays(-55) };
        var bookingPortal = new Deal { Title = "Patient booking portal", Amount = 21_000m, Stage = DealStage.Lead, ExpectedCloseDate = today.AddDays(90), Company = pinecrest, PrimaryContact = emily, CreatedAt = now.AddDays(-7) };
        var apiPartnership = new Deal { Title = "API partnership", Amount = 60_000m, Stage = DealStage.Qualified, ExpectedCloseDate = today.AddDays(60), Company = orbitline, PrimaryContact = raj, CreatedAt = now.AddDays(-8) };

        db.AddRange(decisionMaker, technical, newsletter, vip);
        db.AddRange(bluewave, hollis, pinecrest, orbitline);
        db.AddRange(anna, lukas, petra, tomas, emily, raj, mia);
        db.AddRange(fleetTracking, warehouseSupport, studioLicenses, bimTraining, bookingPortal, apiPartnership);

        // activities: calls and meetings, one entity set
        db.AddRange(
            new Call { Subject = "Intro call", Direction = CallDirection.Outbound, DurationMinutes = 25, CompletedAt = now.AddDays(-58), Deal = fleetTracking, Contact = anna },
            new Meeting { Subject = "Fleet tracking demo", StartsAt = today.AddDays(-40).AddHours(10), EndsAt = today.AddDays(-40).AddHours(11.5), Location = "Bluewave HQ, Hamburg", CompletedAt = now.AddDays(-40), Deal = fleetTracking, Contact = anna },
            new Call { Subject = "Follow up on the proposal", Direction = CallDirection.Outbound, DueAt = today.AddDays(2).AddHours(9), Deal = fleetTracking, Contact = anna, Notes = "Ask about the number of vehicles in phase 2." },
            new Call { Subject = "Support renewal question", Direction = CallDirection.Inbound, DurationMinutes = 10, CompletedAt = now.AddDays(-3), Contact = lukas },
            new Meeting { Subject = "Licensing workshop", StartsAt = today.AddDays(5).AddHours(13), EndsAt = today.AddDays(5).AddHours(15), Location = "Online", DueAt = today.AddDays(5).AddHours(13), Deal = studioLicenses, Contact = petra },
            new Call { Subject = "Why we lost the training", Direction = CallDirection.Outbound, DurationMinutes = 15, CompletedAt = now.AddDays(-14), Deal = bimTraining, Contact = tomas, Notes = "Price; they went with a local provider." },
            new Call { Subject = "Discovery call", Direction = CallDirection.Inbound, DueAt = today.AddDays(1).AddHours(14), Deal = bookingPortal, Contact = emily },
            new Meeting { Subject = "Technical deep dive", StartsAt = today.AddDays(-2).AddHours(9), EndsAt = today.AddDays(-2).AddHours(10), Location = "Online", CompletedAt = now.AddDays(-2), Deal = apiPartnership, Contact = raj });
    }
}
