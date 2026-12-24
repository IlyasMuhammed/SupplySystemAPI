namespace SMS.Modules.Pos.Models;

/// <summary>GET api/pos/dashboard. A section is null when the caller may not see it.</summary>
public class PosDashboardModel
{
    public string?                        CurrencyCode { get; set; }
    /// <summary>POS_ORDER_VIEW.</summary>
    public PosDashboardDayModel?          Today        { get; set; }
    /// <summary>POS_ORDER_VIEW. Seven days, oldest first; the last one is today.</summary>
    public List<PosDashboardDayModel>?    LastDays     { get; set; }
    /// <summary>POS_SHIFT_VIEW.</summary>
    public List<PosDashboardShiftModel>?  OpenShifts   { get; set; }
}

public class PosDashboardDayModel
{
    /// <summary>The store's own calendar day.</summary>
    public DateTime Date        { get; set; }
    /// <summary>Sales less refunds.</summary>
    public decimal  NetTotal    { get; set; }
    public int      BillCount   { get; set; }
    public int      ReturnCount { get; set; }
}

public class PosDashboardShiftModel
{
    public Guid     Uuid         { get; set; }
    public string   ShiftNumber  { get; set; } = string.Empty;
    public string   StoreName    { get; set; } = string.Empty;
    public string   TerminalName { get; set; } = string.Empty;
    public string   OpenedByName { get; set; } = string.Empty;
    public DateTime OpenedAt     { get; set; }
    /// <summary>What the drawer should hold now.</summary>
    public decimal  ExpectedCash { get; set; }
}
