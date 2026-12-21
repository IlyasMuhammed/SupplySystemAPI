using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Accounting.Domain;
using SMS.Shared.Finance.Posting;
using Xunit;
using static SMS.Modules.Accounting.Tests.PostingHarness;

namespace SMS.Modules.Accounting.Tests;

/// <summary>A52 — POS cost of sales and cash over/short as journals of the internal GL target.</summary>
public sealed class PosCostAndVarianceGatewayTests
{
    private static FinancialTransaction Doc(FinDocType type, string module, string drRole, string crRole, decimal amount, Guid? id = null) => new()
    {
        DocumentType = type, SourceDocumentId = id ?? Guid.NewGuid(), SourceModule = module, SourceDocumentNumber = "POS-1",
        TransactionDate = new DateTime(2026, 10, 15), CurrencyCode = "PKR",
        Lines = [L(1, drRole, amount, 0m), L(2, crRole, 0m, amount)],
    };

    private static async Task MapInventoryAsync(PostingHarness h)
    {
        var inv = await h.Db.ChartOfAccounts.IgnoreQueryFilters().SingleAsync(a => a.OrganizationId == h.OrgA && a.AccountCode == "1114");
        (await h.Db.AccountingDefaults.IgnoreQueryFilters().SingleAsync(d => d.OrganizationId == h.OrgA && d.DefaultKey == DefaultKeys.Inventory)).AccountId = inv.Id;
        await h.Db.SaveChangesAsync();
    }

    private static async Task<List<(string Code, decimal Dr, decimal Cr)>> LinesAsync(PostingHarness h, Guid source)
    {
        var j = (await h.JournalsAsync()).Single(x => x.SourceDocumentUuid == source);
        var lines = await h.Db.JournalEntryLines.IgnoreQueryFilters().Include(l => l.Account).Where(l => l.JournalEntryId == j.Id).ToListAsync();
        return lines.Select(l => (l.Account.AccountCode, l.DebitAmount, l.CreditAmount)).ToList();
    }

    [Fact]
    public async Task Cost_of_sales_debits_COGS_and_credits_inventory_and_a_repeat_adds_no_journal()
    {
        using var h = new PostingHarness(withExternal: false);
        await h.SetupGlAsync();
        await MapInventoryAsync(h);
        var tx = Doc(FinDocType.PosCostOfSales, PostingSourceModules.Inventory, DefaultKeys.Cogs, DefaultKeys.Inventory, 14m);

        (await h.Gateway.PostAsync(tx)).Status.Should().Be(PostingStatus.Success);
        await h.Gateway.PostAsync(tx);

        (await LinesAsync(h, tx.SourceDocumentId)).Should().BeEquivalentTo([("5111", 14m, 0m), ("1114", 0m, 14m)]);
        (await h.JournalsAsync()).Count(j => j.SourceDocumentUuid == tx.SourceDocumentId).Should().Be(1);
    }

    [Fact]
    public async Task A_void_of_the_cost_document_posts_the_reversing_journal()
    {
        using var h = new PostingHarness(withExternal: false);
        await h.SetupGlAsync();
        await MapInventoryAsync(h);
        var tx = Doc(FinDocType.PosCostOfSales, PostingSourceModules.Inventory, DefaultKeys.Cogs, DefaultKeys.Inventory, 14m);
        await h.Gateway.PostAsync(tx);

        await h.Gateway.VoidAsync(new VoidRequest { SourceDocumentId = tx.SourceDocumentId, SourceModule = tx.SourceModule, DocumentType = tx.DocumentType, Reason = "voided" });

        (await h.JournalsAsync()).Count(j => j.SourceDocumentUuid == tx.SourceDocumentId).Should().Be(2, "the original and its reversal");
    }

    [Fact]
    public async Task Cash_over_short_goes_to_the_account_named_for_it_else_to_rounding()
    {
        using var h = new PostingHarness(withExternal: false);
        await h.SetupGlAsync();
        var fallback = Doc(FinDocType.PosCashVariance, PostingSourceModules.Pos, PosGlPostingSupport.CashOverShortRole, DefaultKeys.Cash, 8m);
        (await h.Gateway.PostAsync(fallback)).Status.Should().Be(PostingStatus.Success);
        (await LinesAsync(h, fallback.SourceDocumentId)).Should().BeEquivalentTo([("5112", 8m, 0m), ("1111", 0m, 8m)], "rounding is the fallback account");

        var parent = await h.Db.ChartOfAccounts.IgnoreQueryFilters().SingleAsync(a => a.OrganizationId == h.OrgA && a.AccountCode == "5111");
        var named = parent.MaterializedPath.Split('/')[2]; // level-3 group of the expense leaves
        var group = await h.Db.ChartOfAccounts.IgnoreQueryFilters().SingleAsync(a => a.OrganizationId == h.OrgA && a.AccountCode == named);
        h.Db.ChartOfAccounts.Add(new ChartOfAccount { OrganizationId = h.OrgA, AccountCode = "5315", AccountName = "Cash Over and Short", Level = 4,
            RootType = RootTypes.Expense, AccountType = AccountTypes.OtherExpense, Parent = group, MaterializedPath = $"{group.MaterializedPath}/5315" });
        await h.Db.SaveChangesAsync();

        var over = Doc(FinDocType.PosCashVariance, PostingSourceModules.Pos, DefaultKeys.Cash, PosGlPostingSupport.CashOverShortRole, 3m);
        (await h.Gateway.PostAsync(over)).Status.Should().Be(PostingStatus.Success);
        (await LinesAsync(h, over.SourceDocumentId)).Should().BeEquivalentTo([("1111", 3m, 0m), ("5315", 0m, 3m)]);
    }
}
