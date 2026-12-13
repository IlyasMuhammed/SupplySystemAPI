using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Services;
using SMS.Modules.Material.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;

namespace SMS.Modules.Material.Tests;

/// <summary>Production and service issues take stock out through <see cref="MaterialStockMovements"/>.</summary>
public class ExpiredStockIssueTests
{
    [Fact]
    public async Task An_issue_takes_unexpired_stock_and_refuses_when_only_expired_is_left()
    {
        var org = Guid.NewGuid();
        var inv = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new StaticTenantContext { OrganizationId = org });
        var warehouse = new SMS.Modules.Inventory.Domain.Warehouse { Uuid = Guid.NewGuid(), Code = "MAIN", Name = "Main", IsActive = true };
        var product = new Product { Uuid = Guid.NewGuid(), Name = "Glue", Sku = "GLUE", IsActive = true, IsBatchTracked = true };
        inv.AddRange(warehouse, product);
        await inv.SaveChangesAsync();
        var variant = new ProductVariant { Uuid = Guid.NewGuid(), ProductId = product.Id, Sku = "GLUE-1", VariantName = "Default", IsActive = true };
        inv.ProductVariants.Add(variant);
        await inv.SaveChangesAsync();
        var expired = new InventoryItem { VariantId = variant.Id, WarehouseId = warehouse.Id, BatchNumber = "B-OLD", ExpiryDate = DateTime.UtcNow.Date.AddDays(-3), QtyOnHand = 5m };
        var good    = new InventoryItem { VariantId = variant.Id, WarehouseId = warehouse.Id, BatchNumber = "B-GOOD", ExpiryDate = DateTime.UtcNow.Date.AddDays(30), QtyOnHand = 3m };
        inv.InventoryItems.AddRange(expired, good);
        await inv.SaveChangesAsync();
        var ledger = new InventoryLedgerService(inv, NullLogger<InventoryLedgerService>.Instance);
        var reference = new MaterialStockMovements.Reference("PRODUCTION_ISSUE", "PRODUCTION_ISSUE", Guid.NewGuid(), "PI-1", 1);

        await MaterialStockMovements.DeductOnHandAsync(inv, ledger, variant.Uuid, warehouse.Uuid, 2m, reference, "issue", default);
        await inv.SaveChangesAsync();
        var tooMuch = () => MaterialStockMovements.DeductOnHandAsync(inv, ledger, variant.Uuid, warehouse.Uuid, 2m, reference, "issue", default);

        expired.QtyOnHand.Should().Be(5m, "expired stock is never issued");
        good.QtyOnHand.Should().Be(1m);
        await tooMuch.Should().ThrowAsync<BadRequestException>();
    }
}
