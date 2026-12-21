using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Modules.Accounts.CashBank;
using EAS.PropertyERP.Modules.Accounts.Chart;
using EAS.PropertyERP.Modules.Accounts.Cheques;
using EAS.PropertyERP.Modules.Accounts.Control;
using EAS.PropertyERP.Modules.Accounts.Fiscal;
using EAS.PropertyERP.Modules.Accounts.Mappings;
using EAS.PropertyERP.Modules.Accounts.Parties;
using EAS.PropertyERP.Modules.Accounts.Posting;
using EAS.PropertyERP.Modules.Accounts.Reports;
using EAS.PropertyERP.Modules.Accounts.Vouchers;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Modules.Accounts;

/// <summary>
/// ERP module 03 — the accounting core. Other modules use only <see cref="IPostingService"/> and
/// <see cref="AccountMappingService"/>; they never write ledger rows or store balances.
/// </summary>
public static class AccountsModule
{
    public static IServiceCollection AddAccountsModule(this IServiceCollection services)
    {
        services.AddScoped<IModuleActivationHandler, AccountsActivation>();
        services.AddScoped<ChartSeeder>();
        services.AddScoped<ChartService>();
        services.AddScoped<AccountControlService>();
        services.AddScoped<AccountMastersService>();
        services.AddScoped<AccountMappingService>();
        services.AddScoped<Tax.TaxService>();
        services.AddScoped<FiscalService>();
        services.AddScoped<IPostingService, PostingService>();
        services.AddScoped<VoucherService>();
        services.AddScoped<PartyService>();
        services.AddScoped<BalanceReader>();
        services.AddScoped<LedgerService>();
        services.AddScoped<StatementService>();
        services.AddScoped<CashBankService>();
        services.AddScoped<CashBookService>();
        services.AddScoped<ChequeService>();
        return services;
    }
}

/// <summary>ACCOUNTS switched on: chart of accounts, mappings and the current financial year.</summary>
public sealed class AccountsActivation(ChartSeeder chart, FiscalService fiscal) : IModuleActivationHandler
{
    public string ModuleCode => ErpModules.Accounts;

    public async Task OnEnabledAsync(Guid tenantId, Guid actorUserId, CancellationToken ct)
    {
        await chart.SeedAsync(actorUserId, ct);
        await fiscal.EnsureCurrentYearAsync(ct);
    }
}
