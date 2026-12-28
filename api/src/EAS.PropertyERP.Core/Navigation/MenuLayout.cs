namespace EAS.PropertyERP.Core.Navigation;

/// <summary>An arrangement of the page catalog (ERP module 02b). Saved as JSON by the designer; <see cref="Hidden"/> = left out on purpose.</summary>
public sealed record MenuLayout(IReadOnlyList<MenuLayoutSection> Sections, IReadOnlyList<string> Hidden);

/// <param name="Icon">The module's icon beside its name; null on layouts saved before sections had one.</param>
public sealed record MenuLayoutSection(string Id, string Label, IReadOnlyList<MenuLayoutNode> Items, string? Icon = null);

/// <summary>
/// A page (<see cref="Key"/> of a catalog page; <see cref="Label"/>/<see cref="Icon"/> only when renamed) or a folder
/// (id, label, icon and the pages under it).
/// </summary>
public sealed record MenuLayoutNode(string Type, string? Id, string? Key, string? Label, string? Icon, IReadOnlyList<MenuLayoutNode>? Items)
{
    public const string PageType = "page";
    public const string FolderType = "folder";

    public static MenuLayoutNode ForPage(string key, string? label = null, string? icon = null) =>
        new(PageType, null, key, label, icon, null);

    public static MenuLayoutNode ForFolder(string id, string label, string icon, IReadOnlyList<MenuLayoutNode> items) =>
        new(FolderType, id, null, label, icon, items);
}

/// <summary>The sidebar one user sees: what the client draws, already filtered. Same shape as the client's MenuGroup.</summary>
public sealed record MenuSectionView(string Label, IReadOnlyList<MenuItemView> Items, string? Icon = null);

/// <param name="Key">The catalog page; null for a folder.</param>
/// <param name="Children">The pages of a folder; null for a page.</param>
public sealed record MenuItemView(
    string? Key, string Label, string Icon, string? Route, bool Exact, string? Action, IReadOnlyList<MenuItemView>? Children);

public static class MenuResolver
{
    /// <summary>
    /// The sidebar for one user: the layout's pages the user may open (<paramref name="canOpen"/> on the page's
    /// permission), empty folders and sections dropped, then "Other pages" with what they may open that the layout neither
    /// places nor hides, so a new module or a later grant never goes missing. Unknown keys (a page removed from the code)
    /// are skipped.
    /// </summary>
    public static IReadOnlyList<MenuSectionView> Resolve(MenuLayout layout, Func<string?, bool> canOpen)
    {
        var placed = new HashSet<string>(layout.Hidden);

        MenuItemView? View(MenuLayoutNode node)
        {
            if (node.Type == MenuLayoutNode.FolderType)
            {
                var children = (node.Items ?? []).Select(View).OfType<MenuItemView>().ToList();
                return children.Count == 0 ? null : new MenuItemView(null, node.Label ?? "", node.Icon ?? "", null, false, null, children);
            }
            if (node.Key is null || MenuCatalog.Find(node.Key) is not { } page || !placed.Add(page.Key)) return null;
            return canOpen(page.Permission) ? PageView(page, node.Label, node.Icon) : null;
        }

        var sections = layout.Sections
            .Select(s => new MenuSectionView(s.Label, s.Items.Select(View).OfType<MenuItemView>().ToList(), s.Icon))
            .Where(s => s.Items.Count > 0)
            .ToList();

        var others = MenuCatalog.Pages
            .Where(p => !placed.Contains(p.Key) && canOpen(p.Permission))
            .Select(p => PageView(p, null, null))
            .ToList();
        if (others.Count > 0) sections.Add(new MenuSectionView(MenuCatalog.OtherPagesLabel, others));
        return sections;
    }

    /// <summary>
    /// Pages left out of the sidebar on purpose that the user may still open: the search palette (Ctrl+K) lists them, since
    /// hiding a page arranges the sidebar and never takes the page away.
    /// </summary>
    public static IReadOnlyList<MenuItemView> HiddenPages(MenuLayout layout, Func<string?, bool> canOpen) =>
        layout.Hidden.Distinct()
            .Select(MenuCatalog.Find)
            .OfType<MenuPage>()
            .Where(p => canOpen(p.Permission))
            .Select(p => PageView(p, null, null))
            .ToList();

    private static MenuItemView PageView(MenuPage page, string? label, string? icon) =>
        new(page.Key, label ?? page.Label, icon ?? page.Icon, page.Route, page.Exact, page.Action, null);
}
