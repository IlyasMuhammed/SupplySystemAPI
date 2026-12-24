using Microsoft.EntityFrameworkCore;
using SMS.Modules.Pos.Data;
using SMS.Modules.Pos.Domain;
using SMS.Modules.Pos.Models;

namespace SMS.Modules.Pos.Services;

public interface IPosDashboardService
{
    /// <summary>The counter's numbers for the home dashboard. A part the caller may not see is null, never zero.</summary>
    Task<PosDashboardModel> GetAsync(PosCaller caller, CancellationToken ct = default);
}

/// <summary>
/// Today's takings, the last seven days and the cash in open shifts, over every store of the organization. Days are each store's own
/// calendar days, and the amounts follow the shift's net total: sales that were not voided, less refunds, a kept restocking fee included.
/// </summary>
internal sealed class PosDashboardService : IPosDashboardService
{
    public const int Days = 7;

    private readonly PosDbContext _db;
    private readonly PosReadModel _read;

    public PosDashboardService(PosDbContext db, PosReadModel read) { _db = db; _read = read; }

    public async Task<PosDashboardModel> GetAsync(PosCaller caller, CancellationToken ct = default)
    {
        var now    = _read.UtcNow;
        var stores = await _db.Stores.AsNoTracking().ToListAsync(ct);
        var today  = stores.ToDictionary(s => s.Id, s => PosClock.BusinessDate(s, now));
        var latest = today.Count > 0 ? today.Values.Max() : now.Date;
        var result = new PosDashboardModel { CurrencyCode = await _read.CurrencyCodeAsync(ct) };

        if (caller.Has(PosPermissions.OrderView))
        {
            var from = (today.Count > 0 ? today.Values.Min() : now.Date).AddDays(1 - Days);
            var orders = await _db.Orders.AsNoTracking()
                .Where(o => o.BusinessDate >= from && o.Status != PosOrderStatus.Voided)
                .GroupBy(o => new { o.StoreId, o.BusinessDate, o.OrderType })
                .Select(g => new { g.Key.StoreId, g.Key.BusinessDate, g.Key.OrderType, Total = g.Sum(o => o.GrandTotal), Count = g.Count() })
                .ToListAsync(ct);
            // An exchange nets the goods taken against those brought back (their lines are negative), plus the fee kept.
            var exchanges = await _db.Orders.AsNoTracking()
                .Where(o => o.BusinessDate >= from && o.Status != PosOrderStatus.Voided && o.OrderType == PosOrderType.Exchange)
                .Select(o => new { o.StoreId, o.BusinessDate, Net = o.Lines.Sum(l => l.LineTotal) + o.RestockingFeeAmount })
                .ToListAsync(ct);

            var days = Enumerable.Range(0, Days).Select(back => new PosDashboardDayModel { Date = latest.AddDays(-back) }).ToList();
            PosDashboardDayModel? Day(int storeId, DateTime date)
            {
                if (!today.TryGetValue(storeId, out var t)) return null;
                var back = (t - date).Days;
                return back is >= 0 and < Days ? days[back] : null;
            }
            foreach (var o in orders)
            {
                if (Day(o.StoreId, o.BusinessDate) is not { } day) continue;
                if (o.OrderType == PosOrderType.Return) { day.NetTotal -= o.Total; day.ReturnCount += o.Count; }
                else
                {
                    day.BillCount += o.Count;
                    if (o.OrderType == PosOrderType.Sale) day.NetTotal += o.Total;
                }
            }
            foreach (var x in exchanges)
                if (Day(x.StoreId, x.BusinessDate) is { } day) day.NetTotal += x.Net;

            result.Today = days[0];
            days.Reverse();
            result.LastDays = days;
        }

        if (caller.Has(PosPermissions.ShiftView))
        {
            var shifts = await _db.Shifts.AsNoTracking().Where(s => PosShiftStatus.Active.Contains(s.Status)).OrderBy(s => s.OpenedAt)
                .Select(s => new { s.Uuid, s.ShiftNumber, Store = s.Store.Name, Terminal = s.Terminal.Name, s.OpenedBy, s.OpenedAt, s.ExpectedCashClosing })
                .ToListAsync(ct);
            await _read.UsersAsync(shifts.Select(s => s.OpenedBy), ct);
            result.OpenShifts = shifts.Select(s => new PosDashboardShiftModel
            {
                Uuid = s.Uuid, ShiftNumber = s.ShiftNumber, StoreName = s.Store, TerminalName = s.Terminal,
                OpenedByName = _read.NameOf(s.OpenedBy), OpenedAt = s.OpenedAt, ExpectedCash = s.ExpectedCashClosing
            }).ToList();
        }
        return result;
    }
}
