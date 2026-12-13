using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using SMS.Modules.Inventory.Import;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;
using static SMS.Modules.Inventory.Tests.Import.ImportHarness;

namespace SMS.Modules.Inventory.Tests.Import;

public sealed class MedicineDetailsImportTargetTests
{
    private static MedicineDetailsImportTarget Target(ImportHarness h, bool pharmacy = true)
    {
        var gate = new Mock<IModuleGate>();
        gate.Setup(g => g.IsEnabledAsync(h.Org, ModuleCodes.Pharmacy, It.IsAny<CancellationToken>())).ReturnsAsync(pharmacy);
        return new MedicineDetailsImportTarget(h.Db, gate.Object);
    }

    [Fact]
    public void It_is_listed_only_with_the_pharmacy_module() =>
        new MedicineDetailsImportTarget(new ImportHarness().Db).Describe().RequiresModule.Should().Be(ModuleCodes.Pharmacy);

    [Fact]
    public async Task Details_are_added_to_products_by_sku_and_an_update_keeps_blank_columns()
    {
        var h = new ImportHarness();
        await h.ProductAsync("MED-1");

        await Target(h).ApplyAsync(h.Org, 1, [Create(2, ("sku", "MED-1"), ("generic_name", "Paracetamol"), ("strength", "500 mg"))]);
        var check = (await Target(h).ValidateAsync(h.Org, [Row(2, ("sku", "MED-1"), ("strength", "650 mg"))])).Single();
        check.ExistingEntityUuid.Should().NotBeNull("the product already has details");
        await Target(h).ApplyAsync(h.Org, 1, [Update(2, check.ExistingEntityUuid!.Value, ("sku", "MED-1"), ("strength", "650 mg"))]);

        var row = await h.NewContext().ProductPharmaDetails.SingleAsync();
        row.Should().Match<SMS.Modules.Inventory.Domain.ProductPharmaDetail>(d =>
            d.OrganizationId == h.Org && d.GenericName == "Paracetamol" && d.Strength == "650 mg");
    }

    [Fact]
    public async Task Unknown_skus_empty_rows_and_other_organizations_products_are_errors()
    {
        var h = new ImportHarness();
        await h.ProductAsync("MED-1");
        await h.ProductAsync("THEIRS", org: h.OtherOrg);

        var checks = await Target(h).ValidateAsync(h.Org,
            [Row(2, ("sku", "NOPE"), ("strength", "1 mg")), Row(3, ("sku", "MED-1")), Row(4, ("sku", "THEIRS"), ("strength", "1 mg"))]);

        checks.Should().OnlyContain(c => c.Errors.Count == 1);
    }

    [Fact]
    public async Task Without_the_module_it_refuses()
    {
        var h = new ImportHarness();
        var act = () => Target(h, pharmacy: false).ValidateAsync(h.Org, [Row(2, ("sku", "MED-1"))]);
        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*Pharmacy module*");
    }
}
