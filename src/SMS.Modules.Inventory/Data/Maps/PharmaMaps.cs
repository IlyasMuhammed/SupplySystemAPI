using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Models;

namespace SMS.Modules.Inventory.Data.Maps;

internal static class PharmaColumns
{
    public static void Configure<T>(EntityTypeBuilder<T> b) where T : PharmaFields
    {
        b.Property(x => x.GenericName).HasMaxLength(MedicineDetails.GenericNameMax);
        b.Property(x => x.Strength).HasMaxLength(MedicineDetails.StrengthMax);
        b.Property(x => x.DosageForm).HasMaxLength(MedicineDetails.DosageFormMax);
        b.Property(x => x.PackSize).HasMaxLength(MedicineDetails.PackSizeMax);
        b.Property(x => x.DrapRegNo).HasMaxLength(MedicineDetails.DrapRegNoMax);
    }
}

internal sealed class ProductPharmaDetailMap : IEntityTypeConfiguration<ProductPharmaDetail>
{
    public void Configure(EntityTypeBuilder<ProductPharmaDetail> b)
    {
        b.ToTable("ProductPharmaDetails");
        b.HasKey(x => x.ProductId);
        b.Property(x => x.ProductId).ValueGeneratedNever();
        PharmaColumns.Configure(b);
        b.Property(x => x.MatchKey).HasMaxLength(MedicineMatchKey.MaxLength);
        b.HasIndex(x => new { x.OrganizationId, x.MatchKey });
        b.HasOne<Product>().WithOne(x => x.Pharma)
            .HasForeignKey<ProductPharmaDetail>(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CatalogProductPharmaDetailMap : IEntityTypeConfiguration<CatalogProductPharmaDetail>
{
    public void Configure(EntityTypeBuilder<CatalogProductPharmaDetail> b)
    {
        b.ToTable("CatalogProductPharmaDetails");
        b.HasKey(x => x.CatalogProductId);
        b.Property(x => x.CatalogProductId).ValueGeneratedNever();
        PharmaColumns.Configure(b);
        b.HasOne<CatalogProduct>().WithOne(x => x.Pharma)
            .HasForeignKey<CatalogProductPharmaDetail>(x => x.CatalogProductId).OnDelete(DeleteBehavior.Cascade);
    }
}
