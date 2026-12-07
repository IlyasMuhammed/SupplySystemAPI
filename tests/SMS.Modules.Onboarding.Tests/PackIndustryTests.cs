using System.Text.Json.Nodes;
using FluentAssertions;
using SMS.Modules.Onboarding.Services.Defaults;
using Xunit;

namespace SMS.Modules.Onboarding.Tests;

/// <summary>
/// A51 P5 — the MANUFACTURING / SERVICES / RETAIL packs (PK_* and GLOBAL_*): COA, PRODUCT_CATEGORIES, WAREHOUSE. Schema
/// validity is covered for every pack file by <see cref="PackValidationTests.Pack_matches_its_schema"/>; this adds the A42 chart
/// rules, the 16 role tags, the industry-specific accounts, the zone / category shape and the fallback resolution.
/// </summary>
public sealed class PackIndustryTests
{
    private static readonly string PacksDir = Path.Combine(FindRepoRoot(), "src", "SMS.Modules.Onboarding", "Packs");

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "SMS.Modules.Onboarding", "Packs"))) return dir.FullName;
        for (var dir = new DirectoryInfo(Path.GetDirectoryName(SourceFile()) ?? ""); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "SMS.Modules.Onboarding", "Packs"))) return dir.FullName;
        throw new InvalidOperationException("Packs folder not found.");
    }

    private static string SourceFile([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

    private static JsonNode Load(string pack, string category) => JsonNode.Parse(File.ReadAllText(Path.Combine(PacksDir, pack, category + ".json")))!;

    public static IEnumerable<object[]> Packs() =>
        from prefix in new[] { "PK", "GLOBAL" }
        from industry in new[] { "MANUFACTURING", "SERVICES", "RETAIL" }
        select new object[] { $"{prefix}_{industry}", industry };

    private static readonly string[] DefaultKeys =
    [
        "DEFAULT_RECEIVABLE", "DEFAULT_PAYABLE", "DEFAULT_CASH", "DEFAULT_BANK", "DEFAULT_REVENUE", "DEFAULT_COGS", "DEFAULT_TAX_RECEIVABLE",
        "DEFAULT_TAX_PAYABLE", "DEFAULT_INVENTORY", "DEFAULT_PURCHASE", "DEFAULT_DISCOUNT_GIVEN", "DEFAULT_DISCOUNT_RECEIVED",
        "DEFAULT_RETAINED_EARNINGS", "DEFAULT_OPENING_BALANCE", "DEFAULT_EXCHANGE_GAIN_LOSS", "DEFAULT_ROUNDING",
    ];

    private static readonly Dictionary<string, string> RootDigit = new() { ["Asset"] = "1", ["Liability"] = "2", ["Equity"] = "3", ["Revenue"] = "4", ["Expense"] = "5" };

    private static readonly Dictionary<string, string[]> ValidRoots = new()
    {
        ["Cash"] = ["Asset"], ["Bank"] = ["Asset"], ["Receivable"] = ["Asset"], ["OtherCurrentAsset"] = ["Asset"], ["FixedAsset"] = ["Asset"],
        ["AccumulatedDepreciation"] = ["Asset"], ["Payable"] = ["Liability"], ["OtherCurrentLiability"] = ["Liability"],
        ["LongTermLiability"] = ["Liability"], ["Equity"] = ["Equity"], ["Revenue"] = ["Revenue"], ["OtherIncome"] = ["Revenue"],
        ["CostOfGoodsSold"] = ["Expense"], ["Expense"] = ["Expense"], ["OtherExpense"] = ["Expense"], ["Tax"] = ["Asset", "Liability"],
        ["Depreciation"] = ["Expense"],
    };

    private static (Dictionary<string, JsonNode> ByCode, Dictionary<string, string> Keys, List<string> Errors) Walk(JsonNode coa)
    {
        var byCode = new Dictionary<string, JsonNode>();
        var keys = new Dictionary<string, string>();
        var errors = new List<string>();
        void Visit(JsonNode a, JsonNode? parent, string root)
        {
            var code = (string)a["code"]!;
            var level = (int)a["level"]!;
            var rootType = (string)a["root_type"]!;
            var isGroup = (bool)a["is_group"]!;
            if (!byCode.TryAdd(code, a)) errors.Add($"duplicate code {code}");
            if (parent is null) { if (level != 1 || RootDigit[rootType] != code) errors.Add($"root {code}"); }
            else if (level != (int)parent["level"]! + 1) errors.Add($"{code}: level {level} under level {(int)parent["level"]!}");
            if (rootType != root) errors.Add($"{code}: root_type {rootType} under {root}");
            if (!code.StartsWith(RootDigit[root], StringComparison.Ordinal)) errors.Add($"{code}: wrong root digit");
            if (isGroup != level < 4) errors.Add($"{code}: group/leaf mismatch at level {level}");
            if (a["account_type"] is { } t)
            {
                if (level < 4) errors.Add($"{code}: a group has an account type");
                else if (!ValidRoots.TryGetValue((string)t!, out var ok) || !ok.Contains(rootType)) errors.Add($"{code}: type {t} invalid for {rootType}");
            }
            else if (level == 4) errors.Add($"{code}: a leaf needs an account type");
            if (a["default_account_key"] is { } k)
            {
                if (level != 4 || a["is_default_account"]?.GetValue<bool>() != true) errors.Add($"{code}: default key without is_default_account or on a group");
                if (!keys.TryAdd((string)k!, code)) errors.Add($"default key {k} used twice");
            }
            foreach (var c in a["children"]?.AsArray() ?? []) Visit(c!, a, root);
        }
        foreach (var r in coa["accounts"]!.AsArray()) Visit(r!, null, (string)r!["root_type"]!);
        return (byCode, keys, errors);
    }

    [Theory]
    [MemberData(nameof(Packs))]
    public void Coa_codes_are_unique_parents_exist_and_every_role_tag_is_present(string pack, string industry)
    {
        var coa = Load(pack, "COA");
        var (byCode, keys, errors) = Walk(coa);

        errors.Should().BeEmpty();
        ((string)coa["template_code"]!).Should().Be(pack);
        coa["accounts"]!.AsArray().Select(r => (string)r!["code"]!).Should().BeEquivalentTo("1", "2", "3", "4", "5");
        keys.Keys.Should().BeEquivalentTo(DefaultKeys, "all 16 A42 default-account roles are assigned");
        keys["DEFAULT_OPENING_BALANCE"].Should().Be("3900");
        byCode.Should().ContainKeys("39", "390", "3900");
        // Parent of every account exists by construction (nested), and a leaf's parent is a level-3 group.
        foreach (var a in byCode.Values.Where(a => (int)a["level"]! == 4))
            ((int)a.Parent!.Parent!["level"]!).Should().Be(3);
        byCode.Count.Should().BeInRange(100, 140, industry);
    }

    [Theory]
    [InlineData("PK_MANUFACTURING", "1134", "1135", "1136", "2115", "5115", "5116", "5117", "5118", "5119", "4118")]
    [InlineData("GLOBAL_MANUFACTURING", "1134", "1135", "1136", "2115", "5115", "5116", "5117", "5118", "5119", "4118")]
    [InlineData("PK_SERVICES", "1125", "2116", "4111", "4112", "4116", "4117", "5115", "5116", "5117")]
    [InlineData("GLOBAL_SERVICES", "1125", "2116", "4111", "4112", "4116", "4117", "5115", "5116", "5117")]
    [InlineData("PK_RETAIL", "1115", "1116", "1117", "1118", "1134", "2116", "2117", "4116", "5115", "5239", "5316")]
    [InlineData("GLOBAL_RETAIL", "1115", "1116", "1117", "1118", "1134", "2116", "2117", "4116", "5115", "5239", "5316")]
    public void Each_industry_chart_has_its_own_accounts(string pack, params string[] codes)
    {
        var (byCode, _, _) = Walk(Load(pack, "COA"));
        byCode.Keys.Should().Contain(codes);
    }

    [Theory]
    [InlineData("PK_MANUFACTURING", "1131", "1132", "5115")] // WIP, raw material, finished goods, production cost
    [InlineData("GLOBAL_MANUFACTURING", "1131", "1132", "5115")]
    public void Manufacturing_holds_raw_material_and_finished_goods_and_defaults_inventory_to_raw_material(string pack, params string[] codes)
    {
        var (byCode, keys, _) = Walk(Load(pack, "COA"));
        byCode.Keys.Should().Contain(codes);
        keys["DEFAULT_INVENTORY"].Should().Be("1131");
    }

    [Theory]
    [InlineData("PK_SERVICES")]
    [InlineData("GLOBAL_SERVICES")]
    public void Services_has_no_raw_material_or_finished_goods_and_revenue_is_service_fees(string pack)
    {
        var (byCode, keys, _) = Walk(Load(pack, "COA"));
        byCode.Keys.Should().NotContain(["1131", "1132", "1134", "5113", "5114"]);
        keys["DEFAULT_REVENUE"].Should().Be("4111");
        ((string)byCode["4111"]["name"]!).Should().Contain("Service");
        ((string)byCode[keys["DEFAULT_COGS"]]["name"]!).Should().Be("Cost of Services");
    }

    [Theory]
    [InlineData("PK_RETAIL")]
    [InlineData("GLOBAL_RETAIL")]
    public void Retail_has_pos_till_and_card_clearing_and_no_production_stock(string pack)
    {
        var (byCode, keys, _) = Walk(Load(pack, "COA"));
        ((string)byCode["1115"]["account_type"]!).Should().Be("Cash");
        ((string)byCode["1116"]["account_type"]!).Should().Be("OtherCurrentAsset", "card clearing is not a bank account");
        byCode.Keys.Should().NotContain(["1131", "1132"]);
        keys["DEFAULT_INVENTORY"].Should().Be("1133");
        keys["DEFAULT_CASH"].Should().Be("1112");
    }

    [Theory]
    [MemberData(nameof(Packs))]
    public void Warehouse_zones_are_unique_and_match_the_industry(string pack, string industry)
    {
        var w = Load(pack, "WAREHOUSE");
        var zones = w["zoneTypes"]!.AsArray().Select(z => (string)z!["code"]!).ToList();
        zones.Should().OnlyHaveUniqueItems();
        switch (industry)
        {
            case "MANUFACTURING": zones.Should().Equal("RAW_MATERIAL", "WIP", "FINISHED_GOODS", "QUALITY_CONTROL"); break;
            case "RETAIL": zones.Should().Contain(["SALES_FLOOR", "BACK_ROOM"]); break;
            default: zones.Should().HaveCount(1, "a service business needs at most a supplies store"); break;
        }
        ((string)w["defaultWarehouse"]!["code"]!).Should().NotBeNullOrEmpty();
    }

    [Theory]
    [MemberData(nameof(Packs))]
    public void Product_categories_have_unique_codes_at_every_level(string pack, string industry)
    {
        var codes = new List<string>();
        void Visit(JsonNode c) { codes.Add((string)c["code"]!); foreach (var k in c["children"]?.AsArray() ?? []) Visit(k!); }
        foreach (var c in Load(pack, "PRODUCT_CATEGORIES")["categories"]!.AsArray()) Visit(c!);
        codes.Should().OnlyHaveUniqueItems(industry);
        codes.Count.Should().BeGreaterThan(5);
    }

    [Theory]
    [MemberData(nameof(Packs))]
    public void Industry_packs_carry_only_the_three_categories_so_the_rest_falls_back(string pack, string industry)
    {
        Directory.GetFiles(Path.Combine(PacksDir, pack), "*.json").Select(Path.GetFileNameWithoutExtension)
            .Should().BeEquivalentTo(["COA", "PRODUCT_CATEGORIES", "WAREHOUSE"], industry);
    }

    [Fact]
    public void Resolution_prefers_the_country_industry_pack_then_the_global_industry_pack_then_general()
    {
        // (country, industry) -> chain levels, most specific first, over the built-in pack keys.
        var keys = new PackCatalog().Packs.Select(p => (p.CountryCode, p.IndustryType, p.DataCategory)).ToHashSet();
        string? From(string country, string industry, string category)
        {
            foreach (var (c, i) in SetupDefaultsService.Chain(country, industry))
                if (keys.Contains((c, i, category))) return $"{c}/{i}";
            return null;
        }
        From("PK", "manufacturing", "COA").Should().Be("PK/MANUFACTURING");
        From("AE", "Manufacturing", "COA").Should().Be("GLOBAL/MANUFACTURING", "no AE pack: the global industry chart answers");
        From("PK", "Retail", "WAREHOUSE").Should().Be("PK/RETAIL");
        From("PK", "Retail", "ROLES").Should().Be("GLOBAL/GLOBAL");
        From("PK", "Retail", "TAX").Should().Be("PK/GLOBAL");
        From("PK", "Trading", "COA").Should().Be("PK/TRADING");
    }
}
