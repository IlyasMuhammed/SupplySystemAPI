using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using SMS.Integration.Tests.ModuleRegistry;
using SMS.Integration.Tests.SapAlignment;

namespace SMS.Integration.Tests.Onboarding;

/// <summary>
/// A50 (QA-50) — what the Onboarding E2E classes share on top of <see cref="SapKit"/> and <see cref="Mods"/>: the wizard calls
/// (docs/onboarding/API-CONTRACT.md §4), the super-admin SetupDefaults calls, provenance / owning-table reads in SQL, and timing.
/// Bodies are anonymous objects and answers are read as JSON, so the classes compile whatever the builders' DTOs look like.
/// Nothing here touches anything but the factory's throwaway LocalDB database.
/// </summary>
internal static class Ob
{
    public const string Setup = "/api/onboarding/setup";
    public const string Defaults = "/api/system/setup-defaults";
    public const string DocTemplates = "/api/onboarding/document-templates";
    public const string EmailTemplates = "/api/onboarding/email-templates";
    public const string SampleData = "/api/onboarding/sample-data";
    public const string Checklist = "/api/onboarding/checklist";

    public const string WizardRun = "SETUP_WIZARD_RUN";

    /// <summary>D-10 apply order; HRM (D-30, D-90) is the last category and needs MODULE_HRM.</summary>
    public static readonly string[] Categories =
    [
        "CURRENCY", "COA", "TAX", "FISCAL", "PAYMENT_TERMS", "UOM", "PRODUCT_CATEGORIES", "DOC_NUMBERING", "APPROVAL_RULES", "ROLES",
        "WAREHOUSE", "DOC_TEMPLATES", "EMAIL_TEMPLATES", "HRM"
    ];

    // ── Organizations ────────────────────────────────────────────────────────────

    /// <summary>A brand-new organization through the platform admin's real create path (A37 kit), driven by its org admin.</summary>
    public static Task<ModOrg> NewOrgAsync(this SapKit root, string prefix, string plan = "ENTERPRISE") => root.OrgAsync(prefix, plan);

    /// <summary>
    /// A51 P7: creating an organization with a country + industry only QUEUES the default data; this polls the super admin's status endpoint
    /// until the background apply has left Running (fails after the timeout) and returns the final status.
    /// </summary>
    public static async Task<JsonElement> WaitForDefaultsAsync(this SapKit root, Guid orgId, int timeoutSeconds = 180)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            var status = await root.Ok(root.Get($"/api/system/organizations/{orgId}/defaults-status"), "defaults status");
            if (status.S("status") != "Running") return status;
            sw.Elapsed.TotalSeconds.Should().BeLessThan(timeoutSeconds, "the background apply of the default data should finish");
            await Task.Delay(200);
        }
    }

    // ── Wizard ───────────────────────────────────────────────────────────────────

    public static async Task<JsonElement> StateAsync(this SapKit k, HttpClient? c = null) =>
        await k.Ok(k.Get($"{Setup}/state", c), "setup state");

    public static Task<Api> SaveStep(this SapKit k, int step, object data, HttpClient? c = null) =>
        k.Post($"{Setup}/state/{step}", new { data }, c);

    public static Task<Api> Preview(this SapKit k, string country, string industry, string[]? categories = null, HttpClient? c = null) =>
        k.Post($"{Setup}/preview", new { countryCode = country, industryType = industry, categories }, c);

    /// <summary>The per-category preview rows of a preview answer, by category code.</summary>
    public static async Task<Dictionary<string, JsonElement>> PreviewOkAsync(this SapKit k, string country, string industry, string[]? categories = null) =>
        Rows(await k.Ok(k.Preview(country, industry, categories), $"preview {country}+{industry}"))
            .ToDictionary(r => r.S("category")!, r => r, StringComparer.OrdinalIgnoreCase);

    /// <summary>The Step 6 warehouse input (D-21): one warehouse with the four pack zone types.</summary>
    public static object WarehouseInput(string code = "MAIN", string name = "Main warehouse") => new
    {
        warehouses = new[]
        {
            new { code, name, address = "Plot 1, SITE, Karachi", zones = new[] { "RECEIVING", "STORAGE", "DISPATCH", "QUALITY_HOLD" } }
        }
    };

    public static Task<Api> Apply(this SapKit k, string country, string industry, object? payloadOverrides = null, object? wizardInputs = null,
        string[]? skip = null, object[]? invites = null, HttpClient? c = null) =>
        k.Post($"{Setup}/apply", new
        {
            countryCode = country, industryType = industry,
            payloadOverrides = payloadOverrides ?? new { },
            wizardInputs = wizardInputs ?? new Dictionary<string, object> { ["WAREHOUSE"] = WarehouseInput() },
            skipCategories = skip ?? [],
            invites = invites ?? []
        }, c);

    /// <summary>Apply must succeed; returns the per-category results by category code.</summary>
    public static async Task<Dictionary<string, JsonElement>> ApplyOkAsync(this SapKit k, string country = "PK", string industry = "Trading",
        object? payloadOverrides = null, object? wizardInputs = null, string[]? skip = null, object[]? invites = null)
    {
        var r = await k.Ok(k.Apply(country, industry, payloadOverrides, wizardInputs, skip, invites), $"apply {country}+{industry}");
        return Rows(r).ToDictionary(x => x.S("category")!, x => x, StringComparer.OrdinalIgnoreCase);
    }

    public static Task<Api> Skip(this SapKit k, HttpClient? c = null) => k.Post($"{Setup}/skip", null, c);

    /// <summary>The default-data dashboard (GET setup/categories) by category code.</summary>
    public static async Task<Dictionary<string, JsonElement>> DashboardAsync(this SapKit k, HttpClient? c = null) =>
        Rows(await k.Ok(k.Get($"{Setup}/categories", c), "default data dashboard"))
            .ToDictionary(r => r.S("category")!, r => r, StringComparer.OrdinalIgnoreCase);

    public static Task<Api> Reset(this SapKit k, string category, string mode, bool confirm = true, HttpClient? c = null) =>
        k.Post($"{Setup}/categories/{category}/reset", new { mode, confirm }, c);

    // ── Super admin: SetupDefaults ───────────────────────────────────────────────

    public static async Task<List<JsonElement>> DefaultsAsync(this SapKit root, string? country = null, string? industry = null, string? category = null)
    {
        var q = new List<string>();
        if (country is not null) q.Add($"country={country}");
        if (industry is not null) q.Add($"industry={industry}");
        if (category is not null) q.Add($"category={category}");
        return Rows(await root.Ok(root.Get(Defaults + (q.Count > 0 ? "?" + string.Join("&", q) : "")), "list setup defaults"));
    }

    public static async Task<JsonElement> DefaultAsync(this SapKit root, string country, string industry, string category) =>
        (await root.DefaultsAsync()).Single(d =>
            string.Equals(d.S("countryCode"), country, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(d.S("industryType"), industry, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(d.S("dataCategory"), category, StringComparison.OrdinalIgnoreCase));

    /// <summary>The payload of a SetupDefault row (only the detail read carries it).</summary>
    public static async Task<JsonElement> PayloadAsync(this SapKit root, Guid uuid)
    {
        var p = (await root.Ok(root.Get($"{Defaults}/{uuid}"), "read setup default")).P("dataPayload");
        return p.ValueKind == JsonValueKind.String ? JsonDocument.Parse(p.GetString()!).RootElement.Clone() : p;
    }

    /// <summary>D-4 fallback chain: exact → country+GLOBAL → GLOBAL+industry → GLOBAL+GLOBAL, over the active defaults.</summary>
    public static (string Country, string Industry)? ExpectedSource(IEnumerable<JsonElement> defaults, string country, string industry, string category)
    {
        var active = defaults.Where(d => string.Equals(d.S("dataCategory"), category, StringComparison.OrdinalIgnoreCase)
                                         && (!d.Has("isActive") || d.B("isActive"))).ToList();
        foreach (var (c, i) in new[] { (country, industry), (country, "GLOBAL"), ("GLOBAL", industry), ("GLOBAL", "GLOBAL") })
            if (active.Any(d => string.Equals(d.S("countryCode"), c, StringComparison.OrdinalIgnoreCase)
                                && string.Equals(d.S("industryType"), i, StringComparison.OrdinalIgnoreCase)))
                return (c.ToUpperInvariant(), i.ToUpperInvariant()); // A51 P5: industries are reported in the master's upper-case form
        return null;
    }

    // ── SQL reads (only what no endpoint shows) ─────────────────────────────────

    public static async Task<int> CountAsync(this SapWebApplicationFactory f, string sql, params (string, object)[] p) =>
        Convert.ToInt32((await f.QueryAsync(sql, p))[0].Values.First());

    /// <summary>Rows of the owning modules' tables, per category, for one organization (D-2: data stays in the owning modules).</summary>
    public static async Task<Dictionary<string, int>> OwnedCountsAsync(this SapWebApplicationFactory f, Guid org)
    {
        var sql = new Dictionary<string, string>
        {
            ["CURRENCY"] = "SELECT COUNT(*) FROM finance.org_currencies WHERE OrganizationId = @o AND IsActive = 1",
            ["COA"] = "SELECT COUNT(*) FROM finance.ChartOfAccounts WHERE OrganizationId = @o",
            ["TAX"] = "SELECT COUNT(*) FROM finance.tax_codes WHERE OrganizationId = @o",
            ["FISCAL"] = "SELECT COUNT(*) FROM finance.FiscalYears WHERE OrganizationId = @o",
            ["PAYMENT_TERMS"] = "SELECT COUNT(*) FROM finance.early_payment_terms WHERE OrganizationId = @o",
            ["UOM"] = "SELECT COUNT(*) FROM lookups.LookupValues v JOIN lookups.LookupTypes t ON t.Id = v.TypeId WHERE t.Slug = 'uom' AND v.OrganizationId = @o",
            ["PRODUCT_CATEGORIES"] = "SELECT (SELECT COUNT(*) FROM inventory.ProductCategories WHERE OrganizationId = @o) + (SELECT COUNT(*) FROM inventory.ProductSubCategories WHERE OrganizationId = @o)",
            ["DOC_NUMBERING"] = "SELECT COUNT(*) FROM logistics.document_number_formats WHERE OrganizationId = @o",
            ["ROLES"] = "SELECT COUNT(*) FROM auth.Roles WHERE OrganizationId = @o",
            ["WAREHOUSE"] = "SELECT (SELECT COUNT(*) FROM inventory.Warehouses WHERE OrganizationId = @o) + (SELECT COUNT(*) FROM inventory.Zones WHERE OrganizationId = @o)",
            ["DOC_TEMPLATES"] = "SELECT COUNT(*) FROM onboarding.DocumentTemplates WHERE OrganizationId = @o",
            ["EMAIL_TEMPLATES"] = "SELECT COUNT(*) FROM onboarding.EmailTemplates WHERE OrganizationId = @o",
            ["HRM"] = "SELECT (SELECT COUNT(*) FROM hrm.LeaveTypes WHERE OrganizationId = @o) + (SELECT COUNT(*) FROM hrm.SalaryComponents WHERE OrganizationId = @o) + (SELECT COUNT(*) FROM hrm.TaxSlabTables WHERE OrganizationId = @o)",
        };
        var result = new Dictionary<string, int>();
        foreach (var (cat, q) in sql) result[cat] = await f.CountAsync(q, ("@o", org));
        return result;
    }

    public static async Task<Dictionary<string, int>> SeededCountsAsync(this SapWebApplicationFactory f, Guid org) =>
        (await f.QueryAsync("SELECT Category, COUNT(*) AS N FROM onboarding.SeededRecords WHERE OrganizationId = @o GROUP BY Category", ("@o", org)))
        .ToDictionary(r => (string)r["Category"]!, r => Convert.ToInt32(r["N"]), StringComparer.OrdinalIgnoreCase);

    public static async Task<List<Dictionary<string, object?>>> SetupLogAsync(this SapWebApplicationFactory f, Guid org) =>
        await f.QueryAsync("SELECT DataCategory, Action, RecordsSeeded, DefaultsVersion, CountryCode, IndustryType, ResolvedCountryCode, ResolvedIndustryType, Message " +
                           "FROM onboarding.TenantSetupLogs " +
                           "WHERE OrganizationId = @o ORDER BY Id", ("@o", org));

    public static async Task<Dictionary<string, object?>?> SetupRowAsync(this SapWebApplicationFactory f, Guid org) =>
        (await f.QueryAsync("SELECT SetupStatus, SetupStep, CountryCode, IndustryType, Note FROM onboarding.OrganizationSetups WHERE OrganizationId = @o",
            ("@o", org))).SingleOrDefault();

    /// <summary>The org's tax codes by code (any state).</summary>
    public static async Task<Dictionary<string, JsonElement>> TaxCodesAsync(this SapKit k, HttpClient? c = null) =>
        (await k.Ok(k.Get("/api/finance/tax-codes?includeInactive=true", c), "tax codes")).Items()
            .ToDictionary(t => t.S("code")!, t => t, StringComparer.OrdinalIgnoreCase);

    public static Task<Api> UpdateTaxCode(this SapKit k, JsonElement t, decimal? rate = null, string? name = null, bool? isActive = null) =>
        k.Put($"/api/finance/tax-codes/{t.G("uuid")}", new
        {
            code = t.S("code"), name = name ?? t.S("name"), description = t.S("description"), ratePercent = rate ?? t.D("ratePercent"),
            usage = t.S("usage"), isDefault = t.B("isDefault"), isActive = isActive ?? t.B("isActive")
        });

    // ── Helpers ─────────────────────────────────────────────────────────────────

    /// <summary>An answer's rows: the array itself, or the first array property among the usual names.</summary>
    public static List<JsonElement> Rows(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Array) return e.Items();
        foreach (var name in new[] { "categories", "results", "items", "data", "rows", "defaults", "steps" })
            if (e.Has(name) && e.P(name).ValueKind == JsonValueKind.Array) return e.A(name);
        throw new InvalidOperationException($"No rows in {J.Short(e)}");
    }

    public static int Int(this JsonElement e, params string[] names)
    {
        foreach (var n in names)
            if (e.Has(n) && e.P(n).ValueKind == JsonValueKind.Number) return e.I(n);
        throw new KeyNotFoundException($"None of {string.Join("/", names)} in {J.Short(e)}");
    }

    public static string? Str(this JsonElement e, params string[] names)
    {
        foreach (var n in names)
            if (e.Has(n) && e.P(n).ValueKind != JsonValueKind.Null) return e.S(n);
        return null;
    }

    public static async Task<(T Value, TimeSpan Elapsed)> TimeAsync<T>(Func<Task<T>> run)
    {
        var sw = Stopwatch.StartNew();
        var v = await run();
        return (v, sw.Elapsed);
    }

    public static async Task<(HttpStatusCode Status, byte[] Bytes, string? Type)> BytesAsync(this SapKit k, HttpMethod method, string url, object? body = null,
        HttpClient? c = null)
    {
        using var req = new HttpRequestMessage(method, url);
        if (body is not null || method != HttpMethod.Get)
            req.Content = new StringContent(JsonSerializer.Serialize(body ?? new { }, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                System.Text.Encoding.UTF8, "application/json");
        using var resp = await (c ?? k.Admin).SendAsync(req);
        return (resp.StatusCode, await resp.Content.ReadAsByteArrayAsync(), resp.Content.Headers.ContentType?.MediaType);
    }

    public static string PdfText(byte[] pdf)
    {
        using var doc = UglyToad.PdfPig.PdfDocument.Open(pdf);
        return string.Join("\n", doc.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))));
    }

    public static int PdfImageCount(byte[] pdf)
    {
        using var doc = UglyToad.PdfPig.PdfDocument.Open(pdf);
        return doc.GetPages().Sum(p => p.GetImages().Count());
    }

    /// <summary>A multipart upload to api/attachments/upload (interface code + document id).</summary>
    public static async Task<Api> UploadAttachment(this SapKit k, string interfaceCode, Guid documentId, byte[] content, string fileName, string contentType,
        HttpClient? c = null)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        form.Add(new StringContent(interfaceCode), "interfaceCode");
        form.Add(new StringContent(documentId.ToString()), "documentId");
        using var resp = await (c ?? k.Admin).PostAsync("/api/attachments/upload", form);
        var raw = await resp.Content.ReadAsStringAsync();
        JsonElement parsed;
        try { parsed = JsonDocument.Parse(string.IsNullOrWhiteSpace(raw) ? "{}" : raw).RootElement.Clone(); }
        catch (JsonException) { parsed = JsonDocument.Parse("{}").RootElement.Clone(); }
        return new Api(resp.StatusCode, parsed, raw);
    }

    /// <summary>A valid 16×16 solid-colour RGB PNG, built here (zlib + CRC) so it is certainly well-formed.</summary>
    public static byte[] Png(byte r = 200, byte g = 30, byte b = 30, int size = 16)
    {
        static uint Crc(byte[] data)
        {
            var c = 0xFFFFFFFFu;
            foreach (var x in data)
            {
                c ^= x;
                for (var i = 0; i < 8; i++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
            return c ^ 0xFFFFFFFFu;
        }
        static byte[] Be(uint v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];
        static void Chunk(MemoryStream s, string type, byte[] data)
        {
            s.Write(Be((uint)data.Length));
            var td = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
            s.Write(td);
            s.Write(Be(Crc(td)));
        }

        var raw = new MemoryStream();
        for (var y = 0; y < size; y++)
        {
            raw.WriteByte(0);
            for (var x = 0; x < size; x++) { raw.WriteByte(r); raw.WriteByte(g); raw.WriteByte(b); }
        }
        var z = new MemoryStream();
        using (var zs = new System.IO.Compression.ZLibStream(z, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            zs.Write(raw.ToArray());

        var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(png, "IHDR", [.. Be((uint)size), .. Be((uint)size), 8, 2, 0, 0, 0]);
        Chunk(png, "IDAT", z.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    public static void ShouldBeForbidden(this Api api, string because) =>
        api.Status.Should().Be(HttpStatusCode.Forbidden, $"{because} — {api}");
}
