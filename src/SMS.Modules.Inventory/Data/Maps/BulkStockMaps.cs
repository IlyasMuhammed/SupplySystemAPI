using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SMS.Modules.Inventory.Domain;

namespace SMS.Modules.Inventory.Data.Maps;

internal sealed class BulkStockEntryMap : IEntityTypeConfiguration<BulkStockEntry>
{
    public void Configure(EntityTypeBuilder<BulkStockEntry> b)
    {
        b.ToTable("BulkStockEntries");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).UseIdentityColumn();
        b.Property(x => x.EntryNumber).HasMaxLength(20).IsRequired();
        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.Property(x => x.OrganizationId).IsRequired();
        b.HasIndex(x => x.Uuid).IsUnique();
        b.HasIndex(x => new { x.OrganizationId, x.EntryNumber }).IsUnique();
        b.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne(x => x.Entry).HasForeignKey(x => x.EntryId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class BulkStockEntryLineMap : IEntityTypeConfiguration<BulkStockEntryLine>
{
    public void Configure(EntityTypeBuilder<BulkStockEntryLine> b)
    {
        b.ToTable("BulkStockEntryLines");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).UseIdentityColumn();
        b.Property(x => x.BatchNumber).HasMaxLength(42);
        b.Property(x => x.Quantity).HasColumnType("decimal(18,4)");
        b.Property(x => x.UnitCost).HasColumnType("decimal(18,4)");
        b.Property(x => x.SellingPrice).HasColumnType("decimal(18,4)");
        b.Property(x => x.ReorderLevel).HasColumnType("decimal(18,4)");
        b.HasOne(x => x.Variant).WithMany().HasForeignKey(x => x.VariantId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.EntryId);
    }
}
