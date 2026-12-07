using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FluentAssertions;
using SMS.Shared.Authorization;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Onboarding.Tests;

/// <summary>
/// A50 tasks 094 / 107 (DATA-50, D-60..D-64): every pack in src/SMS.Modules.Onboarding/Packs parses, matches its
/// category's JSON Schema (Packs/schemas/{CATEGORY}.json), follows the A42 chart rules (D-8, D-9, D-23) and the
/// pack contents of FSD Appendix A; the fallback chain (D-4, TS-50-025) resolves every category for any industry.
/// Reads the files from the source tree, so it does not depend on the embedding code.
/// </summary>
public sealed class PackValidationTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string PacksDir = Path.Combine(RepoRoot, "src", "SMS.Modules.Onboarding", "Packs");
    private static readonly string SchemasDir = Path.Combine(PacksDir, "schemas");
    private static readonly string AccountingTemplates = Path.Combine(RepoRoot, "src", "SMS.Modules.Accounting", "Templates");

    /// <summary>The 13 categories every full pack (country + industry, or GLOBAL) carries.</summary>
    private static readonly string[] AllCategories =
    [
        SetupCategories.Currency, SetupCategories.Coa, SetupCategories.Tax, SetupCategories.Fiscal, SetupCategories.PaymentTerms,
        SetupCategories.Uom, SetupCategories.ProductCategories, SetupCategories.DocNumbering, SetupCategories.ApprovalRules,
        SetupCategories.Roles, SetupCategories.Warehouse, SetupCategories.DocTemplates, SetupCategories.EmailTemplates,
    ];
    /// <summary>A50 D-90 — HRM defaults exist for Pakistan only (PK_GLOBAL): no tax slabs are invented for another country.</summary>
    private static readonly string[] SchemaCategories = [.. AllCategories, SetupCategories.Hrm];
    private static readonly string[] CountryOnly = [SetupCategories.Tax, SetupCategories.Fiscal, SetupCategories.Currency];

    // Walks up from the test binaries, then (for --artifacts-path builds outside the tree) from this source file.
    private static string FindRepoRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(SourceFile()) ?? "" })
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (Directory.Exists(Path.Combine(dir.FullName, "src", "SMS.Modules.Onboarding", "Packs"))) return dir.FullName;
        throw new InvalidOperationException("Repository root (src/SMS.Modules.Onboarding/Packs) not found above " + AppContext.BaseDirectory);
    }

    private static string SourceFile([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

    private static IEnumerable<string> PackFolders() =>
        Directory.GetDirectories(PacksDir).Select(Path.GetFileName).Where(n => n != "schemas").Select(n => n!);

    public static IEnumerable<object[]> PackFiles() =>
        PackFolders().SelectMany(p => Directory.GetFiles(Path.Combine(PacksDir, p), "*.json")
            .Select(f => new object[] { p, Path.GetFileNameWithoutExtension(f) }));

    private static JsonNode Load(string pack, string category) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(PacksDir, pack, category + ".json")))!;

    // ── shape ─────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Every_category_has_a_schema_and_every_schema_is_a_category()
    {
        Directory.GetFiles(SchemasDir, "*.json").Select(Path.GetFileNameWithoutExtension)
            .Should().BeEquivalentTo(SchemaCategories);
    }

    [Fact]
    public void The_packs_and_their_categories_are_the_agreed_set()
    {
        PackFolders().Should().BeEquivalentTo("PK_Trading", "AE_Trading", "SA_Trading", "GLOBAL_GLOBAL", "PK_GLOBAL", "AE_GLOBAL", "SA_GLOBAL",
            // A51 P5: industry packs (COA, PRODUCT_CATEGORIES, WAREHOUSE only; the rest falls back through the chain).
            "PK_MANUFACTURING", "PK_SERVICES", "PK_RETAIL", "GLOBAL_MANUFACTURING", "GLOBAL_SERVICES", "GLOBAL_RETAIL");
        foreach (var full in new[] { "PK_Trading", "AE_Trading", "SA_Trading", "GLOBAL_GLOBAL" })
            Directory.GetFiles(Path.Combine(PacksDir, full), "*.json").Select(Path.GetFileNameWithoutExtension)
                .Should().BeEquivalentTo(AllCategories, full);
        foreach (var country in new[] { "AE_GLOBAL", "SA_GLOBAL" })
            Directory.GetFiles(Path.Combine(PacksDir, country), "*.json").Select(Path.GetFileNameWithoutExtension)
                .Should().BeEquivalentTo(CountryOnly, country);
        Directory.GetFiles(Path.Combine(PacksDir, "PK_GLOBAL"), "*.json").Select(Path.GetFileNameWithoutExtension)
            .Should().BeEquivalentTo([.. CountryOnly, SetupCategories.Hrm], "PK_GLOBAL");
    }

    [Theory]
    [MemberData(nameof(PackFiles))]
    public void Pack_matches_its_schema(string pack, string category)
    {
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(SchemasDir, category + ".json")))!;
        var errors = new List<string>();
        MiniSchema.Validate(Load(pack, category), schema, schema, "$", errors);
        errors.Should().BeEmpty($"{pack}/{category}.json must match schemas/{category}.json");
    }

    [Fact]
    public void Schemas_reject_a_wrong_payload()
    {
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(SchemasDir, "TAX.json")))!;
        var bad = JsonNode.Parse("""{ "taxCodes": [ { "code": "X", "name": "X", "rate": 120, "usage": "SOMETIMES" } ], "extra": 1 }""")!;
        var errors = new List<string>();
        MiniSchema.Validate(bad, schema, schema, "$", errors);
        errors.Should().Contain(e => e.Contains("verified")).And.Contain(e => e.Contains("rate"))
            .And.Contain(e => e.Contains("usage")).And.Contain(e => e.Contains("extra"));
    }

    // ── COA: A42 rules ────────────────────────────────────────────────────────────────────────────────

    private static readonly Dictionary<string, string> RootDigit = new()
    {
        ["Asset"] = "1", ["Liability"] = "2", ["Equity"] = "3", ["Revenue"] = "4", ["Expense"] = "5",
    };

    // GlCodes.AccountTypes.ValidRootTypes (A42 D-23) — Accounting is internal, so the table is repeated here.
    private static readonly Dictionary<string, string[]> ValidRoots = new()
    {
        ["Cash"] = ["Asset"], ["Bank"] = ["Asset"], ["Receivable"] = ["Asset"], ["OtherCurrentAsset"] = ["Asset"], ["FixedAsset"] = ["Asset"],
        ["AccumulatedDepreciation"] = ["Asset"], ["Payable"] = ["Liability"], ["OtherCurrentLiability"] = ["Liability"],
        ["LongTermLiability"] = ["Liability"], ["Equity"] = ["Equity"], ["Revenue"] = ["Revenue"], ["OtherIncome"] = ["Revenue"],
        ["CostOfGoodsSold"] = ["Expense"], ["Expense"] = ["Expense"], ["OtherExpense"] = ["Expense"], ["Tax"] = ["Asset", "Liability"],
        ["Depreciation"] = ["Expense"],
    };

    private static readonly string[] DefaultKeys =
    [
        "DEFAULT_RECEIVABLE", "DEFAULT_PAYABLE", "DEFAULT_CASH", "DEFAULT_BANK", "DEFAULT_REVENUE", "DEFAULT_COGS", "DEFAULT_TAX_RECEIVABLE",
        "DEFAULT_TAX_PAYABLE", "DEFAULT_INVENTORY", "DEFAULT_PURCHASE", "DEFAULT_DISCOUNT_GIVEN", "DEFAULT_DISCOUNT_RECEIVED",
        "DEFAULT_RETAINED_EARNINGS", "DEFAULT_OPENING_BALANCE", "DEFAULT_EXCHANGE_GAIN_LOSS", "DEFAULT_ROUNDING",
    ];

    [Theory]
    [InlineData("PK_Trading", "PK_GENERAL.json", 110)]
    [InlineData("AE_Trading", "AE_GENERAL.json", 52)]
    [InlineData("SA_Trading", "SA_GENERAL.json", 53)]
    [InlineData("GLOBAL_GLOBAL", "GLOBAL_GENERAL.json", 104)]
    public void Coa_pack_follows_the_A42_rules_and_equals_the_accounting_template(string pack, string itemsFile, int expectedCount)
    {
        var coa = Load(pack, SetupCategories.Coa);
        var errors = new List<string>();
        var codes = new HashSet<string>();
        var keys = new Dictionary<string, string>();
        var count = 0;

        var roots = coa["accounts"]!.AsArray();
        roots.Select(r => (string)r!["code"]!).Should().BeEquivalentTo("1", "2", "3", "4", "5");

        void Walk(JsonNode a, JsonNode? parent, string root)
        {
            count++;
            var code = (string)a["code"]!;
            var level = (int)a["level"]!;
            var rootType = (string)a["root_type"]!;
            var isGroup = (bool)a["is_group"]!;
            if (!codes.Add(code)) errors.Add($"duplicate code {code}");
            if (parent is null)
            {
                if (level != 1 || RootDigit[rootType] != code) errors.Add($"root {code} must be level 1 with the code of {rootType}");
            }
            else if (level != (int)parent["level"]! + 1) errors.Add($"{code}: level {level} under a level {(int)parent["level"]!} parent");
            if (rootType != root) errors.Add($"{code}: root_type {rootType} under root {root}");
            if (!code.StartsWith(RootDigit[root], StringComparison.Ordinal)) errors.Add($"{code}: must start with {RootDigit[root]}");
            if (isGroup != level < 4) errors.Add($"{code}: level {level} must {(level < 4 ? "" : "not ")}be a group");
            if (a["account_type"] is { } t)
            {
                if (level < 4) errors.Add($"{code}: a group cannot have an account type");
                else if (!ValidRoots.TryGetValue((string)t!, out var ok) || !ok.Contains(rootType)) errors.Add($"{code}: type {t} not valid for {rootType}");
            }
            if (a["default_account_key"] is { } k)
            {
                if (level != 4 || a["is_default_account"]?.GetValue<bool>() != true) errors.Add($"{code}: default key on a group or without is_default_account");
                if (!keys.TryAdd((string)k!, code)) errors.Add($"default key {k} used twice ({keys[(string)k!]}, {code})");
            }
            foreach (var c in a["children"]?.AsArray() ?? []) Walk(c!, a, root);
        }
        foreach (var r in roots) Walk(r!, null, (string)r!["root_type"]!);

        errors.Should().BeEmpty();
        count.Should().Be(expectedCount);
        keys.Keys.Should().BeEquivalentTo(DefaultKeys, "every pack assigns all 16 A42 defaults");
        keys["DEFAULT_OPENING_BALANCE"].Should().Be("3900", "A42 D-9: 3900 is Opening Balance Equity");
        codes.Should().Contain(["39", "390", "3900"]);

        // The pack is the A42 template file verbatim (D-12), so the GL wizard and the setup wizard offer the same chart.
        var template = JsonNode.Parse(File.ReadAllText(Path.Combine(AccountingTemplates, itemsFile)))!;
        coa.ToJsonString().Should().Be(template.ToJsonString());
    }

    [Fact]
    public void Ae_and_Sa_items_files_are_wired_in_templates_json_when_SEED_FIN_has_set_itemsFile()
    {
        var headers = JsonNode.Parse(File.ReadAllText(Path.Combine(AccountingTemplates, "templates.json")))!.AsArray();
        foreach (var code in new[] { "AE_GENERAL", "SA_GENERAL" })
        {
            var h = headers.Single(x => (string)x!["templateCode"]! == code)!;
            var items = h["itemsFile"]?.GetValue<string>();
            if (items is not null) items.Should().Be(code + ".json");
            File.Exists(Path.Combine(AccountingTemplates, code + ".json")).Should().BeTrue();
        }
    }

    // ── TAX / CURRENCY / FISCAL ───────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("PK_Trading", "GST18:18,FED16:16,WHT_G:4.5,WHT_S:8,INPUT18:18,GST0:0")]
    [InlineData("AE_Trading", "VAT5:5,VAT0:0,INVAT5:5")]
    [InlineData("SA_Trading", "VAT15:15,VAT0:0,INVAT15:15")]
    [InlineData("GLOBAL_GLOBAL", "NOTAX:0")]
    public void Tax_pack_has_the_register_rates_and_is_unverified(string pack, string expected)
    {
        var tax = Load(pack, SetupCategories.Tax);
        ((bool)tax["verified"]!).Should().BeFalse("D-13: statutory rates ship unverified (check with tax adviser)");
        var codes = tax["taxCodes"]!.AsArray();
        string.Join(",", codes.Select(c => $"{c!["code"]}:{(decimal)c["rate"]!:0.##}")).Should().Be(expected);
        foreach (var usage in new[] { "SALES", "PURCHASE", "BOTH" })
            codes.Count(c => (string)c!["usage"]! == usage && c["isDefault"]?.GetValue<bool>() == true).Should().BeLessThanOrEqualTo(1, usage);
    }

    [Theory]
    [InlineData("PK", "PKR", "USD,AED,SAR,GBP,EUR", 7)]
    [InlineData("AE", "AED", "USD,GBP,EUR,INR", 1)]
    [InlineData("SA", "SAR", "USD,AED,GBP,EUR", 1)]
    public void Country_packs_have_their_currency_and_fiscal_start(string cc, string baseCode, string additional, int startMonth)
    {
        foreach (var pack in new[] { cc + "_Trading", cc + "_GLOBAL" })
        {
            var cur = Load(pack, SetupCategories.Currency);
            ((string)cur["base"]!["code"]!).Should().Be(baseCode);
            string.Join(",", cur["additional"]!.AsArray().Select(c => (string)c!["code"]!)).Should().Be(additional);
            ((int)Load(pack, SetupCategories.Fiscal)["startMonth"]!).Should().Be(startMonth);
            Load(pack, SetupCategories.Tax).ToJsonString().Should().Be(Load(cc + "_Trading", SetupCategories.Tax).ToJsonString());
        }
        var global = Load("GLOBAL_GLOBAL", SetupCategories.Currency);
        ((string)global["base"]!["code"]!).Should().Be("USD");
        global["additional"]!.AsArray().Should().BeEmpty();
        ((int)Load("GLOBAL_GLOBAL", SetupCategories.Fiscal)["startMonth"]!).Should().Be(1);
    }

    // ── the rest of Appendix A ────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("PK_Trading")]
    [InlineData("AE_Trading")]
    [InlineData("SA_Trading")]
    [InlineData("GLOBAL_GLOBAL")]
    public void Appendix_A_counts(string pack)
    {
        Load(pack, SetupCategories.PaymentTerms)["terms"]!.AsArray().Select(t => (string)t!["code"]!)
            .Should().Equal("COD", "NET15", "NET30", "NET60", "2_10_NET30");

        var groups = Load(pack, SetupCategories.Uom)["groups"]!.AsArray();
        groups.Select(g => (string)g!["name"]!).Should().Equal("Weight", "Count", "Volume", "Length");
        var units = groups.SelectMany(g => g!["units"]!.AsArray()).Select(u => (string)u!["code"]!).ToList();
        units.Should().HaveCount(16).And.OnlyHaveUniqueItems();
        foreach (var g in groups) g!["units"]!.AsArray().Count(u => u!["isBase"]?.GetValue<bool>() == true).Should().Be(1);

        Load(pack, SetupCategories.ProductCategories)["categories"]!.AsArray().Should().HaveCount(8);
        Load(pack, SetupCategories.DocNumbering)["sequences"]!.AsArray().Select(s => (string)s!["documentType"]!)
            .Should().BeEquivalentTo("SaleOrder", "PurchaseOrder", "SalesInvoice", "Quotation", "GoodsReceipt", "PaymentVoucher");
        Load(pack, SetupCategories.Warehouse)["zoneTypes"]!.AsArray().Select(z => (string)z!["code"]!)
            .Should().Equal("RECEIVING", "STORAGE", "DISPATCH", "QUALITY_HOLD");
        Load(pack, SetupCategories.DocTemplates)["templates"]!.AsArray().Select(t => (string)t!["templateType"]!)
            .Should().BeEquivalentTo(DocumentTemplateTypes.All);
        Load(pack, SetupCategories.EmailTemplates)["templates"]!.AsArray().Select(t => (string)t!["templateType"]!)
            .Should().BeEquivalentTo(EmailTemplateTypes.All);
    }

    [Theory]
    [InlineData("PK_Trading", "0,50000,500000")]
    [InlineData("GLOBAL_GLOBAL", "0,10000,50000,200000")]
    public void Po_approval_levels_start_at_zero_and_rise(string pack, string thresholds)
    {
        var rules = Load(pack, SetupCategories.ApprovalRules)["rules"]!.AsArray();
        var po = rules.Single(r => (string)r!["documentType"]! == "PurchaseOrder")!;
        var levels = po["levels"]!.AsArray();
        string.Join(",", levels.Select(l => ((decimal)l!["minAmount"]!).ToString("0"))).Should().Be(thresholds);
        levels.Select(l => (int)l!["level"]!).Should().BeInAscendingOrder();
        levels.Select(l => (string)l!["approverRole"]!).Should().NotContain("AUTO");
        // D-91: the expense rule is live — HRM supplies level 1 (the named approver), finance approves the larger claims.
        var expense = rules.Single(r => (string)r!["documentType"]! == "ExpenseClaim")!;
        expense["afterA49"].Should().BeNull();
        ((string)expense["interfaceCode"]!).Should().Be("EXPENSE_CLAIM");
        string.Join(",", expense["levels"]!.AsArray().Select(l => ((decimal)l!["minAmount"]!).ToString("0.##"))).Should().Be("0,10000.01");
        expense["levels"]!.AsArray().Select(l => (string)l!["approverRole"]!).Should().Equal("HR_MANAGER", "FINANCE_MANAGER");
    }

    [Theory]
    [InlineData("PK_Trading")]
    [InlineData("GLOBAL_GLOBAL")]
    public void Roles_use_real_permission_and_module_codes(string pack)
    {
        var permissions = Constants(typeof(PermissionCodes));
        var modules = Constants(typeof(ModuleCodes));
        var roles = Load(pack, SetupCategories.Roles)["roles"]!.AsArray();
        roles.Select(r => (string)r!["code"]!).Should().BeEquivalentTo(
            "ORG_ADMIN", "SALES_MANAGER", "SALES_REP", "PURCHASE_OFFICER", "PROCUREMENT_MANAGER", "WAREHOUSE_OPERATOR", "INVENTORY_MANAGER", "FINANCE_OFFICER",
            "HR_MANAGER", "HR_OFFICER");
        // D-92: the HR roles need MODULE_HRM, and HR_OFFICER never carries salary, payroll or sensitive-identity permissions.
        foreach (var code in new[] { "HR_MANAGER", "HR_OFFICER" })
            roles.Single(r => (string)r!["code"]! == code)!["requiredModules"]!.AsArray().Select(x => (string)x!).Should().Equal("MODULE_HRM");
        var officer = roles.Single(r => (string)r!["code"]! == "HR_OFFICER")!["permissions"]!.AsArray().Select(x => (string)x!).ToList();
        officer.Should().NotContain(["HRM_SALARY_VIEW", "HRM_SALARY_EDIT", "HRM_PAYROLL_VIEW", "HRM_PAYROLL_RUN", "HRM_PAYROLL_PAY", "HRM_EMPLOYEE_SENSITIVE_VIEW", "HRM_BANK_VIEW", "HRM_STATUTORY_VERIFY", "HRM_PAYSLIP_EMAIL"]);
        officer.Should().Contain(["HRM_EMPLOYEE_VIEW", "HRM_LEAVE_APPROVE", "HRM_SELF_SERVICE"]);
        roles.Single(r => (string)r!["code"]! == "HR_MANAGER")!["permissions"]!.AsArray().Select(x => (string)x!).Should().BeEquivalentTo(Constants(typeof(PermissionCodes)).Where(p => p.StartsWith("HRM_")), "the HR manager holds every HR code (AuthDataSeeder.HrManagerCodes)");
        foreach (var r in roles)
        {
            foreach (var p in r!["permissions"]!.AsArray().Select(x => (string)x!))
                (p == "ALL" || permissions.Contains(p)).Should().BeTrue($"{r["code"]}: permission {p} must be a PermissionCodes constant");
            foreach (var m in r["requiredModules"]!.AsArray().Select(x => (string)x!))
                modules.Should().Contain(m, $"{r["code"]}: module {m}");
        }
    }

    private static HashSet<string> Constants(Type t) =>
        t.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f is { IsLiteral: true } && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();

    // ── fallback chain (D-4, TS-50-025) ───────────────────────────────────────────────────────────────

    private static string? Resolve(string country, string industry, string category)
    {
        foreach (var (c, i) in new[] { (country, industry), (country, "GLOBAL"), ("GLOBAL", industry), ("GLOBAL", "GLOBAL") })
            if (File.Exists(Path.Combine(PacksDir, $"{c}_{i}", category + ".json"))) return $"{c}_{i}";
        return null;
    }

    [Theory]
    [InlineData("AE", "Hospitality")]
    [InlineData("SA", "Agriculture")]
    [InlineData("PK", "Agriculture")]
    [InlineData("US", "Trading")]
    public void Every_category_resolves_through_the_fallback_chain(string country, string industry)
    {
        foreach (var category in AllCategories)
        {
            var from = Resolve(country, industry, category);
            from.Should().NotBeNull($"{country}+{industry} {category}");
            var expected = CountryOnly.Contains(category) && country is "PK" or "AE" or "SA" ? $"{country}_GLOBAL" : "GLOBAL_GLOBAL";
            from.Should().Be(expected, $"{country}+{industry} {category}");
        }
        Resolve("PK", "Trading", SetupCategories.Coa).Should().Be("PK_Trading");
    }

    [Theory]
    [InlineData("PK", "Trading", "PK_GLOBAL")]
    [InlineData("PK", "SERVICES", "PK_GLOBAL")]
    [InlineData("AE", "Trading", null)]
    [InlineData("SA", "Retail", null)]
    [InlineData("US", "Trading", null)]
    public void Hrm_defaults_resolve_for_Pakistan_only(string country, string industry, string? expected)
    {
        Resolve(country, industry, SetupCategories.Hrm).Should().Be(expected, "no tax slabs are invented for a country the pack does not cover");
    }

    [Fact]
    public void The_hrm_pack_is_unverified_and_every_slab_range_is_contiguous()
    {
        var hrm = Load("PK_GLOBAL", SetupCategories.Hrm);
        hrm["verified"]!.GetValue<bool>().Should().BeFalse();
        foreach (var table in hrm["taxSlabTables"]!.AsArray())
        {
            var slabs = table!["slabs"]!.AsArray().Select(s => (From: (decimal)s!["from"]!, To: (decimal?)s["to"])).ToList();
            slabs[0].From.Should().Be(0m);
            for (var i = 1; i < slabs.Count; i++) slabs[i].From.Should().Be(slabs[i - 1].To, "slab " + i);
            slabs[^1].To.Should().BeNull();
        }
    }
}

/// <summary>The JSON Schema subset the pack schemas use (no schema library in the repo).</summary>
internal static class MiniSchema
{
    public static void Validate(JsonNode? value, JsonNode schema, JsonNode rootSchema, string path, List<string> errors)
    {
        if (schema["$ref"] is { } refNode)
        {
            var target = rootSchema;
            foreach (var part in ((string)refNode!).TrimStart('#', '/').Split('/')) target = target![part]!;
            Validate(value, target!, rootSchema, path, errors);
            return;
        }

        if (schema["type"] is { } typeNode)
        {
            var types = typeNode is JsonArray a ? a.Select(t => (string)t!).ToArray() : [(string)typeNode!];
            if (!types.Any(t => Is(value, t))) { errors.Add($"{path}: expected {string.Join("|", types)}, got {Kind(value)}"); return; }
        }
        if (schema["enum"] is JsonArray en && !en.Any(e => JsonNode.DeepEquals(e, value)))
            errors.Add($"{path}: '{value?.ToJsonString()}' is not one of {en.ToJsonString()}");
        if (schema["const"] is { } cn && !JsonNode.DeepEquals(cn, value)) errors.Add($"{path}: must be {cn.ToJsonString()}");

        switch (value)
        {
            case JsonObject obj:
                var props = schema["properties"] as JsonObject;
                foreach (var req in (schema["required"] as JsonArray ?? []).Select(r => (string)r!))
                    if (!obj.ContainsKey(req)) errors.Add($"{path}: missing required '{req}'");
                foreach (var (k, v) in obj)
                {
                    if (props?[k] is { } ps) Validate(v, ps, rootSchema, $"{path}.{k}", errors);
                    else if (schema["additionalProperties"]?.GetValue<bool>() == false) errors.Add($"{path}: unknown property '{k}'");
                }
                break;
            case JsonArray arr:
                if (schema["minItems"] is { } min && arr.Count < (int)min) errors.Add($"{path}: fewer than {min} items");
                if (schema["maxItems"] is { } max && arr.Count > (int)max) errors.Add($"{path}: more than {max} items");
                if (schema["items"] is { } items) for (var i = 0; i < arr.Count; i++) Validate(arr[i], items, rootSchema, $"{path}[{i}]", errors);
                break;
            case JsonValue v when v.TryGetValue<string>(out var s):
                if (schema["minLength"] is { } mnl && s.Length < (int)mnl) errors.Add($"{path}: shorter than {mnl}");
                if (schema["maxLength"] is { } mxl && s.Length > (int)mxl) errors.Add($"{path}: longer than {mxl}");
                if (schema["pattern"] is { } pat && !Regex.IsMatch(s, (string)pat!)) errors.Add($"{path}: '{s}' does not match {pat}");
                break;
            case JsonValue v when v.GetValueKind() == JsonValueKind.Number:
                var d = v.GetValue<decimal>();
                if (schema["minimum"] is { } mn && d < (decimal)mn) errors.Add($"{path}: {d} < minimum {mn}");
                if (schema["maximum"] is { } mx && d > (decimal)mx) errors.Add($"{path}: {d} > maximum {mx}");
                if (schema["exclusiveMinimum"] is { } emn && d <= (decimal)emn) errors.Add($"{path}: {d} <= exclusiveMinimum {emn}");
                break;
        }
    }

    private static string Kind(JsonNode? v) => v is null ? "null" : v.GetValueKind().ToString();

    private static bool Is(JsonNode? v, string type) => type switch
    {
        "null" => v is null,
        "object" => v is JsonObject,
        "array" => v is JsonArray,
        "string" => v is JsonValue s && s.GetValueKind() == JsonValueKind.String,
        "boolean" => v is JsonValue b && b.GetValueKind() is JsonValueKind.True or JsonValueKind.False,
        "number" => v is JsonValue n && n.GetValueKind() == JsonValueKind.Number,
        "integer" => v is JsonValue i && i.GetValueKind() == JsonValueKind.Number && i.GetValue<decimal>() % 1 == 0,
        _ => false,
    };
}
