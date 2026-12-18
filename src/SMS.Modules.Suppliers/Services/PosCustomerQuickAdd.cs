using Microsoft.EntityFrameworkCore;
using SMS.Modules.Suppliers.Data;
using SMS.Modules.Suppliers.Domain;
using SMS.Modules.Suppliers.Models;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;

namespace SMS.Modules.Suppliers.Services;

/// <summary>
/// Till quick-add (<see cref="IPosCustomerQuickAdd"/>): look a customer up by phone number, or create one from a name and a phone.
/// Phones are compared by their last 10 digits, so 0300-5551001, 03005551001 and +92 300 5551001 are the same number.
/// A new customer is an INDIVIDUAL with no credit; creation goes through <see cref="ICustomerService"/> so codes, publishing to
/// QuickBooks and POS sync behave exactly as for a customer made in the back office.
/// </summary>
internal sealed class PosCustomerQuickAdd : IPosCustomerQuickAdd
{
    private const int MinDigits = 7, CompareDigits = 10, Candidates = 25;

    private readonly SuppliersDbContext _db;
    private readonly ICustomerService _customers;

    public PosCustomerQuickAdd(SuppliersDbContext db, ICustomerService customers)
    {
        _db = db;
        _customers = customers;
    }

    /// <summary>Digits only, last <see cref="CompareDigits"/> of them; null when there are too few to identify a person.</summary>
    internal static string? Key(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.Length < MinDigits) return null;
        return digits.Length > CompareDigits ? digits[^CompareDigits..] : digits;
    }

    public async Task<PosCustomer?> FindByPhoneAsync(Guid organizationId, string phone, CancellationToken ct = default)
    {
        var key = Key(phone);
        if (key is null) return null;

        // The database can only help with a plain substring: the last four digits are contiguous in any usual phone format.
        var tail = key[^4..];
        var rows = await _db.BusinessPartners.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.OrganizationId == organizationId && p.IsCustomer && !p.IsDelete && p.IsActive && !p.IsSystem
                        && ((p.Phone != null && p.Phone.Contains(tail)) || (p.Mobile != null && p.Mobile.Contains(tail))))
            .OrderBy(p => p.Id).Take(Candidates).ToListAsync(ct);

        var hit = rows.FirstOrDefault(p => Key(p.Mobile) == key || Key(p.Phone) == key);
        return hit is null ? null : Map(hit);
    }

    public async Task<PosQuickAddResult> FindOrCreateAsync(Guid organizationId, string name, string phone, int userId, CancellationToken ct = default)
    {
        name = (name ?? string.Empty).Trim();
        phone = (phone ?? string.Empty).Trim();
        if (name.Length == 0) throw new BadRequestException("Name is required.");
        if (Key(phone) is null) throw new BadRequestException("Enter a phone number with at least 7 digits.");

        var existing = await FindByPhoneAsync(organizationId, phone, ct);
        if (existing is not null) return new PosQuickAddResult(existing, false);

        var uuid = await _customers.CreateAsync(new CustomerUpsert
        {
            Name = name, CustomerType = CustomerTypes.Individual, Mobile = phone, CreditLimit = 0m,
            Notes = "Added at the point of sale."
        }, userId, ct);

        var created = await _db.BusinessPartners.IgnoreQueryFilters().AsNoTracking()
            .FirstAsync(p => p.OrganizationId == organizationId && p.UUID == uuid, ct);
        return new PosQuickAddResult(Map(created), true);
    }

    private static PosCustomer Map(BusinessPartner p) => new(
        p.UUID, p.SupplierCode, p.SupplierName, p.CustomerType ?? CustomerTypes.Individual, p.Phone, p.Mobile, p.Email,
        p.CreditLimit ?? 0m, p.IsActive && !p.IsDelete, p.IsSystem, DateTime.SpecifyKind(p.ModifiedAt, DateTimeKind.Utc));
}
