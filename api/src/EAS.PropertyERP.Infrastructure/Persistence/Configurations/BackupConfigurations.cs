using EAS.PropertyERP.Core.Backups;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EAS.PropertyERP.Infrastructure.Persistence.Configurations;

internal sealed class BackupSettingsConfiguration : IEntityTypeConfiguration<BackupSettings>
{
    public void Configure(EntityTypeBuilder<BackupSettings> b)
    {
        b.ToTable("BackupSettings");   // global (platform only): no TenantId, no RLS
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Folder).HasMaxLength(400);
        b.Property(x => x.PasswordCipher).HasMaxLength(2000);
        b.Property(x => x.DriveRefreshCipher).HasMaxLength(4000);
        b.Property(x => x.DriveEmail).HasMaxLength(320);
        b.Property(x => x.DriveFolderId).HasMaxLength(200);
    }
}

internal sealed class BackupRunConfiguration : IEntityTypeConfiguration<BackupRun>
{
    public void Configure(EntityTypeBuilder<BackupRun> b)
    {
        b.ToTable("BackupRuns");   // global (platform only): no TenantId, no RLS
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Trigger).HasMaxLength(10);
        b.Property(x => x.Status).HasMaxLength(10);
        b.Property(x => x.Folder).HasMaxLength(400);
        b.Property(x => x.FileName).HasMaxLength(120);
        b.Property(x => x.Error).HasMaxLength(1000);
        b.Property(x => x.DriveFileId).HasMaxLength(200);
        b.Property(x => x.DriveError).HasMaxLength(1000);
        b.HasIndex(x => x.StartedAt);
    }
}
