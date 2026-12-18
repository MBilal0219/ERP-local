using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;

namespace EAS.PropertyERP.Core.Navigation;

/// <param name="OpensPage">True when this permission is what shows the page and opens its route.</param>
/// <param name="AlsoOn">Labels of the other pages this permission also opens or acts on.</param>
public sealed record AccessPermission(string Code, string Action, string Description, bool OpensPage, IReadOnlyList<string> AlsoOn);

public sealed record AccessPage(string Key, string Label, string Icon, IReadOnlyList<AccessPermission> Permissions);

/// <param name="Code">ERP module code; null for the organization's own administration.</param>
public sealed record AccessModule(string? Code, string Name, IReadOnlyList<AccessPage> Pages);

/// <summary>
/// The access matrix as the admin reads it (ERP module 02b): module → page → the permissions of that page. Each
/// permission is listed once, under its home page (the page it opens, else the first page that uses it);
/// <see cref="AccessPermission.AlsoOn"/> names the rest. Pages of modules that are off are left out.
/// </summary>
public static class AccessCatalog
{
    public const string AdministrationName = "Administration";

    public static IReadOnlyList<AccessModule> Build(Func<string, bool> isAvailable)
    {
        // Only pages that can be opened (their own permission available); dashboard-like pages without one hold nothing.
        var open = MenuCatalog.Pages.Where(p => p.Permission is not null && isAvailable(p.Permission)).ToList();
        var pagesUsing = open
            .SelectMany(p => p.Operations.Prepend(p.Permission!).Select(code => (code, page: p)))
            .GroupBy(x => x.code)
            .ToDictionary(g => g.Key, g => g.Select(x => x.page).Distinct().ToList());

        // A permission's home: the page it opens, else the first page that uses it.
        var home = pagesUsing.Where(kv => isAvailable(kv.Key)).ToDictionary(
            kv => kv.Key,
            kv => (kv.Value.FirstOrDefault(p => p.Permission == kv.Key) ?? kv.Value[0]).Key);

        var pages = new List<(string? Module, AccessPage Page)>();
        foreach (var page in open)
        {
            var codes = page.Operations.Prepend(page.Permission!)
                .Where(c => home.TryGetValue(c, out var key) && key == page.Key)
                .Distinct()
                .ToList();
            if (codes.Count == 0) continue;
            var permissions = codes.Select(code =>
            {
                var definition = Permissions.Find(code)!;
                var others = pagesUsing[code].Where(p => p.Key != page.Key).Select(p => p.Label).ToList();
                return new AccessPermission(code, definition.Action, definition.Description, code == page.Permission, others);
            }).ToList();
            var module = Permissions.Find(page.Permission!)?.ErpModule;
            pages.Add((module, new AccessPage(page.Key, page.Label, page.Icon, permissions)));
        }

        var modules = ErpModules.All
            .Select(m => new AccessModule(m.Code, m.Name, pages.Where(p => p.Module == m.Code).Select(p => p.Page).ToList()))
            .Where(m => m.Pages.Count > 0)
            .ToList();
        var admin = pages.Where(p => p.Module is null).Select(p => p.Page).ToList();
        if (admin.Count > 0) modules.Add(new AccessModule(null, AdministrationName, admin));
        return modules;
    }
}
