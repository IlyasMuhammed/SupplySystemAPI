using Microsoft.AspNetCore.Mvc;
using SMS.Modules.Pos.Models;
using SMS.Modules.Pos.Services;
using SMS.Shared.Authorization;
using SMS.Shared.Common;
using SMS.Shared.Pagination;
using P = SMS.Modules.Pos.Models.PosPermissions;

namespace SMS.Modules.Pos.Controllers;

/// <summary>The counter's numbers on the home dashboard.</summary>
[ApiController]
[Route("api/pos/dashboard")]
[RequiresFeature(ModuleCodes.Pos)]
public class PosDashboardController : ControllerBase
{
    private readonly IPosDashboardService _dashboard;
    public PosDashboardController(IPosDashboardService dashboard) => _dashboard = dashboard;

    [HttpGet]
    [RequirePermission(P.OrderView, P.ShiftView)]
    public async Task<IActionResult> Get(CancellationToken ct) =>
        Ok(ApiResponse<PosDashboardModel>.Ok(await _dashboard.GetAsync(PosCaller.From(User), ct)));
}
