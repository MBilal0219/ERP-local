using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EAS.PropertyERP.Infrastructure.Persistence.Configurations.Company;

internal sealed class TenantModuleConfiguration : IEntityTypeConfiguration<TenantModule>
{
    public void Configure(EntityTypeBuilder<TenantModule> b)
    {
        b.ToTable("TenantModules");
        b.HasKey(m => new { m.TenantId, m.ModuleCode });
        b.Property(m => m.ModuleCode).HasMaxLength(30);
        b.HasOne<Tenant>().WithMany().HasForeignKey(m => m.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> b)
    {
        b.ToTable("Branches");
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.Address).HasMaxLength(500);
        b.Property(x => x.City).HasMaxLength(100);
        b.Property(x => x.Phone).HasMaxLength(50);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        b.HasIndex(x => x.TenantId, "UX_Branches_OneHeadOffice").IsUnique().HasFilter("[IsHeadOffice] = 1");
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AccountNode>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.DefaultCashAccountId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UserBranchConfiguration : IEntityTypeConfiguration<UserBranch>
{
    public void Configure(EntityTypeBuilder<UserBranch> b)
    {
        b.ToTable("UserBranches");
        b.HasKey(x => new { x.TenantId, x.UserId, x.BranchId });
        b.HasIndex(x => new { x.TenantId, x.BranchId });
        b.HasIndex(x => new { x.TenantId, x.UserId }, "UX_UserBranches_OneDefault").IsUnique().HasFilter("[IsDefault] = 1");
        b.HasOne<Branch>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.BranchId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        // Only members of the tenant can be tied to its branches.
        b.HasOne<TenantMembership>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.UserId })
            .HasPrincipalKey(m => new { m.TenantId, m.UserId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DocumentSeriesConfiguration : IEntityTypeConfiguration<DocumentSeries>
{
    public void Configure(EntityTypeBuilder<DocumentSeries> b)
    {
        b.ToTable("DocumentSeries", t => t.HasCheckConstraint("CK_DocumentSeries_Digits", "[Digits] BETWEEN 3 AND 8"));
        b.Property(x => x.DocumentType).HasMaxLength(10).IsRequired();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Prefix).HasMaxLength(30).IsRequired();
        b.Property(x => x.Suffix).HasMaxLength(20);
        b.Property(x => x.Reset).HasConversion<int>();
        b.Property(x => x.Remarks).HasMaxLength(300);
        // One active series per type and branch; NULL (every branch) gets its own index, as NULLs are not compared there.
        b.HasIndex(x => new { x.TenantId, x.DocumentType, x.BranchId }, "UX_DocumentSeries_ActiveBranch").IsUnique()
            .HasFilter("[IsActive] = 1 AND [BranchId] IS NOT NULL");
        b.HasIndex(x => new { x.TenantId, x.DocumentType }, "UX_DocumentSeries_ActiveAll").IsUnique()
            .HasFilter("[IsActive] = 1 AND [BranchId] IS NULL");
        b.HasOne<Branch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DocumentSeriesCounterConfiguration : IEntityTypeConfiguration<DocumentSeriesCounter>
{
    public void Configure(EntityTypeBuilder<DocumentSeriesCounter> b)
    {
        b.ToTable("DocumentSeriesCounters");
        b.HasKey(x => new { x.TenantId, x.SeriesId, x.PeriodKey });
        b.Property(x => x.PeriodKey).HasMaxLength(10);
        b.HasOne<DocumentSeries>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.SeriesId }).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CompanyProfileConfiguration : IEntityTypeConfiguration<CompanyProfile>
{
    public void Configure(EntityTypeBuilder<CompanyProfile> b)
    {
        b.ToTable("CompanyProfiles");
        b.HasKey(x => x.TenantId);
        b.Property(x => x.LogoContentType).HasMaxLength(40);
        b.Property(x => x.PrintName).HasMaxLength(120);
        b.Property(x => x.NameUr).HasMaxLength(120);
        b.Property(x => x.Tagline).HasMaxLength(120);
        b.Property(x => x.BankDetails).HasMaxLength(300);
        b.Property(x => x.Address).HasMaxLength(250);
        b.Property(x => x.Phone).HasMaxLength(80);
        b.Property(x => x.Email).HasMaxLength(120);
        b.Property(x => x.Website).HasMaxLength(120);
        b.Property(x => x.Ntn).HasMaxLength(30);
        b.Property(x => x.Strn).HasMaxLength(30);
        b.Property(x => x.DateFormat).HasMaxLength(20);
        b.Property(x => x.TimeZone).HasMaxLength(64);
        b.Property(x => x.ListPaper).HasDefaultValue(EAS.PropertyERP.Core.Printing.PaperSize.A4).HasSentinel((EAS.PropertyERP.Core.Printing.PaperSize)0);   // old rows: A4
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PrintDocumentSettingConfiguration : IEntityTypeConfiguration<Core.Printing.PrintDocumentSetting>
{
    public void Configure(EntityTypeBuilder<Core.Printing.PrintDocumentSetting> b)
    {
        b.ToTable("PrintDocumentSettings");
        b.HasKey(x => x.Id);
        b.HasOne<Core.Printing.PrintReport>().WithMany().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.Kind }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Reports keep the table the print templates had (its RLS policy stays).</summary>
internal sealed class PrintReportConfiguration : IEntityTypeConfiguration<Core.Printing.PrintReport>
{
    public void Configure(EntityTypeBuilder<Core.Printing.PrintReport> b)
    {
        b.ToTable("PrintTemplates");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(Core.Printing.PrintReport.MaxName).IsRequired();
        b.Property(x => x.Source).HasMaxLength(40).IsRequired();
        b.Property(x => x.SystemKey).HasMaxLength(40);
        b.Property(x => x.Design).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.SystemKey }).IsUnique().HasFilter("[SystemKey] IS NOT NULL");
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
