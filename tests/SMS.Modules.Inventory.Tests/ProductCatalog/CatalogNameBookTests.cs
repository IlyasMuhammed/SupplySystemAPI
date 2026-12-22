using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.ProductCatalog;
using SMS.Shared.Common;
using Xunit;

namespace SMS.Modules.Inventory.Tests.ProductCatalog;

/// <summary>Two different medicines may share a name; the same one never arrives twice.</summary>
public class CatalogNameBookTests
{
    private static CatalogProduct Medicine(string name, string? strength, string? form = "Tablet", string? maker = "GSK") => new()
    {
        Name = name, Manufacturer = maker, Pharma = new CatalogProductPharmaDetail { GenericName = "Paracetamol", Strength = strength, DosageForm = form }
    };

    private static async Task<CatalogNameBook> BookAsync(params Product[] products)
    {
        var org = Guid.NewGuid();
        var db = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,
            new StaticTenantContext { OrganizationId = org });
        foreach (var p in products)
        {
            p.Uuid = Guid.NewGuid(); p.OrganizationId = org; p.IsActive = true; p.Sku = Guid.NewGuid().ToString("N")[..10];
            if (p.Pharma is not null) p.Pharma.OrganizationId = org;
            db.Products.Add(p);
        }
        await db.SaveChangesAsync();
        return await CatalogNameBook.LoadAsync(db, org, CancellationToken.None);
    }

    [Fact]
    public async Task Medicines_that_differ_get_their_difference_in_the_name()
    {
        var book = await BookAsync();
        book.Take(Medicine("Panadol", "500 mg")).Should().Be("Panadol");
        book.CanTake(Medicine("panadol", "250 mg")).Should().BeTrue();
        book.Take(Medicine("Panadol", "250 mg")).Should().Be("Panadol 250 mg");
        book.Take(Medicine("Panadol", "250 mg", "Syrup")).Should().Be("Panadol 250 mg Syrup");
        book.Take(Medicine("Panadol", "250 mg", "Syrup", "Haleon")).Should().Be("Panadol 250 mg Syrup (Haleon)");
        book.Take(Medicine("Brufen 200mg", "200 mg")).Should().Be("Brufen 200mg");
        book.Take(Medicine("Brufen 200mg", "200 mg", "Gel")).Should().Be("Brufen 200mg Gel", "the strength is in the name already");
    }

    [Fact]
    public async Task The_same_medicine_or_a_name_held_by_something_undescribed_is_refused()
    {
        var book = await BookAsync(
            new Product { Name = "Panadol", Brand = "GSK", Pharma = new ProductPharmaDetail { Strength = "500mg", DosageForm = "tablet" } },
            new Product { Name = "Gauze" });
        book.Take(Medicine("PANADOL", "500 mg")).Should().BeNull();
        book.Take(Medicine("Gauze", "10 cm")).Should().BeNull();
        book.Take(new CatalogProduct { Name = "Gauze" }).Should().BeNull();
        book.Take(Medicine("Panadol", "250 mg")).Should().Be("Panadol 250 mg");
        book.Take(Medicine("Panadol", "250 mg")).Should().BeNull("it was just taken by the same medicine");
    }
}
