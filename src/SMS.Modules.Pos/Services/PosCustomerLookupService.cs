using SMS.Modules.Pos.Models;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;

namespace SMS.Modules.Pos.Services;

/// <summary>
/// Till customer lookup by phone and quick-add (name + phone). Customers are the Suppliers module's; this only maps them to the
/// shape a terminal caches (<see cref="PosSyncCustomerModel"/>). A customer created here has no credit and can be used at once.
/// </summary>
public interface IPosCustomerLookupService
{
    Task<PosSyncCustomerModel?> FindByPhoneAsync(string phone, CancellationToken ct = default);
    Task<PosQuickAddCustomerModel> QuickAddAsync(PosQuickAddCustomerRequest request, int userId, CancellationToken ct = default);
}

public class PosQuickAddCustomerRequest
{
    public string? Name  { get; set; }
    public string? Phone { get; set; }
}

public class PosQuickAddCustomerModel
{
    public PosSyncCustomerModel Customer { get; set; } = new();
    /// <summary>False when that phone already belonged to a customer, who is returned instead of a duplicate.</summary>
    public bool Created { get; set; }
}

internal sealed class PosCustomerLookupService : IPosCustomerLookupService
{
    private readonly ITenantContext _tenant;
    private readonly IPosCustomerQuickAdd? _quickAdd;

    public PosCustomerLookupService(ITenantContext tenant, IPosCustomerQuickAdd? quickAdd = null)
    {
        _tenant = tenant;
        _quickAdd = quickAdd;
    }

    private Guid Org => _tenant.OrganizationId;

    private IPosCustomerQuickAdd Source => _quickAdd ?? throw new BadRequestException("Customers are not available on this server.");

    public async Task<PosSyncCustomerModel?> FindByPhoneAsync(string phone, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var c = await Source.FindByPhoneAsync(Org, phone, ct);
        return c is null ? null : Map(c);
    }

    public async Task<PosQuickAddCustomerModel> QuickAddAsync(PosQuickAddCustomerRequest request, int userId, CancellationToken ct = default)
    {
        var r = await Source.FindOrCreateAsync(Org, request?.Name ?? string.Empty, request?.Phone ?? string.Empty, userId, ct);
        return new PosQuickAddCustomerModel { Customer = Map(r.Customer), Created = r.Created };
    }

    /// <summary>A brand-new or just-found customer has no POS credit settings and no balance of note.</summary>
    private static PosSyncCustomerModel Map(PosCustomer c) => new()
    {
        Uuid = c.Uuid, Code = c.Code, Name = c.Name, CustomerType = c.CustomerType, Phone = c.Phone, Mobile = c.Mobile, Email = c.Email,
        CreditLimit = c.CreditLimit, Balance = 0m, IsActive = c.IsActive, IsSystem = c.IsSystem, AllowPosCredit = false,
        RequiresIdForCredit = false, ModifiedAt = c.ModifiedAt
    };
}
