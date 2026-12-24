using FluentAssertions;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SMS.Modules.Demand.Data;
using SMS.Modules.Demand.Domain;
using SMS.Modules.Demand.Services;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Models;
using SMS.Modules.Inventory.Services;
using SMS.Modules.Warehouse.Data;
using SMS.Modules.Warehouse.Events;
using SMS.Modules.Warehouse.Models;
using SMS.Modules.Warehouse.Repositories;
using SMS.Modules.Warehouse.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.WorkflowEngine.Models;
using SMS.WorkflowEngine.Services;
using Xunit;
using StockRoom = SMS.Modules.Inventory.Domain.Warehouse;

namespace SMS.Modules.Warehouse.Tests;

/// <summary>Receive Stock — goods entered from the supplier's bill in one step, with or without a purchase order.</summary>
public class ReceiveStockTests
{
    private sealed class Ledger : IInventoryLedgerService
    {
        public List<LedgerEntryCommand> Entries { get; } = [];
        public Task CreateEntryAsync(LedgerEntryCommand command, IDbContextTransaction? transaction = null) { Entries.Add(command); return Task.CompletedTask; }
        public Task<decimal> GetCurrentBalanceAsync(int productId, int warehouseId) => Task.FromResult(0m);
        public Task<LedgerPagedResult> GetLedgerAsync(LedgerFilterDto filter) => Task.FromResult(new LedgerPagedResult());
    }

    private sealed class Numbers : IDocumentNumberGenerator
    {
        private int _n;
        public Task<string> NextAsync(string prefix, DateTime? utcNow = null, Guid? organizationId = null, CancellationToken ct = default) => Task.FromResult($"{prefix}-2026-{++_n:D5}");
    }

    /// <summary>Whether the organization has an approval workflow; without one the engine reports it as the real one does.</summary>
    private sealed class World
    {
        public required WarehouseDbContext Wh;
        public required DemandDbContext Demand;
        public required InventoryDbContext Inv;
        public required ReceiveStockService Service;
        public required Ledger Ledger;
        public required List<(Guid Trace, string Type)> History;
        public Guid Supplier = Guid.NewGuid();
        public Guid Shop = Guid.NewGuid();
        public ProductVariant Panadol = null!, Risek = null!;

        public ReceiveStockRequest Bill(decimal total, params ReceiveStockLine[] lines) => new()
        {
            Uuid = Guid.NewGuid(), Finish = true, SupplierId = Supplier, SupplierName = "Example Distributor", BillNumber = "INV-1", BillTotal = total,
            WarehouseUuid = Shop, ReceivedAt = new DateTime(2026, 12, 25, 8, 0, 0, DateTimeKind.Utc), VehicleNo = "LES-4821", DriverName = "Aslam",
            Notes = "1 carton wet", DeliveryNoteNo = "DN-1", Lines = [.. lines]
        };

        public static ReceiveStockLine Line(ProductVariant v, decimal qty, decimal price, string batch = "B1", decimal free = 0m) => new()
        {
            VariantUuid = v.Uuid, Description = v.VariantName, Unit = "PACK", BatchNumber = batch, ExpiryDate = new DateTime(2028, 8, 31), Quantity = qty, Price = price, Free = free
        };

        public PurchaseOrder Order(params (ProductVariant V, decimal Qty, decimal Price)[] lines)
        {
            var po = new PurchaseOrder
            {
                UUID = Guid.NewGuid(), PoNumber = "PO-2026-0101", SupplierId = Supplier, SupplierName = "Example Distributor", Status = "SENT", IsActive = true,
                DeliveryWarehouseId = Shop, CreatedBy = 1, CreatedDate = DateTime.UtcNow
            };
            foreach (var (v, qty, price) in lines)
                po.Lines.Add(new PurchaseOrderLine
                {
                    UUID = Guid.NewGuid(), LineNo = po.Lines.Count + 1, VariantUuid = v.Uuid, ItemDescription = v.VariantName, UnitOfMeasure = "PACK",
                    Quantity = qty, UnitPrice = price, LineTotal = qty * price, RequiresInspection = false
                });
            po.TotalAmount = po.Lines.Sum(l => l.LineTotal);
            Demand.PurchaseOrders.Add(po);
            Demand.SaveChanges();
            return po;
        }

        public decimal OnHand(ProductVariant v, string batch) => Inv.InventoryItems.Where(i => i.VariantId == v.Id && i.BatchNumber == batch).Sum(i => i.QtyOnHand);
    }

    private static World New(bool audit = false)
    {
        var name = Guid.NewGuid().ToString();
        var tenant = new StaticTenantContext();
        var demand = new DemandDbContext(new DbContextOptionsBuilder<DemandDbContext>().UseInMemoryDatabase(name).Options, tenant);
        var inv = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseInMemoryDatabase(name)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, tenant);
        var wh = new WarehouseDbContext(new DbContextOptionsBuilder<WarehouseDbContext>().UseInMemoryDatabase(name).Options, tenant);

        var ledger = new Ledger();
        var handler = new GrnStatusHandler(wh, demand, inv, new EfGrnInventoryPoster(inv, ledger), [new CapturingGrnEventPublisher()], NullLogger<GrnStatusHandler>.Instance);
        var status = new Mock<IDocumentStatusService>();
        status.Setup(s => s.UpdateStatusAsync("GRN", It.IsAny<Guid>(), It.IsAny<string>())).Returns((string _, Guid id, string to) => handler.UpdateStatusAsync(id, to));
        var workflow = new Mock<IWorkflowActionService>();
        workflow.Setup(w => w.SubmitAsync(It.IsAny<SubmitDocumentCommand>())).Returns(async (SubmitDocumentCommand c) =>
        {
            if (!audit) throw new WorkflowNotFoundException("none");
            await handler.UpdateStatusAsync(c.DocumentId, "PENDING");
            return Guid.NewGuid();
        });
        var grns = new GrnService(new GrnRepository(wh, demand, inv), workflow.Object, status.Object, new Mock<IBackgroundJobClient>().Object);
        var history = new List<(Guid Trace, string Type)>();
        var jobs = new Mock<IBackgroundJobClient>();
        jobs.Setup(j => j.Create(It.IsAny<Hangfire.Common.Job>(), It.IsAny<Hangfire.States.IState>())).Returns("1")
            .Callback((Hangfire.Common.Job j, Hangfire.States.IState _) => history.Add(((Guid)j.Args[0], ((TimelineEvent)j.Args[1]).EventType)));
        var service = new ReceiveStockService(wh, demand, inv, new ReceiptPurchaseOrders(demand, new Numbers(), new PurchaseOrderLineFactory(null!)), grns, Mock.Of<IAuditService>(), jobs.Object);

        var w = new World { Wh = wh, Demand = demand, Inv = inv, Service = service, Ledger = ledger, History = history };
        ProductVariant Item(string n, decimal price, decimal sale, decimal? mrp)
        {
            var p = new Product { Name = n, Sku = n[..3], UomCode = "PACK", IsBatchTracked = true, IsActive = true };
            var v = new ProductVariant { Sku = n[..3] + "-1", VariantName = n, IsDefault = true, IsActive = true, PurchasePrice = price, SellingPrice = sale, Mrp = mrp, Product = p };
            p.Variants.Add(v);
            inv.Products.Add(p);
            return v;
        }
        w.Panadol = Item("Panadol 500mg", 600m, 700m, 730m);
        w.Risek   = Item("Risek 20mg", 395m, 480m, null);
        inv.Warehouses.Add(new StockRoom { Uuid = w.Shop, Name = "Main shop", Code = "WH-01", IsActive = true });
        inv.SaveChanges();
        return w;
    }

    [Fact]
    public async Task A_bill_without_an_order_goes_straight_into_stock_and_gets_an_order_of_its_own()
    {
        var w = New();
        var line = World.Line(w.Panadol, 40m, 620m, "P4471", free: 4m);
        line.SalePrice = 730m;

        var result = await w.Service.SaveAsync(w.Bill(24_800m, line), 1);

        result.Status.Should().Be("APPROVED");
        w.OnHand(w.Panadol, "P4471").Should().Be(44m);
        var po = w.Demand.PurchaseOrders.Include(p => p.Lines).Single();
        (po.Source, po.Status, po.TotalAmount).Should().Be((PurchaseOrderSources.Direct, "RECEIVED", 24_800m));
        var grn = w.Wh.Grns.Include(g => g.Lines).Single();
        grn.PoUuid.Should().Be(po.UUID);
        (grn.VehicleNo, grn.DriverName, grn.Notes, grn.DeliveryNoteNo, grn.InvoiceNo).Should().Be(("LES-4821", "Aslam", "1 carton wet", "DN-1", "INV-1"));
        grn.Lines.Single().PoLineUuid.Should().Be(po.Lines.Single().UUID);
        // Paid for 40, 44 on the shelf.
        w.Inv.InventoryItems.Single().UnitCost.Should().Be(563.6364m);
        var v = w.Inv.ProductVariants.Single(x => x.Uuid == w.Panadol.Uuid);
        (v.LastPurchasePrice, v.SellingPrice).Should().Be((620m, 730m));
    }

    [Fact]
    public async Task With_an_audit_nothing_enters_stock_until_it_is_approved()
    {
        var w = New(audit: true);
        var result = await w.Service.SaveAsync(w.Bill(620m, World.Line(w.Panadol, 1m, 620m)), 1);
        result.Status.Should().Be("PENDING_APPROVAL");
        w.Inv.InventoryItems.Should().BeEmpty();
        w.Inv.ProductVariants.Single(x => x.Uuid == w.Panadol.Uuid).SellingPrice.Should().Be(700m);
    }

    [Fact]
    public async Task An_order_line_can_arrive_as_two_batches_with_an_extra_item_on_the_same_bill()
    {
        var w = New();
        var po = w.Order((w.Panadol, 40m, 620m));
        var a = World.Line(w.Panadol, 30m, 620m, "A"); a.PoLineUuid = po.Lines.Single().UUID;
        var b = World.Line(w.Panadol, 10m, 620m, "B"); b.PoLineUuid = po.Lines.Single().UUID;
        var req = w.Bill(40m * 620m + 5m * 400m, a, b, World.Line(w.Risek, 5m, 400m, "R"));
        req.PoUuid = po.UUID;

        (await w.Service.SaveAsync(req, 1)).Status.Should().Be("APPROVED");

        (w.OnHand(w.Panadol, "A"), w.OnHand(w.Panadol, "B"), w.OnHand(w.Risek, "R")).Should().Be((30m, 10m, 5m));
        var saved = w.Demand.PurchaseOrders.Include(p => p.Lines).Single();
        (saved.Status, saved.Lines.Count, saved.TotalAmount).Should().Be(("RECEIVED", 2, 26_800m));
        w.Wh.Grns.Single().IsPartialReceipt.Should().BeFalse();
    }

    [Fact]
    public async Task The_receipt_joins_its_orders_history_and_a_bill_alone_starts_one()
    {
        var w = New();
        var po = w.Order((w.Panadol, 10m, 620m));
        po.TraceId = Guid.NewGuid();
        await w.Demand.SaveChangesAsync();
        var line = World.Line(w.Panadol, 10m, 620m); line.PoLineUuid = po.Lines.Single().UUID;
        var req = w.Bill(6_200m, line);
        // Saved before the order was chosen, then finished with it.
        (req.Finish, line.PoLineUuid) = (false, null);
        await w.Service.SaveAsync(req, 1);
        w.History.Should().BeEmpty();
        (req.Finish, req.PoUuid, line.PoLineUuid) = (true, po.UUID, po.Lines.Single().UUID);
        await w.Service.SaveAsync(req, 1);
        w.History.Should().Equal((po.TraceId, "GRN_CREATED"));
        w.Wh.Grns.Single().TraceId.Should().Be(po.TraceId);

        w.History.Clear();
        var alone = w.Bill(620m, World.Line(w.Panadol, 1m, 620m));
        alone.BillNumber = "INV-2";
        await w.Service.SaveAsync(alone, 1);
        var direct = w.Demand.PurchaseOrders.Single(p => p.Source == PurchaseOrderSources.Direct);
        w.History.Should().Equal((direct.TraceId, "PO_CREATED"), (direct.TraceId, "GRN_CREATED"));
        w.Wh.Grns.Single(g => g.UUID == alone.Uuid).TraceId.Should().Be(direct.TraceId);
    }

    [Fact]
    public async Task Rejected_goods_stay_out_of_stock_and_need_a_reason()
    {
        var w = New();
        var line = World.Line(w.Panadol, 10m, 620m);
        line.Rejected = 2m;
        await FluentActions.Invoking(() => w.Service.SaveAsync(w.Bill(6_200m, line), 1)).Should().ThrowAsync<UnprocessableEntityException>().WithMessage("*say why 2 was rejected*");

        line.RejectionReason = "Damaged";
        await w.Service.SaveAsync(w.Bill(6_200m, line), 1);
        w.OnHand(w.Panadol, "B1").Should().Be(8m);
        w.Wh.GrnLines.Single().QtyAccepted.Should().Be(8m);
    }

    [Fact]
    public async Task The_lines_must_add_up_to_the_bill_but_a_rounded_rupee_is_let_through()
    {
        var w = New();
        await FluentActions.Invoking(() => w.Service.SaveAsync(w.Bill(7_000m, World.Line(w.Panadol, 10m, 620m)), 1))
            .Should().ThrowAsync<UnprocessableEntityException>().WithMessage("*6,200.00*7,000.00*");
        w.Wh.Grns.Should().BeEmpty();
        (await w.Service.SaveAsync(w.Bill(6_200.40m, World.Line(w.Panadol, 10m, 620m)), 1)).Status.Should().Be("APPROVED");
    }

    [Fact]
    public async Task A_sale_price_above_the_printed_price_is_refused()
    {
        var w = New();
        var line = World.Line(w.Panadol, 1m, 620m);
        line.SalePrice = 731m;
        await FluentActions.Invoking(() => w.Service.SaveAsync(w.Bill(620m, line), 1)).Should().ThrowAsync<UnprocessableEntityException>().WithMessage("*above its MRP*");
    }

    [Fact]
    public async Task More_than_the_order_waits_for_is_refused()
    {
        var w = New();
        var po = w.Order((w.Panadol, 10m, 620m));
        var line = World.Line(w.Panadol, 11m, 620m); line.PoLineUuid = po.Lines.Single().UUID;
        var req = w.Bill(6_820m, line); req.PoUuid = po.UUID;
        await FluentActions.Invoking(() => w.Service.SaveAsync(req, 1)).Should().ThrowAsync<UnprocessableEntityException>().WithMessage("*only 10 still on the order*");
    }

    [Fact]
    public async Task Saved_for_later_keeps_everything_without_checks_an_order_or_stock_and_is_finished_later()
    {
        var w = New();
        var req = w.Bill(0m, World.Line(w.Panadol, 10m, 620m));
        (req.Finish, req.BillNumber, req.BillTotal) = (false, null, null);
        (await w.Service.SaveAsync(req, 1)).Status.Should().Be("DRAFT");
        w.Demand.PurchaseOrders.Should().BeEmpty();
        w.Inv.InventoryItems.Should().BeEmpty();

        var saved = await w.Service.GetSavedAsync(req.Uuid);
        (saved.VehicleNo, saved.DriverName, saved.Notes, saved.Lines.Single().Quantity).Should().Be(("LES-4821", "Aslam", "1 carton wet", 10m));
        saved.Items.Single().Name.Should().Be("Panadol 500mg");

        (saved.Finish, saved.BillNumber, saved.BillTotal) = (true, "INV-9", 6_200m);
        (await w.Service.SaveAsync(saved, 1)).Status.Should().Be("APPROVED");
        w.Wh.Grns.Should().ContainSingle();
        w.OnHand(w.Panadol, "B1").Should().Be(10m);
    }

    [Fact]
    public async Task The_same_receipt_sent_twice_is_received_once_and_the_same_bill_is_asked_about()
    {
        var w = New();
        var req = w.Bill(620m, World.Line(w.Panadol, 1m, 620m));
        var first = await w.Service.SaveAsync(req, 1);
        (await w.Service.SaveAsync(req, 1)).GrnNumber.Should().Be(first.GrnNumber);
        w.OnHand(w.Panadol, "B1").Should().Be(1m);

        var again = w.Bill(620m, World.Line(w.Panadol, 1m, 620m));
        await FluentActions.Invoking(() => w.Service.SaveAsync(again, 1)).Should().ThrowAsync<ConflictException>().WithMessage("*already received*");
        again.SameBillAgain = true;
        (await w.Service.SaveAsync(again, 1)).Status.Should().Be("APPROVED");
    }

    [Fact]
    public async Task Open_orders_of_the_supplier_are_offered_but_not_the_ones_made_for_a_bill()
    {
        var w = New();
        var po = w.Order((w.Panadol, 40m, 620m), (w.Risek, 30m, 410m));
        await w.Service.SaveAsync(w.Bill(620m, World.Line(w.Panadol, 1m, 620m)), 1);

        var orders = await w.Service.OpenOrdersAsync(w.Supplier);
        orders.Should().ContainSingle().Which.Uuid.Should().Be(po.UUID);
        orders[0].QtyWaiting.Should().Be(70m);
        orders[0].Lines.Select(l => l.Item!.Name).Should().Equal("Panadol 500mg", "Risek 20mg");
        (await w.Service.OpenOrdersAsync(Guid.NewGuid())).Should().BeEmpty();
    }

    [Fact]
    public async Task A_new_barcode_is_kept_on_an_item_without_one_and_never_replaces_another()
    {
        var w = New();
        (await w.Service.LinkBarcodeAsync(w.Panadol.Uuid, "896400", default)).Should().BeTrue();
        (await w.Service.FindItemsAsync(null, "896400")).Should().ContainSingle().Which.Name.Should().Be("Panadol 500mg");
        (await w.Service.LinkBarcodeAsync(w.Panadol.Uuid, "111", default)).Should().BeFalse();
        await FluentActions.Invoking(() => w.Service.LinkBarcodeAsync(w.Risek.Uuid, "896400", default)).Should().ThrowAsync<ConflictException>();
    }
}
