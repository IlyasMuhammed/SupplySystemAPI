using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SMS.Modules.Inventory.Domain;

namespace SMS.Modules.Inventory.Data.Maps;

internal sealed class CatalogCategoryMap : IEntityTypeConfiguration<CatalogCategory>
{
    public void Configure(EntityTypeBuilder<CatalogCategory> b)
    {
        b.ToTable("CatalogCategories");
        b.HasKey(x => x.Id);
        b.Property(x => x.IndustryCode).HasMaxLength(30).IsRequired();
        // 20, not the FSD's 30: it becomes a tenant ProductCategory.Code, which is 20.
        b.Property(x => x.CategoryCode).HasMaxLength(20).IsRequired();
        b.Property(x => x.CategoryName).HasMaxLength(100).IsRequired();
        b.Property(x => x.ParentCategoryCode).HasMaxLength(20);
        b.Property(x => x.Description).HasMaxLength(200);
        b.Property(x => x.IconName).HasMaxLength(50);
        b.Property(x => x.CreatedBy).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.IndustryCode, x.CategoryCode }).IsUnique().HasDatabaseName("UQ_CC_IndustryCategory");
        b.HasIndex(x => x.IndustryCode).HasDatabaseName("IX_CC_Industry");
    }
}

internal sealed class CatalogProductMap : IEntityTypeConfiguration<CatalogProduct>
{
    public void Configure(EntityTypeBuilder<CatalogProduct> b)
    {
        b.ToTable("CatalogProducts", t => t.HasCheckConstraint("CK_CP_Status", "[Status] IN ('Active','Draft','Deprecated','Deleted')"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(30).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.DefaultUomCode).HasMaxLength(10).IsRequired();
        b.Property(x => x.DefaultSalePrice).HasColumnType("decimal(18,2)");
        b.Property(x => x.DefaultCostPrice).HasColumnType("decimal(18,2)");
        b.Property(x => x.Mrp).HasColumnType("decimal(18,2)");
        b.Property(x => x.CurrencyCode).HasMaxLength(3);
        b.Property(x => x.DefaultTaxCode).HasMaxLength(10);
        b.Property(x => x.DefaultBarcode).HasMaxLength(50);
        b.Property(x => x.Brand).HasMaxLength(100);
        b.Property(x => x.Manufacturer).HasMaxLength(100);
        b.Property(x => x.Tags).HasMaxLength(500);
        b.Property(x => x.SourceTenantName).HasMaxLength(200);
        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.Property(x => x.CreatedBy).HasMaxLength(100).IsRequired();
        b.Property(x => x.ModifiedBy).HasMaxLength(100);
        b.Property(x => x.DeletedBy).HasMaxLength(100);
        b.HasIndex(x => x.Uuid).IsUnique().HasDatabaseName("UQ_CP_Uuid");
        b.HasIndex(x => new { x.CatalogCategoryId, x.Code }).IsUnique().HasDatabaseName("UQ_CP_CategoryCode");
        b.HasIndex(x => x.CatalogCategoryId).HasDatabaseName("IX_CP_Category");
        b.HasIndex(x => x.Name).HasDatabaseName("IX_CP_Name");
        b.HasOne(x => x.Category).WithMany(x => x.Products)
            .HasForeignKey(x => x.CatalogCategoryId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CatalogProductImportMap : IEntityTypeConfiguration<CatalogProductImport>
{
    public void Configure(EntityTypeBuilder<CatalogProductImport> b)
    {
        b.ToTable("CatalogProductImports");
        b.HasKey(x => x.Id);
        b.Property(x => x.ImportedBy).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.OrganizationId, x.CatalogProductId }).IsUnique().HasDatabaseName("UQ_CPI_OrgCatalog");
        b.HasIndex(x => x.CatalogProductId).HasDatabaseName("IX_CPI_CatalogProduct");
        b.HasIndex(x => x.TenantProductId).HasDatabaseName("IX_CPI_TenantProduct");
        b.HasOne(x => x.CatalogProduct).WithMany()
            .HasForeignKey(x => x.CatalogProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.TenantProduct).WithMany()
            .HasForeignKey(x => x.TenantProductId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CatalogSyncRunMap : IEntityTypeConfiguration<CatalogSyncRun>
{
    public void Configure(EntityTypeBuilder<CatalogSyncRun> b)
    {
        b.ToTable("CatalogSyncRuns");
        b.HasKey(x => x.Id);
        b.Property(x => x.CategoryName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.Property(x => x.RequestedBy).HasMaxLength(100).IsRequired();
        // Only one run at a time may work on an organization.
        b.HasIndex(x => x.TargetOrganizationId).IsUnique().HasFilter("[Status] IN ('Queued','Running')")
            .HasDatabaseName("UQ_CSR_ActiveRun");
        b.HasIndex(x => new { x.TargetOrganizationId, x.CreatedAt }).HasDatabaseName("IX_CSR_Org");
    }
}

internal sealed class CatalogSuggestionMap : IEntityTypeConfiguration<CatalogSuggestion>
{
    public void Configure(EntityTypeBuilder<CatalogSuggestion> b)
    {
        b.ToTable("CatalogSuggestions", t => t.HasCheckConstraint("CK_CS_Status",
            "[Status] IN ('Pending','Approved','Rejected','Duplicate','Ignored')"));
        b.HasKey(x => x.Id);
        b.Property(x => x.SourceOrgName).HasMaxLength(200).IsRequired();
        b.Property(x => x.ProductName).HasMaxLength(200).IsRequired();
        b.Property(x => x.IndustryCode).HasMaxLength(30);
        b.Property(x => x.ProductCode).HasMaxLength(30);
        b.Property(x => x.ProductDescription).HasMaxLength(500);
        b.Property(x => x.CategoryCode).HasMaxLength(20).IsRequired();
        b.Property(x => x.CategoryName).HasMaxLength(100);
        b.Property(x => x.SubCategoryName).HasMaxLength(100);
        b.Property(x => x.UomCode).HasMaxLength(20).IsRequired();
        b.Property(x => x.Barcode).HasMaxLength(50);
        b.Property(x => x.Brand).HasMaxLength(100);
        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.Property(x => x.ReviewedBy).HasMaxLength(100);
        b.Property(x => x.ReviewNote).HasMaxLength(500);
        b.HasIndex(x => new { x.Status, x.CreatedAt }).IsDescending(false, true).HasDatabaseName("IX_CS_Status");
        b.HasIndex(x => x.CategoryCode).HasDatabaseName("IX_CS_Category");
        b.HasIndex(x => x.SourceOrgId).HasDatabaseName("IX_CS_SourceOrg");
        // One suggestion per tenant product, whatever races to create it.
        b.HasIndex(x => new { x.SourceOrgId, x.SourceProductId }).IsUnique().HasDatabaseName("UQ_CS_SourceProduct");
        b.HasOne(x => x.ApprovedCatalogProduct).WithMany()
            .HasForeignKey(x => x.ApprovedCatalogProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CatalogOrgSettingsMap : IEntityTypeConfiguration<CatalogOrgSettings>
{
    public void Configure(EntityTypeBuilder<CatalogOrgSettings> b)
    {
        b.ToTable("CatalogOrgSettings");
        b.HasKey(x => x.Id);
        b.Property(x => x.ModifiedBy).HasMaxLength(100);
        b.HasIndex(x => x.OrganizationId).IsUnique();
    }
}
