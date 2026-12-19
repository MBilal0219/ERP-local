using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Modules.Printing;

/// <summary>ERP module 01d — the print engine: letterhead, per-document print settings, HTML and PDF for every printed document.</summary>
public static class PrintingModule
{
    public static IServiceCollection AddPrintingModule(this IServiceCollection services)
    {
        services.AddScoped<PrintSettingsService>();
        services.AddScoped<PrintService>();
        return services;
    }
}
