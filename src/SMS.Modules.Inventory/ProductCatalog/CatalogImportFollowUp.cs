using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Integration;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;

namespace SMS.Modules.Inventory.ProductCatalog;

/// <summary>A51 — what a single product create does inline, done for a batch of imported products in the background.</summary>
public interface ICatalogImportFollowUp
{
    Task RunAsync(Guid organizationId, int[] productIds);
}

internal sealed class CatalogImportFollowUp : ICatalogImportFollowUp
{
    private readonly IServiceScopeFactory _scopes;

    public CatalogImportFollowUp(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task RunAsync(Guid organizationId, int[] productIds)
    {
        using var tenant = TenantOverrideScope.Begin(organizationId);
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var index = scope.ServiceProvider.GetRequiredService<IProductSearchIndexService>();

        var variantIds = await db.ProductVariants.IgnoreQueryFilters()
            .Where(v => v.OrganizationId == organizationId && productIds.Contains(v.ProductId))
            .Select(v => v.Id).ToListAsync();
        foreach (var variantId in variantIds) await index.RebuildForVariantAsync(variantId);

        // Never throws; anything missed is offered again by the hourly reconciliation.
        if (scope.ServiceProvider.GetService<VariantQuickBooksPublisher>() is { } quickBooks)
            foreach (var productId in productIds) await quickBooks.PublishProductAsync(productId);
    }
}
