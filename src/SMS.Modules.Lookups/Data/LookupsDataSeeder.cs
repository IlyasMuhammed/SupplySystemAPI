using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using SMS.Modules.Lookups.Domain;

namespace SMS.Modules.Lookups.Data;

internal sealed class LookupsDataSeeder
{
    private readonly LookupsDbContext _db;

    public LookupsDataSeeder(LookupsDbContext db) => _db = db;

    public async Task SeedAsync()
    {
        await _db.Database.EnsureCreatedAsync();
        await EnsureTablesOnNewDatabaseAsync();
        await EnsureModifiedAtColumnAsync();
        await EnsureCountryMasterColumnsAsync();

        var types = new[]
        {
            (Slug: "supplier-type",      Name: "Supplier Type",              Description: "Classification of supplier by business model"),
            (Slug: "industry-category",  Name: "Industry Category",          Description: "Industry sector of the supplier"),
            (Slug: "supplier-status",    Name: "Supplier Status",            Description: "Operational status of a supplier"),
            (Slug: "payment-terms",      Name: "Payment Terms",              Description: "Agreed payment schedule between buyer and supplier"),
            (Slug: "currency",           Name: "Currency",                   Description: "Currencies used in transactions"),
            (Slug: "country",            Name: "Country",                    Description: "Countries for address and origin"),
            (Slug: "uom",               Name: "Unit of Measure",            Description: "Units used to quantify goods"),
            (Slug: "priority",           Name: "Priority",                   Description: "Urgency level for requisitions and orders"),
            (Slug: "pr-type",            Name: "Purchase Requisition Type",  Description: "Category of purchase requisition"),
            (Slug: "po-type",            Name: "Purchase Order Type",        Description: "Category of purchase order"),
            (Slug: "tax-code",           Name: "Tax Code",                   Description: "Tax codes applicable in Pakistan"),
            (Slug: "amendment-type",     Name: "Amendment Type",             Description: "Reason for amending a purchase order"),
        };

        // seed lookup types idempotently by slug
        foreach (var (slug, name, desc) in types)
        {
            if (!_db.LookupTypes.Any(t => t.Slug == slug))
            {
                _db.LookupTypes.Add(new LookupType
                {
                    Id = Guid.NewGuid(),
                    Slug = slug,
                    Name = name,
                    Description = desc,
                    IsActive = true
                });
            }
        }
        await _db.SaveChangesAsync();

        // seed values per type
        await SeedValuesAsync("supplier-type", new[]
        {
            "Local Vendor", "International Supplier", "Manufacturer", "Distributor", "Service Provider"
        });

        await SeedValuesAsync("industry-category", new[]
        {
            "Manufacturing", "Construction", "Healthcare", "IT & Technology",
            "Agriculture", "Retail & Wholesale", "Food & Beverage", "Logistics & Transport"
        });

        await SeedValuesAsync("supplier-status", new[]
        {
            "Active", "Inactive", "Blacklisted", "Under Review", "Pending Approval"
        });

        await SeedValuesAsync("payment-terms", new[]
        {
            "Net 15", "Net 30", "Net 45", "Net 60",
            "Cash on Delivery", "Advance Payment", "50% Advance", "2/10 Net 30"
        });

        await SeedValuesAsync("currency", new[]
        {
            "Pakistani Rupee (PKR)", "US Dollar (USD)", "Euro (EUR)", "British Pound (GBP)",
            "UAE Dirham (AED)", "Saudi Riyal (SAR)", "Chinese Yuan (CNY)", "Japanese Yen (JPY)"
        });

        await SeedValuesAsync("country", new[]
        {
            "Pakistan", "United States", "United Kingdom", "China",
            "United Arab Emirates", "Saudi Arabia", "Germany", "France", "Japan", "India"
        });

        await SeedValuesAsync("uom", new[]
        {
            "Piece (PCS)", "Kilogram (KG)", "Gram (G)", "Liter (L)", "Meter (M)",
            "Box (BOX)", "Carton (CTN)", "Set (SET)", "Pair (PR)", "Dozen (DOZ)"
        });

        await SeedValuesAsync("priority", new[]
        {
            "Critical", "High", "Medium", "Low", "Routine"
        });

        await SeedValuesAsync("pr-type", new[]
        {
            "Standard", "Emergency", "Capital Expenditure (CapEx)", "Recurring", "Project-Based"
        });

        await SeedValuesAsync("po-type", new[]
        {
            "Standard Purchase Order", "Blanket Purchase Order",
            "Contract Purchase Order", "Emergency Purchase Order"
        });

        await SeedValuesAsync("tax-code", new[]
        {
            "GST 17%", "GST 0% (Exempt)", "WHT 5%", "WHT 10%",
            "SED (Special Excise Duty)", "FED (Federal Excise Duty)"
        });

        await SeedValuesAsync("amendment-type", new[]
        {
            "Quantity Change", "Price Change", "Delivery Date Change", "Scope Change", "Cancellation"
        });

        await SeedCurrenciesAsync();
        await SeedCountryMasterAsync();
        await FillCountryTimezonesAsync();
    }

    /// <summary>
    /// Gives every country that has no default time zone one (matched by code, then by name). A zone that is already set —
    /// by the seed or by a super admin — is never changed, so this is safe to run on every start.
    /// </summary>
    internal async Task FillCountryTimezonesAsync()
    {
        var missing = await _db.Countries.Where(c => c.DefaultTimezone == null || c.DefaultTimezone == "").ToListAsync();
        foreach (var c in missing)
        {
            var tz = CountryTimezones.For(c.Code, c.Name);
            if (tz is not null) c.DefaultTimezone = tz;
        }
        if (_db.ChangeTracker.HasChanges()) await _db.SaveChangesAsync();
    }

    /// <summary>A51 P1 — the country-master columns, guarded and idempotent (same SQL as migration A51_CountryMaster).</summary>
    internal async Task EnsureCountryMasterColumnsAsync()
    {
        if (!_db.Database.IsRelational()) return;
        await _db.Database.ExecuteSqlRawAsync(CountryMasterSql.Up);
    }

    /// <summary>A51 P1 — the four launch countries.</summary>
    internal static readonly (string Code, string Name, string Currency, string Timezone, int FiscalStart, string Phone, int Sort)[] SeedCountries =
    [
        ("PK", "Pakistan",             "PKR", "Asia/Karachi",      7, "+92",  1),
        ("AE", "United Arab Emirates", "AED", "Asia/Dubai",        1, "+971", 2),
        ("SA", "Saudi Arabia",         "SAR", "Asia/Riyadh",       1, "+966", 3),
        ("US", "United States",        "USD", "America/New_York",  1, "+1",   4),
    ];

    /// <summary>
    /// A51 P1 — makes sure PK / AE / SA / US exist as configured countries. Matched by code (case-insensitive), then by name for a
    /// row with no code (which gets the code). A matching row is filled in only while its currency is still empty, so a super
    /// admin's later edits are never overwritten by the next start; a row that already has a (different) code keeps it. Never duplicates.
    /// </summary>
    internal async Task SeedCountryMasterAsync()
    {
        var existing = await _db.Countries.ToListAsync();
        foreach (var (code, name, currency, tz, fiscal, phone, sort) in SeedCountries)
        {
            var row = existing.FirstOrDefault(c => string.Equals(c.Code?.Trim(), code, StringComparison.OrdinalIgnoreCase))
                      ?? existing.FirstOrDefault(c => string.IsNullOrWhiteSpace(c.Code)
                                                      && string.Equals(c.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));
            if (row is null)
            {
                _db.Countries.Add(new Country
                {
                    Id = Guid.NewGuid(), Code = code, Name = name, IsActive = true, CurrencyCode = currency, DefaultTimezone = tz,
                    FiscalYearStartMonth = fiscal, DateFormat = "DD/MM/YYYY", PhoneCode = phone, SortOrder = sort
                });
                continue;
            }
            if (string.IsNullOrWhiteSpace(row.Code)) row.Code = code;
            if (!string.IsNullOrWhiteSpace(row.CurrencyCode)) continue; // already configured
            row.CurrencyCode = currency;
            row.DefaultTimezone ??= tz;
            row.FiscalYearStartMonth = fiscal;
            row.PhoneCode ??= phone;
            if (row.SortOrder == 0) row.SortOrder = sort;
        }
        await _db.SaveChangesAsync();
    }

    internal async Task EnsureTablesOnNewDatabaseAsync()
    {
        // EnsureCreated does nothing once the database holds any table, and on a new installation the auth module's are already
        // there: without this the first start fails on a missing lookups.LookupTypes.
        if (!_db.Database.IsSqlServer()) return;
        var exists = await _db.Database
            .SqlQueryRaw<int>("SELECT CASE WHEN OBJECT_ID(N'[lookups].[LookupTypes]') IS NULL THEN 0 ELSE 1 END AS [Value]")
            .SingleAsync();
        if (exists == 0)
            await _db.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
    }

    /// <summary>
    /// A37 D-16 — Lookups never runs its migrations at startup (only this seeder runs), so the one column A37 adds is
    /// ensured here, guarded and idempotent: added with a UTC default (no created/updated date exists to backfill from),
    /// plus its sync index. The migration A37_LookupValueModifiedAt carries the same SQL for <c>dotnet ef database update</c>.
    /// </summary>
    internal async Task EnsureModifiedAtColumnAsync()
    {
        if (!_db.Database.IsRelational()) return;
        await _db.Database.ExecuteSqlRawAsync(LookupValueModifiedAtSql.Up);
    }

    /// <summary>A35 §2.3 — the seed codes every organization's currency list is built from (D-1).</summary>
    internal static readonly (string Code, string Name, string Symbol)[] SeedCurrencies =
    [
        ("PKR", "Pakistani Rupee", "₨"), ("USD", "US Dollar", "$"), ("EUR", "Euro", "€"), ("GBP", "British Pound", "£"),
        ("SAR", "Saudi Riyal", "﷼"), ("AED", "UAE Dirham", "د.إ"), ("CNY", "Chinese Yuan", "¥"), ("JPY", "Japanese Yen", "¥"),
        ("BHD", "Bahraini Dinar", "BD"), ("OMR", "Omani Rial", "OMR"), ("CAD", "Canadian Dollar", "C$"),
        ("AUD", "Australian Dollar", "A$"), ("INR", "Indian Rupee", "₹"), ("TRY", "Turkish Lira", "₺"),
        ("MYR", "Malaysian Ringgit", "RM"), ("KWD", "Kuwaiti Dinar", "KD"), ("QAR", "Qatari Riyal", "QR"), ("CHF", "Swiss Franc", "CHF"),
    ];

    /// <summary>
    /// A35 P1-13 (D-1) — adds whichever seed codes the global catalog lacks (rows only, no schema change; Lookups has no
    /// migrations at startup). Existing rows are never changed, except that a row with the seed's exact name and no code
    /// gets the code (instead of a second row of that name). Idempotent.
    /// </summary>
    internal async Task SeedCurrenciesAsync()
    {
        var existing = await _db.Currencies.ToListAsync();
        var codes    = existing.Where(c => !string.IsNullOrWhiteSpace(c.Code))
            .Select(c => c.Code!.Trim().ToUpperInvariant()).ToHashSet();

        foreach (var (code, name, symbol) in SeedCurrencies)
        {
            if (codes.Contains(code)) continue;

            var sameName = existing.FirstOrDefault(c =>
                string.IsNullOrWhiteSpace(c.Code) && string.Equals(c.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));
            if (sameName is not null)
            {
                sameName.Code = code;
                sameName.Symbol ??= symbol;
            }
            else if (existing.Any(c => string.Equals(c.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
            {
                // A same-named row under another code: add ours with the code in the name to keep names distinct.
                _db.Currencies.Add(new Currency { Id = Guid.NewGuid(), Name = $"{name} ({code})", Code = code, Symbol = symbol });
            }
            else
            {
                _db.Currencies.Add(new Currency { Id = Guid.NewGuid(), Name = name, Code = code, Symbol = symbol });
            }
            codes.Add(code);
        }
        await _db.SaveChangesAsync();
    }

    private async Task SeedValuesAsync(string typeSlug, string[] displayNames)
    {
        var type = _db.LookupTypes.FirstOrDefault(t => t.Slug == typeSlug);
        if (type == null) return;

        for (var i = 0; i < displayNames.Length; i++)
        {
            var name = displayNames[i];
            if (!_db.LookupValues.Any(v => v.TypeId == type.Id && v.DisplayName == name))
            {
                _db.LookupValues.Add(new LookupValue
                {
                    Id = Guid.NewGuid(),
                    TypeId = type.Id,
                    DisplayName = name,
                    IsActive = true,
                    SortOrder = i + 1,
                    IsGlobal = true,
                    OrganizationId = null
                });
            }
        }

        await _db.SaveChangesAsync();
    }
}
