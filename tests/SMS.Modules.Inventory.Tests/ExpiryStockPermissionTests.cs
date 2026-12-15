using System.Reflection;
using FluentAssertions;
using SMS.Modules.Inventory.Controllers;
using SMS.Shared.Authorization;
using Xunit;

namespace SMS.Modules.Inventory.Tests;

// The shelf batches are stock levels: the stock view, or the permissions that open the supplier return pages that ask for them.
public class ExpiryStockPermissionTests
{
    [Fact]
    public void The_shelf_batches_need_the_stock_view_or_a_supplier_return_permission()
    {
        var attr = typeof(ExpiryStockController).GetMethod(nameof(ExpiryStockController.Batches))!
            .GetCustomAttribute<RequirePermissionAttribute>();

        attr.Should().NotBeNull("the endpoint must not be open to every signed-in user");
        attr!.AnyOf.Should().BeEquivalentTo(new[]
        {
            PermissionCodes.INVENTORY_VIEW, PermissionCodes.GOODS_RECEIVE, PermissionCodes.WAREHOUSE_TRANSFER
        });
    }
}
