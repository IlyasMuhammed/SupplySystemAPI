using FluentAssertions;
using SMS.Modules.Pos.Domain;
using SMS.Modules.Pos.Models;
using SMS.Modules.Pos.Services;
using Xunit;
using static SMS.Modules.Pos.Tests.PosHarness;

namespace SMS.Modules.Pos.Tests;

/// <summary>GET api/pos/dashboard — today's takings, the last seven days and the cash in open shifts.</summary>
public class PosDashboardTests
{
    private static readonly PosCaller Owner = Caller(Admin, PosPermissions.OrderView, PosPermissions.ShiftView);

    private static async Task<(PosHarness H, PosDashboardService Service, Func<int, string, decimal, string, PosOrder> Order)> SetupAsync()
    {
        var h = new PosHarness();
        await h.OpenShiftAsync();
        var store = h.Db.Stores.Single();
        var shift = h.Db.Shifts.Single();
        var today = PosClock.BusinessDate(store, h.Read.UtcNow);
        var n = 0;
        PosOrder Order(int daysAgo, string type, decimal total, string status)
        {
            var o = new PosOrder
            {
                OrganizationId = store.OrganizationId, OrderNumber = $"T-{++n}", LocalId = $"t-{n}", OrderType = type, Status = status, StoreId = store.Id,
                TerminalId = shift.TerminalId, ShiftId = shift.Id, CashierUserId = Cashier, GrandTotal = total, BusinessDate = today.AddDays(-daysAgo)
            };
            h.Db.Orders.Add(o);
            return o;
        }
        return (h, new PosDashboardService(h.Db, h.Read), Order);
    }

    [Fact]
    public async Task Today_is_sales_less_refunds_and_leaves_voided_bills_out()
    {
        var (h, service, order) = await SetupAsync();
        order(0, PosOrderType.Sale, 100m, PosOrderStatus.Completed);
        order(0, PosOrderType.Sale, 50m, PosOrderStatus.PartiallyReturned);
        order(0, PosOrderType.Sale, 999m, PosOrderStatus.Voided);
        order(0, PosOrderType.Return, 20m, PosOrderStatus.Completed);
        await h.Db.SaveChangesAsync();

        var today = (await service.GetAsync(Owner)).Today!;
        (today.NetTotal, today.BillCount, today.ReturnCount).Should().Be((130m, 2, 1));
    }

    [Fact]
    public async Task The_last_seven_days_run_oldest_first_and_older_bills_are_left_out()
    {
        var (h, service, order) = await SetupAsync();
        order(0, PosOrderType.Sale, 10m, PosOrderStatus.Completed);
        order(6, PosOrderType.Sale, 70m, PosOrderStatus.Completed);
        order(7, PosOrderType.Sale, 500m, PosOrderStatus.Completed);
        await h.Db.SaveChangesAsync();

        var result = await service.GetAsync(Owner);
        result.LastDays!.Select(d => d.NetTotal).Should().Equal(70m, 0m, 0m, 0m, 0m, 0m, 10m);
        result.LastDays!.Select(d => d.Date).Should().BeInAscendingOrder();
        result.LastDays![^1].Date.Should().Be(result.Today!.Date);
    }

    [Fact]
    public async Task An_exchange_counts_what_it_brought_in()
    {
        var (h, service, order) = await SetupAsync();
        var x = order(0, PosOrderType.Exchange, 80m, PosOrderStatus.Completed);
        x.RestockingFeeAmount = 5m;
        foreach (var (qty, total) in new[] { (-1m, -40m), (1m, 100m) })
            x.Lines.Add(new PosOrderLine { OrganizationId = x.OrganizationId, Quantity = qty, LineTotal = total });
        await h.Db.SaveChangesAsync();

        (await service.GetAsync(Owner)).Today!.NetTotal.Should().Be(65m);
    }

    [Fact]
    public async Task Each_part_needs_its_own_permission()
    {
        var (h, service, _) = await SetupAsync();
        var sales = await service.GetAsync(Caller(Admin, PosPermissions.OrderView));
        (sales.Today is null, sales.OpenShifts is null).Should().Be((false, true));
        var cash = await service.GetAsync(Caller(Admin, PosPermissions.ShiftView));
        (cash.Today is null, cash.LastDays is null).Should().Be((true, true));
        cash.OpenShifts.Should().ContainSingle().Which.ExpectedCash.Should().Be(h.Db.Shifts.Single().ExpectedCashClosing);
    }
}
