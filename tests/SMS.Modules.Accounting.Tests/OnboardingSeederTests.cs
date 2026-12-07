using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SMS.Modules.Accounting.Domain;
using SMS.Modules.Accounting.Onboarding;
using SMS.Modules.Accounting.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Accounting.Tests;

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>A50 SEED-FIN — COA (+ account roles) and FISCAL setup seeders (D-12, D-51, D-52).</summary>
public sealed class CoaSetupSeederTests
{
    private static JsonElement Pack(string file = "PK_GENERAL.json") => JsonDocument.Parse(TemplateSeeder.ReadEmbedded(file)!).RootElement.Clone();

    private static CoaSetupSeeder Seeder(AccountingHarness h) => h.Services.GetServices<ISetupCategorySeeder>().OfType<CoaSetupSeeder>().Single();

    private static SetupSeedContext Ctx(SetupApplyResult? previous = null, params SeededRecordRef[] more) =>
        new() { UserId = 1, Version = 1, AlreadySeeded = (previous?.Seeded ?? []).Concat(more).ToList() };

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void Registered_with_the_general_ledger_module_and_validates_the_A42_rules()
    {
        using var h = new AccountingHarness();
        var seeder = Seeder(h);
        seeder.Category.Should().Be(SetupCategories.Coa);
        seeder.RequiresModule.Should().Be(ModuleCodes.GeneralLedger);
        seeder.ValidatePayload(Pack()).Should().BeEmpty();
        seeder.ValidatePayload(Pack("AE_GENERAL.json")).Should().BeEmpty();
        seeder.ValidatePayload(Pack("SA_GENERAL.json")).Should().BeEmpty();
        seeder.ValidatePayload(Json("""{"accounts":[{"code":"1","name":"Assets","root_type":"Asset","level":1,"is_group":true}]}"""))
            .Should().Contain(e => e.StartsWith("R2"), "every root type is required");
        h.Services.GetServices<IImportTarget>().OfType<GlOpeningBalanceImportTarget>().Should().ContainSingle();
    }

    [Fact]
    public async Task Empty_chart_uses_the_replace_path_assigns_roles_and_a_second_apply_creates_nothing()
    {
        using var h = new AccountingHarness();
        var seeder = Seeder(h);

        var preview = await seeder.PreviewAsync(Pack(), Ctx());
        preview.InPayload.Should().Be(110);
        preview.AlreadyPresent.Should().Be(0);

        var first = await seeder.ApplyAsync(Pack(), Ctx());
        first.Created.Should().Be(110);
        first.Seeded.Should().HaveCount(110).And.OnlyContain(s => !s.Reused);
        (await h.Db.ChartOfAccounts.IgnoreQueryFilters().CountAsync(a => a.OrganizationId == h.Org && a.IsActive)).Should().Be(110);
        var defaults = await h.Db.AccountingDefaults.IgnoreQueryFilters().Where(d => d.OrganizationId == h.Org).ToListAsync();
        defaults.Should().OnlyContain(d => d.AccountId != null, "PK_GENERAL marks all 16 role keys (+3900)");

        h.NewScope();
        var second = await Seeder(h).ApplyAsync(Pack(), Ctx(first));
        second.Created.Should().Be(0);
        second.Skipped.Should().Be(110);
        second.Seeded.Should().BeEmpty("all are already in provenance");
        (await Seeder(h).PreviewAsync(Pack(), Ctx(first))).AlreadyPresent.Should().Be(110);
    }

    [Fact]
    public async Task Merge_resolves_parents_by_code_never_changes_existing_accounts_and_assigns_only_unassigned_roles()
    {
        using var h = new AccountingHarness();
        var chart = await h.SeedChartAsync(null, AccountingHarness.StandardLeaves);
        await h.Get<IAccountingInitializer>().EnsureAsync(h.Org);
        var bank = await h.Db.AccountingDefaults.IgnoreQueryFilters().SingleAsync(d => d.OrganizationId == h.Org && d.DefaultKey == DefaultKeys.Bank);
        bank.AccountId = chart["1112"].Id;
        chart["1111"].AccountName = "My petty cash";
        await h.Db.SaveChangesAsync();

        var payload = Json("""
        { "accounts": [
          { "code": "1", "name": "Assets", "root_type": "Asset", "level": 1, "is_group": true, "children": [
            { "code": "11", "name": "Current", "root_type": "Asset", "level": 2, "is_group": true, "children": [
              { "code": "111", "name": "Cash", "root_type": "Asset", "level": 3, "is_group": true, "children": [
                { "code": "1111", "name": "Petty Cash", "root_type": "Asset", "level": 4, "is_group": false, "account_type": "Cash" },
                { "code": "1119", "name": "Cash in Hand", "root_type": "Asset", "level": 4, "is_group": false, "account_type": "Cash",
                  "is_default_account": true, "default_account_key": "DEFAULT_CASH" },
                { "code": "1118", "name": "Second bank", "root_type": "Asset", "level": 4, "is_group": false, "account_type": "Bank",
                  "is_default_account": true, "default_account_key": "DEFAULT_BANK" } ] },
              { "code": "112", "name": "Receivables", "root_type": "Asset", "level": 3, "is_group": true, "children": [
                { "code": "1121", "name": "Trade debtors", "root_type": "Asset", "level": 4, "is_group": false, "account_type": "Receivable" } ] } ] } ] },
          { "code": "2", "name": "Liabilities", "root_type": "Liability", "level": 1, "is_group": true },
          { "code": "3", "name": "Equity", "root_type": "Equity", "level": 1, "is_group": true },
          { "code": "4", "name": "Revenue", "root_type": "Revenue", "level": 1, "is_group": true },
          { "code": "5", "name": "Expenses", "root_type": "Expense", "level": 1, "is_group": true }
        ] }
        """);
        var seeder = Seeder(h);
        seeder.ValidatePayload(payload).Should().BeEmpty();

        var result = await seeder.ApplyAsync(payload, Ctx());
        h.NewScope();
        var all = await h.Db.ChartOfAccounts.IgnoreQueryFilters().Where(a => a.OrganizationId == h.Org && a.IsActive).ToListAsync();
        var byCode = all.ToDictionary(a => a.AccountCode);

        result.Created.Should().Be(4, "1119, 1118 under the existing 111; the new group 112 under 11; 1121 under the new 112");
        byCode["1119"].ParentAccountId.Should().Be(byCode["111"].Id);
        byCode["1119"].MaterializedPath.Should().Be("/1/11/111/1119");
        byCode["112"].ParentAccountId.Should().Be(byCode["11"].Id);
        byCode["1121"].ParentAccountId.Should().Be(byCode["112"].Id);
        byCode["1121"].Level.Should().Be(4);
        byCode["1111"].AccountName.Should().Be("My petty cash", "existing accounts are never changed");
        result.Seeded.Should().Contain(s => s.NaturalKey == "1111" && s.Reused);

        var defaults = await h.Db.AccountingDefaults.IgnoreQueryFilters().Where(d => d.OrganizationId == h.Org).ToDictionaryAsync(d => d.DefaultKey);
        defaults[DefaultKeys.Cash].AccountId.Should().Be(byCode["1119"].Id, "unassigned → assigned");
        defaults[DefaultKeys.Bank].AccountId.Should().Be(byCode["1112"].Id, "already assigned → kept");
        defaults[DefaultKeys.OpeningBalance].AccountId.Should().Be(byCode["3900"].Id);
    }

    [Fact]
    public async Task Merge_skips_a_row_whose_parent_is_not_a_group_of_the_right_level()
    {
        using var h = new AccountingHarness();
        await h.SeedChartAsync(null, AccountingHarness.StandardLeaves);
        // 1111 is a leaf in the org; the payload makes it a group holding 11111 → 11111 cannot be placed.
        var payload = Json("""
        { "accounts": [
          { "code": "1", "name": "Assets", "root_type": "Asset", "level": 1, "is_group": true, "children": [
            { "code": "11", "name": "Current", "root_type": "Asset", "level": 2, "is_group": true, "children": [
              { "code": "1111", "name": "Cash group", "root_type": "Asset", "level": 3, "is_group": true, "children": [
                { "code": "11111", "name": "Till", "root_type": "Asset", "level": 4, "is_group": false, "account_type": "Cash" } ] } ] } ] },
          { "code": "2", "name": "L", "root_type": "Liability", "level": 1, "is_group": true },
          { "code": "3", "name": "E", "root_type": "Equity", "level": 1, "is_group": true },
          { "code": "4", "name": "R", "root_type": "Revenue", "level": 1, "is_group": true },
          { "code": "5", "name": "X", "root_type": "Expense", "level": 1, "is_group": true } ] }
        """);
        var result = await Seeder(h).ApplyAsync(payload, Ctx());
        result.Created.Should().Be(0);
        result.Warnings.Should().Contain(w => w.Contains("11111") && w.Contains("parent 1111"));
    }

    [Fact]
    public async Task Status_reports_modified_and_missing_and_overwrite_reverts_seeded_but_keeps_custom()
    {
        using var h = new AccountingHarness();
        var first = await Seeder(h).ApplyAsync(Pack(), Ctx());
        var petty = await h.AccountAsync("1111");
        petty.AccountName = "Renamed";
        var custom = new ChartOfAccount
        {
            OrganizationId = h.Org, AccountCode = "11199", AccountName = "Custom", Level = 4, RootType = RootTypes.Asset, IsGroup = false,
            AccountType = AccountTypes.Cash, ParentAccountId = petty.ParentAccountId, MaterializedPath = "/1/11/111/11199",
        };
        h.Db.ChartOfAccounts.Add(custom);
        await h.Db.SaveChangesAsync();
        h.NewScope();

        var status = await Seeder(h).GetStatusAsync(Ctx(first));
        status.SeededCount.Should().Be(110);
        status.CurrentCount.Should().Be(111);
        status.ModifiedKeys.Should().Equal("1111");

        var reset = await Seeder(h).ResetAsync(Pack(), SetupResetMode.Overwrite, Ctx(first));
        reset.Seeded.Should().Contain(s => s.NaturalKey == "1111");
        h.NewScope();
        (await h.AccountAsync("1111")).AccountName.Should().Be("Petty Cash");
        (await h.AccountAsync("11199")).AccountName.Should().Be("Custom");
        (await Seeder(h).GetStatusAsync(Ctx(first))).ModifiedKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task Full_reset_is_refused_once_a_fiscal_year_exists_and_references_list_it()
    {
        using var h = new AccountingHarness();
        var first = await Seeder(h).ApplyAsync(Pack(), Ctx());
        await h.AddFiscalYearAsync();
        h.NewScope();

        var refs = await Seeder(h).CheckReferencesAsync(Ctx(first));
        refs.ReferencedCount.Should().BeGreaterThan(0);
        refs.ReferencedKeys[0].Should().Be(ChartOfAccountsService.ReplaceRefusal);
        await FluentActions.Awaiting(() => Seeder(h).ResetAsync(Pack(), SetupResetMode.Full, Ctx(first)))
            .Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Full_reset_replaces_the_chart_when_nothing_blocks_it_and_custom_references_block_it()
    {
        using var h = new AccountingHarness();
        var first = await Seeder(h).ApplyAsync(Pack(), Ctx());
        (await Seeder(h).CheckReferencesAsync(Ctx(first))).ReferencedCount.Should().Be(0);

        var full = await Seeder(h).ResetAsync(Pack(), SetupResetMode.Full, Ctx(first));
        full.Created.Should().Be(110);
        full.RemovedKeys.Should().HaveCount(110);

        h.NewScope();
        var account = await h.AccountAsync("1112");
        account.HasTransactions = true;
        await h.Db.SaveChangesAsync();
        var refs = await Seeder(h).CheckReferencesAsync(Ctx(full));
        refs.ReferencedKeys.Should().Contain("1112");
    }

    [Fact]
    public async Task Another_organization_is_untouched()
    {
        using var h = new AccountingHarness();
        var other = Guid.NewGuid();
        await h.SeedChartAsync(other, AccountingHarness.StandardLeaves);
        await Seeder(h).ApplyAsync(Pack(), Ctx());
        (await h.Db.ChartOfAccounts.IgnoreQueryFilters().CountAsync(a => a.OrganizationId == other)).Should().Be(23);
        (await h.Db.ChartOfAccounts.IgnoreQueryFilters().CountAsync(a => a.OrganizationId == h.Org)).Should().Be(110);
    }
}

public sealed class FiscalSetupSeederTests
{
    private static readonly FixedClock Nov2026 = new(new DateTimeOffset(2026, 11, 9, 8, 0, 0, TimeSpan.Zero));

    private static FiscalSetupSeeder Seeder(AccountingHarness h) => new(h.Db, h.Fiscal(), h.Setup, Nov2026);
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();
    private static readonly JsonElement Pk = Json("""{"startMonth":7,"periodType":"Monthly","dateFormat":"DD/MM/YYYY","yearNamePattern":"FY {YYYY}-{YY}"}""");
    private static SetupSeedContext Ctx(SetupApplyResult? previous = null) => new() { UserId = 1, AlreadySeeded = previous?.Seeded ?? [] };

    [Fact]
    public async Task Creates_the_year_containing_today_once()
    {
        using var h = new AccountingHarness();
        var seeder = Seeder(h);
        seeder.ValidatePayload(Pk).Should().BeEmpty();
        (await seeder.PreviewAsync(Pk, Ctx())).Should().Match<SetupPreview>(p => p.InPayload == 1 && p.AlreadyPresent == 0);

        var first = await seeder.ApplyAsync(Pk, Ctx());
        first.Created.Should().Be(1);
        first.Seeded.Should().ContainSingle(s => s.NaturalKey == "2026-07-01");
        var year = await h.Db.FiscalYears.IgnoreQueryFilters().Include(y => y.Periods).SingleAsync(y => y.OrganizationId == h.Org);
        year.StartDate.Should().Be(new DateOnly(2026, 7, 1));
        year.EndDate.Should().Be(new DateOnly(2027, 6, 30));
        year.FiscalYearName.Should().Be("FY 2026-27");
        year.Periods.Should().HaveCount(13);

        h.NewScope();
        var second = await Seeder(h).ApplyAsync(Pk, Ctx(first));
        second.Created.Should().Be(0);
        second.Seeded.Should().BeEmpty();
        (await h.Db.FiscalYears.IgnoreQueryFilters().CountAsync(y => y.OrganizationId == h.Org)).Should().Be(1);
        (await Seeder(h).GetStatusAsync(Ctx(first))).ModifiedKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task Quarterly_gets_monthly_periods_with_a_warning_and_an_existing_year_is_left_alone()
    {
        using var h = new AccountingHarness();
        var quarterly = await Seeder(h).ApplyAsync(Json("""{"startMonth":1,"periodType":"Quarterly"}"""), Ctx());
        quarterly.Created.Should().Be(1);
        quarterly.Warnings.Should().Contain(FiscalSetupSeeder.QuarterlyWarning);

        using var h2 = new AccountingHarness();
        await h2.AddFiscalYearAsync();
        var skipped = await Seeder(h2).ApplyAsync(Pk, Ctx());
        skipped.Created.Should().Be(0);
        skipped.Warnings.Should().Contain(w => w.Contains("already exists"));
    }

    [Fact]
    public async Task Full_reset_recreates_an_unused_year_and_is_refused_once_a_journal_is_in_it()
    {
        using var h = new AccountingHarness();
        var first = await Seeder(h).ApplyAsync(Pk, Ctx());
        (await Seeder(h).CheckReferencesAsync(Ctx(first))).ReferencedCount.Should().Be(0);

        var full = await Seeder(h).ResetAsync(Pk, SetupResetMode.Full, Ctx(first));
        full.Created.Should().Be(1);
        full.RemovedKeys.Should().Equal("2026-07-01");
        h.NewScope();
        (await h.Db.FiscalYears.IgnoreQueryFilters().CountAsync(y => y.OrganizationId == h.Org)).Should().Be(1);

        await h.Db.CoaSetupStatuses.IgnoreQueryFilters().Where(s => s.OrganizationId == h.Org)
            .ForEachAsync(s => s.OpeningBalancesPostedAt = DateTime.UtcNow);
        await h.Db.SaveChangesAsync();
        (await Seeder(h).CheckReferencesAsync(Ctx(full))).ReferencedKeys.Should().Equal("2026-07-01");
        await FluentActions.Awaiting(() => Seeder(h).ResetAsync(Pk, SetupResetMode.Full, Ctx(full))).Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task A_year_the_wizard_did_not_create_counts_as_referenced()
    {
        using var h = new AccountingHarness();
        await h.AddFiscalYearAsync();
        (await Seeder(h).CheckReferencesAsync(Ctx())).ReferencedKeys.Should().Equal("2026-01-01");
    }
}

/// <summary>A50 D-24 / D-54 — GL_OPENING_BALANCE (TS-50-016 / TS-50-017 shape).</summary>
public sealed class GlOpeningBalanceImportTargetTests
{
    private static GlOpeningBalanceImportTarget Target(AccountingHarness h) =>
        new(h.Db, h.Opening(h.DateOf(new DateOnly(2026, 1, 1))), h.Get<IAccountingInitializer>());

    private static ImportRowInput Row(int n, string code, string? debit, string? credit, string? notes = null) =>
        new(n, new Dictionary<string, string?> { ["account_code"] = code, ["debit"] = debit, ["credit"] = credit, ["notes"] = notes }, null);

    private static ImportApplyRow Apply(ImportRowInput r) => new(r.RowNumber, r.Values, "CREATE", null);

    [Fact]
    public void Describes_an_opening_balance_profile_for_the_general_ledger()
    {
        using var h = new AccountingHarness();
        var def = Target(h).Describe();
        def.EntityType.Should().Be("GL_OPENING_BALANCE");
        def.IsOpeningBalance.Should().BeTrue();
        def.RequiresModule.Should().Be(ModuleCodes.GeneralLedger);
        def.Fields.Select(f => f.FieldName).Should().Equal("account_code", "debit", "credit", "notes");
    }

    [Fact]
    public async Task Unbalanced_file_is_rejected_on_every_row()
    {
        using var h = new AccountingHarness();
        await h.SeedChartAsync(null, AccountingHarness.StandardLeaves);
        var checks = await Target(h).ValidateAsync(h.Org, [Row(2, "1111", "1000", null), Row(3, "2111", null, "900")]);
        checks.Should().HaveCount(2).And.OnlyContain(c => c.Errors.Any(e => e.Code == GlOpeningBalanceImportTarget.UnbalancedCode));
        checks[0].Errors.Single().Message.Should().StartWith("Debits do not equal credits");
    }

    [Fact]
    public async Task Balanced_file_validates_and_lands_in_the_draft_without_posting()
    {
        using var h = new AccountingHarness();
        await h.SeedChartAsync(null, AccountingHarness.StandardLeaves);
        var rows = new[] { Row(2, "1111", "1000.50", null, "till"), Row(3, "1112", "500", ""), Row(4, "2111", null, "1500.50") };
        (await Target(h).ValidateAsync(h.Org, rows)).Should().OnlyContain(c => c.Errors.Count == 0 && c.ExistingEntityUuid == null);

        var outcomes = await Target(h).ApplyAsync(h.Org, 1, rows.Select(Apply).ToList());
        outcomes.Should().HaveCount(3).And.OnlyContain(o => o.Status == "IMPORTED");
        h.NewScope();
        var drafts = await h.Db.OpeningBalanceEntries.IgnoreQueryFilters().Include(e => e.Account).Where(e => e.OrganizationId == h.Org).ToListAsync();
        drafts.Should().HaveCount(3).And.OnlyContain(e => e.EntryStatus == OpeningEntryStatuses.Draft);
        drafts.Sum(e => e.DebitAmount).Should().Be(drafts.Sum(e => e.CreditAmount));
        drafts.Single(e => e.Account.AccountCode == "1111").Notes.Should().Be("till");
        (await h.Db.JournalEntries.IgnoreQueryFilters().AnyAsync(j => j.OrganizationId == h.Org)).Should().BeFalse("posting is a separate action");

        // a second import of the same accounts: refused rows (opening balances are never updated)
        var again = await Target(h).ValidateAsync(h.Org, rows);
        again.Should().OnlyContain(c => c.ExistingEntityUuid != null && c.Errors.Any(e => e.Code == GlOpeningBalanceImportTarget.DraftExistsCode));
    }

    [Fact]
    public async Task REV50_9_an_account_on_two_rows_refuses_both_rows_and_the_rest_must_balance_alone()
    {
        using var h = new AccountingHarness();
        await h.SeedChartAsync(null, AccountingHarness.StandardLeaves);
        // Balanced as a whole (600 = 600), but 1112 is listed twice; without its rows 1111/2111 do not balance.
        var checks = (await Target(h).ValidateAsync(h.Org,
            [Row(2, "1112", "100", null), Row(3, "1111", "400", null), Row(150, "1112", "100", null), Row(151, "2111", null, "600")]))
            .ToDictionary(c => c.RowNumber, c => c.Errors.Select(e => e.Code).ToList());

        checks[2].Should().Contain(GlOpeningBalanceImportTarget.DuplicateInFileCode);
        checks[150].Should().Contain(GlOpeningBalanceImportTarget.DuplicateInFileCode);
        checks[3].Should().Equal(GlOpeningBalanceImportTarget.UnbalancedCode);
        checks[151].Should().Equal(GlOpeningBalanceImportTarget.UnbalancedCode);
    }

    [Fact]
    public async Task REV50_9_an_account_with_a_draft_is_an_error_and_is_left_out_of_the_balance()
    {
        using var h = new AccountingHarness();
        await h.SeedChartAsync(null, AccountingHarness.StandardLeaves);
        await Target(h).ApplyAsync(h.Org, 1, [Apply(Row(2, "1112", "100", null)), Apply(Row(3, "2111", null, "100"))]);
        h.NewScope();

        // 1112 already drafted; the rest (1111 300 / 4111 400) does not balance on its own → every importable row refused.
        var checks = (await Target(h).ValidateAsync(h.Org,
            [Row(2, "1112", "100", null), Row(3, "1111", "300", null), Row(4, "4111", null, "400")]))
            .ToDictionary(c => c.RowNumber, c => c.Errors.Select(e => e.Code).ToList());
        checks[2].Should().Equal(GlOpeningBalanceImportTarget.DraftExistsCode);
        checks[3].Should().Equal(GlOpeningBalanceImportTarget.UnbalancedCode);
        checks[4].Should().Equal(GlOpeningBalanceImportTarget.UnbalancedCode);
    }

    [Fact]
    public async Task Row_rules_leaf_existing_active_one_side_non_negative_not_the_plug()
    {
        using var h = new AccountingHarness();
        var chart = await h.SeedChartAsync(null, AccountingHarness.StandardLeaves);
        chart["4111"].IsActive = false;
        await h.Db.SaveChangesAsync();

        var checks = (await Target(h).ValidateAsync(h.Org,
        [
            Row(2, "111", "10", null), Row(3, "9999", "10", null), Row(4, "4111", null, "10"), Row(5, "1112", "10", "10"),
            Row(6, "1113", "-5", null), Row(7, "3900", null, "10"), Row(8, "5111", null, null),
        ])).ToDictionary(c => c.RowNumber, c => c.Errors.Select(e => e.Code).ToList());

        checks[2].Should().Contain("NOT_LEAF");
        checks[3].Should().Contain("LOOKUP_NOT_FOUND");
        checks[4].Should().Contain("INACTIVE");
        checks[5].Should().Contain("BOTH_SIDES");
        checks[6].Should().Contain("OUT_OF_RANGE");
        checks[7].Should().Contain("PLUG_ACCOUNT");
        checks[8].Should().Contain("ZERO_AMOUNT");
    }

    [Fact]
    public async Task Refused_once_opening_balances_are_posted_and_rows_of_another_org_are_not_seen()
    {
        using var h = new AccountingHarness();
        await h.SeedChartAsync(null, AccountingHarness.StandardLeaves);
        await h.SeedChartAsync(Guid.NewGuid(), [("7777", RootTypes.Asset, AccountTypes.Cash)]);
        (await Target(h).ValidateAsync(h.Org, [Row(2, "7777", "1", null), Row(3, "2111", null, "1")]))[0].Errors
            .Should().Contain(e => e.Code == "LOOKUP_NOT_FOUND");

        await h.Get<IAccountingInitializer>().EnsureAsync(h.Org);
        await h.MarkOpeningBalancesPostedAsync();
        (await Target(h).ValidateAsync(h.Org, [Row(2, "1111", "1", null), Row(3, "2111", null, "1")]))
            .Should().OnlyContain(c => c.Errors.Any(e => e.Code == "ALREADY_POSTED"));
    }
}
