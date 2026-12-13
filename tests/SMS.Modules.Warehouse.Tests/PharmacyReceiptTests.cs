using FluentAssertions;
using SMS.Modules.Warehouse.Domain;
using SMS.Modules.Warehouse.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;

namespace SMS.Modules.Warehouse.Tests;

/// <summary>Pharmacy module — medicines are received with a batch number and an expiry date that has not passed.</summary>
public class PharmacyReceiptTests
{
    private static readonly ExpiryCalendar Today = ExpiryCalendar.At(new DateTime(2026, 12, 13, 8, 0, 0, DateTimeKind.Utc), null);

    private static GrnLine Line(Guid variant, decimal qty, string? batch, DateTime? expiry) => new()
    {
        VariantUuid = variant, ItemDescription = "Panadol", QtyReceived = qty, BatchNumber = batch, ExpiryDate = expiry
    };

    private static void Require(GrnLine line, Guid medicine) =>
        PharmacyReceipt.Require([line], new HashSet<Guid> { medicine }, Today, l => l.QtyReceived);

    [Theory]
    [InlineData(null, "2027-01-01")]
    [InlineData("  ", "2027-01-01")]
    [InlineData("B1", null)]
    public void A_medicine_needs_both_batch_and_expiry(string? batch, string? expiry)
    {
        var v = Guid.NewGuid();
        var line = Line(v, 5m, batch, expiry is null ? null : DateTime.Parse(expiry));

        FluentActions.Invoking(() => Require(line, v)).Should().Throw<UnprocessableEntityException>().WithMessage("*batch number and an expiry date*");
    }

    [Fact]
    public void An_expired_batch_cannot_be_received_but_one_expiring_today_can()
    {
        var v = Guid.NewGuid();
        FluentActions.Invoking(() => Require(Line(v, 5m, "B1", new DateTime(2026, 12, 12)), v))
            .Should().Throw<UnprocessableEntityException>().WithMessage("*expired on 12 Dec 2026*");
        FluentActions.Invoking(() => Require(Line(v, 5m, "B1", new DateTime(2026, 12, 13)), v)).Should().NotThrow();
    }

    [Fact]
    public void Other_products_and_lines_receiving_nothing_are_not_asked_for_a_batch()
    {
        var medicine = Guid.NewGuid();

        FluentActions.Invoking(() => Require(Line(Guid.NewGuid(), 5m, null, null), medicine)).Should().NotThrow();
        FluentActions.Invoking(() => Require(Line(medicine, 0m, null, null), medicine)).Should().NotThrow();
    }
}
