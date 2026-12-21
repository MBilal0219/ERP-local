using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Company;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EAS.PropertyERP.Infrastructure.Persistence.Configurations.Accounts;

internal sealed class AccountNodeConfiguration : IEntityTypeConfiguration<AccountNode>
{
    public void Configure(EntityTypeBuilder<AccountNode> b)
    {
        b.ToTable("AccountNodes");
        b.Property(x => x.Code).HasMaxLength(60).IsRequired();
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.NameUr).HasMaxLength(150);
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.SystemKey).HasMaxLength(50);
        b.Property(x => x.Nature).HasConversion<int>();
        b.Property(x => x.Type).HasConversion<int>();
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ParentId, x.Name }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.SystemKey }).IsUnique().HasFilter("[SystemKey] IS NOT NULL");
        b.HasIndex(x => new { x.TenantId, x.Type });
        b.Property(x => x.BalanceType).HasConversion<int>();
        b.Property(x => x.IsCoaItem).HasDefaultValue(true);
        b.Property(x => x.ContactPerson).HasMaxLength(150);
        b.Property(x => x.Phone).HasMaxLength(50);
        b.Property(x => x.Ntn).HasMaxLength(20);
        b.Property(x => x.Strn).HasMaxLength(30);
        b.Property(x => x.Address).HasMaxLength(500);
        b.Property(x => x.CreditLimit).HasPrecision(18, 2);
        b.Property(x => x.SalePercent).HasPrecision(9, 4);
        b.Property(x => x.BankBranch).HasMaxLength(150);
        b.Property(x => x.BankAccountNo).HasMaxLength(40);
        b.Property(x => x.Iban).HasMaxLength(34);
        b.HasOne<AccountNode>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ParentId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AccountClass>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ClassId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Country>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.CountryId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Currency>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.CurrencyId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AccountControlSettingsConfiguration : IEntityTypeConfiguration<AccountControlSettings>
{
    public void Configure(EntityTypeBuilder<AccountControlSettings> b)
    {
        b.ToTable("AccountControlSettings");
        b.HasKey(x => x.TenantId);
        b.Property(x => x.SalePersonLabel).HasMaxLength(50);
        b.Property(x => x.SalePersonControlIds).HasMaxLength(2000);
        b.Ignore(x => x.SalePersonControls);
    }
}

internal sealed class AccountClassConfiguration : IEntityTypeConfiguration<AccountClass>
{
    public void Configure(EntityTypeBuilder<AccountClass> b)
    {
        b.ToTable("AccountClasses");
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.NameUr).HasMaxLength(100);
        b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
    }
}

internal sealed class CountryConfiguration : IEntityTypeConfiguration<Country>
{
    public void Configure(EntityTypeBuilder<Country> b)
    {
        b.ToTable("Countries");
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Code).HasMaxLength(3);
        b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
    }
}

internal sealed class CurrencyConfiguration : IEntityTypeConfiguration<Currency>
{
    public void Configure(EntityTypeBuilder<Currency> b)
    {
        b.ToTable("Currencies");
        b.Property(x => x.Code).HasMaxLength(3).IsRequired();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.RatePkr).HasPrecision(18, 6);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

internal sealed class AccountSalePersonConfiguration : IEntityTypeConfiguration<AccountSalePerson>
{
    public void Configure(EntityTypeBuilder<AccountSalePerson> b)
    {
        b.ToTable("AccountSalePersons");
        b.HasKey(x => new { x.TenantId, x.AccountId, x.SalePersonAccountId });
        b.HasOne<AccountNode>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.AccountId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<AccountNode>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.SalePersonAccountId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AccountMappingConfiguration : IEntityTypeConfiguration<AccountMapping>
{
    public void Configure(EntityTypeBuilder<AccountMapping> b)
    {
        b.ToTable("AccountMappings");
        b.HasKey(x => new { x.TenantId, x.Key });
        b.Property(x => x.Key).HasMaxLength(50);
        b.HasOne<AccountNode>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.AccountId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TaxSettingsConfiguration : IEntityTypeConfiguration<TaxSettings>
{
    public void Configure(EntityTypeBuilder<TaxSettings> b)
    {
        b.ToTable("TaxSettings");
        b.HasKey(x => x.TenantId);
    }
}

internal sealed class TaxRateConfiguration : IEntityTypeConfiguration<TaxRate>
{
    public void Configure(EntityTypeBuilder<TaxRate> b)
    {
        b.ToTable("TaxRates");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.TenantId, x.EffectiveFrom }).IsUnique();
        b.Property(x => x.Percent).HasPrecision(9, 4);
        b.Property(x => x.Notes).HasMaxLength(300);
    }
}

internal sealed class PartyConfiguration : IEntityTypeConfiguration<Party>
{
    public void Configure(EntityTypeBuilder<Party> b)
    {
        b.ToTable("Parties");
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Type).HasConversion<int>();
        b.Property(x => x.Roles).HasConversion<int>();
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.NameUr).HasMaxLength(150);
        b.Property(x => x.ContactPerson).HasMaxLength(150);
        b.Property(x => x.Phone).HasMaxLength(50);
        b.Property(x => x.WhatsApp).HasMaxLength(50);
        b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.Cnic).HasMaxLength(20);
        b.Property(x => x.Ntn).HasMaxLength(20);
        b.Property(x => x.Strn).HasMaxLength(30);
        b.Property(x => x.Address).HasMaxLength(500);
        b.Property(x => x.City).HasMaxLength(100);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.Property(x => x.CreditLimit).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Type, x.Name });
        b.HasOne<Branch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AccountNode>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.LedgerAccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AccountNode>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.AdvanceAccountId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FiscalYearConfiguration : IEntityTypeConfiguration<FiscalYear>
{
    public void Configure(EntityTypeBuilder<FiscalYear> b)
    {
        b.ToTable("FiscalYears");
        b.Property(x => x.Name).HasMaxLength(20).IsRequired();
        b.Property(x => x.Status).HasConversion<int>();
        b.HasIndex(x => new { x.TenantId, x.StartDate }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
    }
}

internal sealed class FiscalPeriodConfiguration : IEntityTypeConfiguration<FiscalPeriod>
{
    public void Configure(EntityTypeBuilder<FiscalPeriod> b)
    {
        b.ToTable("FiscalPeriods");
        b.Property(x => x.Status).HasConversion<int>();
        b.HasIndex(x => new { x.TenantId, x.StartDate }).IsUnique();
        b.HasOne<FiscalYear>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.FiscalYearId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class JournalEntryConfiguration : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> b)
    {
        b.ToTable("JournalEntries");
        b.Property(x => x.VoucherType).HasMaxLength(10).IsRequired();
        b.Property(x => x.VoucherNo).HasMaxLength(30).IsRequired();
        b.Property(x => x.Narration).HasMaxLength(500);
        b.Property(x => x.Reference).HasMaxLength(100);
        b.Property(x => x.SourceType).HasMaxLength(30);
        b.Property(x => x.ReversalReason).HasMaxLength(300);
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.VoucherNo }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.BranchId, x.EntryDate });
        b.HasIndex(x => new { x.TenantId, x.SourceType, x.SourceId });
        b.HasIndex(x => new { x.TenantId, x.ReversalOfId }).IsUnique().HasFilter("[ReversalOfId] IS NOT NULL");
        b.HasOne<Branch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FiscalYear>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.FiscalYearId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<JournalEntry>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.ReversalOfId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class JournalLineConfiguration : IEntityTypeConfiguration<JournalLine>
{
    public void Configure(EntityTypeBuilder<JournalLine> b)
    {
        b.ToTable("JournalLines", t =>
        {
            t.HasTrigger("TR_JournalLines_Immutable");
            t.HasCheckConstraint("CK_JournalLines_OneSide",
                "[Debit] >= 0 AND [Credit] >= 0 AND (([Debit] = 0 AND [Credit] > 0) OR ([Credit] = 0 AND [Debit] > 0))");
        });
        b.Property(x => x.Debit).HasPrecision(18, 2);
        b.Property(x => x.Credit).HasPrecision(18, 2);
        b.Property(x => x.Narration).HasMaxLength(500);
        b.HasIndex(x => new { x.TenantId, x.AccountId, x.EntryDate }).IncludeProperties(x => new { x.BranchId, x.Debit, x.Credit });
        b.HasIndex(x => new { x.TenantId, x.JournalEntryId });
        b.HasIndex(x => new { x.TenantId, x.PartyId }).HasFilter("[PartyId] IS NOT NULL");
        b.HasOne<JournalEntry>().WithMany(e => e.Lines).HasForeignKey(x => new { x.TenantId, x.JournalEntryId })
            .HasPrincipalKey(e => new { e.TenantId, e.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AccountNode>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.AccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Branch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Party>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.PartyId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VoucherSequenceConfiguration : IEntityTypeConfiguration<VoucherSequence>
{
    public void Configure(EntityTypeBuilder<VoucherSequence> b)
    {
        b.ToTable("VoucherSequences");
        b.HasKey(x => new { x.TenantId, x.VoucherType, x.FiscalYearId });
        b.Property(x => x.VoucherType).HasMaxLength(10);
        b.HasOne<FiscalYear>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.FiscalYearId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ChequeConfiguration : IEntityTypeConfiguration<Cheque>
{
    public void Configure(EntityTypeBuilder<Cheque> b)
    {
        b.ToTable("Cheques", t => t.HasCheckConstraint("CK_Cheques_Amount", "[Amount] > 0"));
        b.Property(x => x.Direction).HasConversion<int>();
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.ChequeNo).HasMaxLength(30).IsRequired();
        b.Property(x => x.BankName).HasMaxLength(150).IsRequired();
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.Narration).HasMaxLength(500);
        b.Property(x => x.Reference).HasMaxLength(100);
        b.HasIndex(x => new { x.TenantId, x.Direction, x.Status, x.ChequeDate });
        b.HasIndex(x => new { x.TenantId, x.ChequeNo });
        b.HasIndex(x => new { x.TenantId, x.AccountId });
        b.HasOne<Branch>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AccountNode>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.AccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AccountNode>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.BankAccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AccountNode>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.EndorsedToAccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Party>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.PartyId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<JournalEntry>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.JournalEntryId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ChequeEventConfiguration : IEntityTypeConfiguration<ChequeEvent>
{
    public void Configure(EntityTypeBuilder<ChequeEvent> b)
    {
        b.ToTable("ChequeEvents");
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.Note).HasMaxLength(300);
        b.HasIndex(x => new { x.TenantId, x.ChequeId });
        b.HasOne<Cheque>().WithMany(c => c.Events).HasForeignKey(x => new { x.TenantId, x.ChequeId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<JournalEntry>().WithMany().HasTenantForeignKey(x => new { x.TenantId, x.JournalEntryId }).OnDelete(DeleteBehavior.Restrict);
    }
}
