using System.Net;
using FluentAssertions;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.Onboarding;
using SMS.Integration.Tests.SalesPreOrder;
using SMS.Integration.Tests.SapAlignment;
using Xunit;

namespace SMS.Integration.Tests.BulkStock;

/// <summary>
/// Bulk stock entry through the real host on LocalDB: the draft is open to stock adjusters, posting needs its own permission,
/// the post moves the stock and sets price and reorder level once, and the Excel template / upload round trip fills the draft.
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~BulkStock.BulkStockEntryE2ETests</c>.</para>
/// </summary>
public sealed class BulkStockEntryE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private const string Url = "/api/bulk-stock-entries";
    private readonly SapKit _root;
    private readonly SapWebApplicationFactory _f;

    public BulkStockEntryE2ETests(SapWebApplicationFactory factory)
    {
        _f = factory;
        _f.ShouldBeOnLocalDb();
        _root = new SapKit(factory, "BSE");
    }

    private static object Draft(Guid warehouse, params object[] lines) => new { WarehouseUuid = warehouse, Notes = "e2e", Lines = lines };

    [Fact]
    public async Task Drafting_needs_stock_adjust_posting_needs_its_own_permission_and_each_call_is_gated()
    {
        var o = await _root.NewOrgAsync("BSP");
        var k = o.K;
        var wh = await k.CreateWarehouseAsync();
        var p = await k.CreateProductAsync("Bulk perm", 3m, 6m);

        var viewer = await k.LoginWithPermissionsAsync("viewer", "INVENTORY_VIEW");
        var drafter = await k.LoginWithPermissionsAsync("drafter", "STOCK_ADJUST");
        var poster = await k.LoginWithPermissionsAsync("poster", "STOCK_BULK_ENTRY_POST");

        (await k.Get($"{Url}/grid", viewer)).Status.Should().Be(HttpStatusCode.Forbidden, "a viewer cannot open the grid");
        (await k.Get($"{Url}/template", viewer)).Status.Should().Be(HttpStatusCode.Forbidden, "nor download the template");
        (await k.Post(Url, Draft(wh.Uuid), viewer)).Status.Should().Be(HttpStatusCode.Forbidden, "nor save a draft");

        (await k.Get($"{Url}/grid", drafter)).Status.Should().Be(HttpStatusCode.OK);
        var draft = await k.Ok(k.Post(Url, Draft(wh.Uuid, new { VariantUuid = p.VariantUuid, Quantity = 5, UnitCost = 3 }), drafter), "drafter saves");
        var uuid = draft.G("uuid");

        (await k.Post($"{Url}/{uuid}/post", null, drafter)).Status.Should().Be(HttpStatusCode.Forbidden, "saving a draft is not the right to post it");
        (await k.Post($"{Url}/{uuid}/post", null, viewer)).Status.Should().Be(HttpStatusCode.Forbidden, "a viewer neither");
        (await k.Get($"{Url}/{uuid}", drafter)).Status.Should().Be(HttpStatusCode.OK);

        (await k.Post($"{Url}/{uuid}/post", null, poster)).Status.Should().Be(HttpStatusCode.OK, "the post permission is enough to post");
    }

    [Fact]
    public async Task Post_puts_the_stock_in_sets_price_and_reorder_level_and_cannot_be_repeated()
    {
        var o = await _root.NewOrgAsync("BSF");
        var k = o.K;
        var wh = await k.CreateWarehouseAsync();
        var p = await k.CreateProductAsync("Bulk flow", 3m, 6m);

        var grid = await k.Ok(k.Get($"{Url}/grid?search={Uri.EscapeDataString(p.Name)}&zeroStockOnly=true"), "grid");
        grid.P("items").Items().Should().ContainSingle(i => i.G("variantUuid") == p.VariantUuid, "a fresh product has no stock");

        var draft = await k.Ok(k.Post(Url, Draft(wh.Uuid, new { VariantUuid = p.VariantUuid, Quantity = 40, UnitCost = 3.5, SellingPrice = 8, ReorderLevel = 15 })), "save draft");
        draft.A("issues").Should().BeEmpty();

        var result = await k.Ok(k.Post($"{Url}/{draft.G("uuid")}/post"), "post");
        result.I("stockLines").Should().Be(1);
        result.I("productsUpdated").Should().Be(1);

        var summary = await k.Ok(k.Get($"/api/products/{p.ProductId}/stock-summary"), "stock summary");
        summary.D("totalOnHand").Should().Be(40m);
        var detail = await k.Ok(k.Get($"/api/products/{p.ProductId}"), "product");
        var variant = detail.A("variants").Single();
        variant.D("sellingPrice").Should().Be(8m);
        variant.D("reorderPoint").Should().Be(15m);

        (await _f.CountAsync("SELECT COUNT(*) FROM inventory.InventoryLedgerEntries WHERE TransactionType = 'BULK_STOCK_ENTRY' AND ReferenceId = @r",
            ("@r", draft.G("uuid")))).Should().Be(1);

        (await k.Post($"{Url}/{draft.G("uuid")}/post")).Status.Should().Be(HttpStatusCode.Conflict, "a posted entry is final");
        (await k.Put($"{Url}/{draft.G("uuid")}", Draft(wh.Uuid), null)).Status.Should().Be(HttpStatusCode.Conflict);
        (await k.Ok(k.Get($"/api/products/{p.ProductId}/stock-summary"), "again")).D("totalOnHand").Should().Be(40m);

        var zero = await k.Ok(k.Get($"{Url}/grid?search={Uri.EscapeDataString(p.Name)}&zeroStockOnly=true"), "zero grid");
        zero.P("items").Items().Should().BeEmpty("it holds stock now");
    }
}
