using System.Text.Json;

namespace EAS.PropertyERP.Core.Navigation;

/// <summary>
/// One person's sidebar settings (ERP module 02b step 4): which of their roles' sidebar they get (<see cref="MenuRoleId"/>,
/// null = the usual rule) and only the differences from it (<see cref="ChangesJson"/>, a <see cref="UserMenuChanges"/>).
/// Not a copy: later changes to the role's sidebar still reach the person.
/// </summary>
public class UserMenuSettings : Tenancy.ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public Guid? MenuRoleId { get; set; }
    public string ChangesJson { get; set; } = "{}";
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid UpdatedBy { get; set; }
}

/// <param name="Under">Id of a section or folder of the person's sidebar; null or gone = "Other pages".</param>
public sealed record UserMenuAdd(string Key, string? Under);

/// <summary>Pages hidden for one person and pages added for them (with where they go).</summary>
public sealed record UserMenuChanges(IReadOnlyList<string> Hide, IReadOnlyList<UserMenuAdd> Add)
{
    public const int MaxEntries = 200;
    public static readonly UserMenuChanges None = new([], []);

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsEmpty => Hide.Count == 0 && Add.Count == 0;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize(UserMenuChanges changes) => JsonSerializer.Serialize(changes, Json);

    /// <summary>Stored changes; <see cref="None"/> when missing or unreadable.</summary>
    public static UserMenuChanges Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return None;
        try
        {
            var c = JsonSerializer.Deserialize<UserMenuChanges>(json, Json);
            return c is null ? None : new UserMenuChanges(c.Hide ?? [], c.Add ?? []);
        }
        catch (JsonException)
        {
            return None;
        }
    }

    /// <summary>Why the changes cannot be saved, or null.</summary>
    public string? Problem()
    {
        if (Hide.Count + Add.Count > MaxEntries) return "Too many sidebar changes for one person.";
        var seen = new HashSet<string>();
        foreach (var key in Hide.Concat(Add.Select(a => a.Key)))
        {
            if (MenuCatalog.Find(key) is null) return $"Unknown page: {key}.";
            if (!seen.Add(key)) return $"A page is hidden or added once: {key}.";
        }
        return Add.FirstOrDefault(a => a.Under is { Length: > 64 }) is { } bad ? $"Unknown place for {bad.Key}." : null;
    }

    /// <summary>
    /// The layout with this person's changes: hidden pages leave the sidebar (Ctrl+K still finds them), added pages are moved
    /// to the end of their section or folder. An added page whose place is gone is left unplaced, so it shows under
    /// "Other pages" when the person may open it.
    /// </summary>
    public MenuLayout ApplyTo(MenuLayout layout)
    {
        if (IsEmpty) return layout;
        var moved = Hide.Concat(Add.Select(a => a.Key)).ToHashSet();
        var adds = Add.Where(a => a.Under is not null).ToLookup(a => a.Under!);

        IReadOnlyList<MenuLayoutNode> Items(IEnumerable<MenuLayoutNode> items, string id) =>
            items.Where(n => n.Key is null || !moved.Contains(n.Key))
                .Select(n => n.Type == MenuLayoutNode.FolderType && n.Id is not null
                    ? n with { Items = Items(n.Items ?? [], n.Id) }
                    : n)
                .Concat(adds[id].Select(a => MenuLayoutNode.ForPage(a.Key)))
                .ToList();

        var sections = layout.Sections.Select(s => s with { Items = Items(s.Items, s.Id) }).ToList();
        var hidden = layout.Hidden.Where(k => !moved.Contains(k)).Concat(Hide).ToList();
        return new MenuLayout(sections, hidden);
    }
}
