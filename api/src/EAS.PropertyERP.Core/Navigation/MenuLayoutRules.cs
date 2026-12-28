using System.Text.Json;
using System.Text.RegularExpressions;

namespace EAS.PropertyERP.Core.Navigation;

/// <summary>
/// A saved sidebar (ERP module 02b): the company's (<see cref="RoleId"/> null) or one role's. The draft autosaves while the
/// admin designs; Publish copies it to <see cref="PublishedJson"/>, which is what users get. <see cref="Version"/> goes up on
/// every write, so a second admin's stale save is refused instead of silently overwriting.
/// </summary>
public class MenuLayoutRecord : Tenancy.ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? RoleId { get; set; }
    public string? PublishedJson { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public Guid? PublishedBy { get; set; }
    public string? DraftJson { get; set; }
    public DateTimeOffset? DraftSavedAt { get; set; }
    public int Version { get; set; }
    /// <summary>The platform template this sidebar was last copied from (step 5); a copy, so later template edits do not reach it.</summary>
    public Guid? FromTemplateId { get; set; }
}

/// <summary>
/// A platform sidebar template (ERP module 02b step 5): global, written only by EAS staff. Applying one copies it into a
/// company's draft.
/// </summary>
public class MenuTemplate
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string LayoutJson { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid UpdatedBy { get; set; }
    public int Version { get; set; }
}

public static partial class MenuLayoutRules
{
    public const int MaxLabelLength = 40;
    public const int MaxSections = 30;
    public const int MaxItemsPerList = 40;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize(MenuLayout layout) => JsonSerializer.Serialize(layout, Json);

    /// <summary>A stored layout; null when missing or unreadable (the caller falls back to the next layout).</summary>
    public static MenuLayout? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var layout = JsonSerializer.Deserialize<MenuLayout>(json, Json);
            return layout is null ? null : layout with { Sections = layout.Sections ?? [], Hidden = layout.Hidden ?? [] };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// What makes a layout unsaveable (shape only: an empty folder or an unplaced page is allowed in a draft). Keys of
    /// pages the code no longer has are allowed too: they are skipped when the sidebar is drawn.
    /// </summary>
    public static IReadOnlyList<string> Problems(MenuLayout layout)
    {
        var problems = new List<string>();
        var ids = new HashSet<string>();
        var keys = new HashSet<string>();

        void Label(string? label, string what)
        {
            if (string.IsNullOrWhiteSpace(label)) problems.Add($"{what} needs a name.");
            else if (label.Trim().Length > MaxLabelLength) problems.Add($"\"{label}\" is longer than {MaxLabelLength} characters.");
        }

        void Icon(string? icon, string what)
        {
            if (icon is not null && !IconName().IsMatch(icon)) problems.Add($"{what} has an unknown icon.");
        }

        void Id(string? id, string what)
        {
            if (string.IsNullOrWhiteSpace(id) || !ids.Add(id)) problems.Add($"{what} needs its own id.");
        }

        void Page(MenuLayoutNode node, string where)
        {
            if (string.IsNullOrWhiteSpace(node.Key)) { problems.Add($"A page in {where} has no key."); return; }
            if (!keys.Add(node.Key)) problems.Add($"\"{MenuCatalog.Find(node.Key)?.Label ?? node.Key}\" is placed more than once.");
            if (node.Label is not null) Label(node.Label, "A page");
            Icon(node.Icon, $"\"{node.Label ?? node.Key}\"");
            if (node.Items is { Count: > 0 }) problems.Add($"\"{node.Label ?? node.Key}\" is a page and cannot hold other items.");
        }

        if (layout.Sections.Count > MaxSections) problems.Add($"At most {MaxSections} sections.");
        foreach (var section in layout.Sections)
        {
            Id(section.Id, $"Section \"{section.Label}\"");
            Label(section.Label, "A section");
            Icon(section.Icon, $"Section \"{section.Label}\"");
            if (section.Items.Count > MaxItemsPerList) problems.Add($"\"{section.Label}\" holds more than {MaxItemsPerList} items.");
            foreach (var item in section.Items)
            {
                if (item.Type == MenuLayoutNode.PageType) Page(item, $"\"{section.Label}\"");
                else if (item.Type == MenuLayoutNode.FolderType)
                {
                    Id(item.Id, $"Folder \"{item.Label}\"");
                    Label(item.Label, "A folder");
                    Icon(item.Icon ?? "", $"Folder \"{item.Label}\"");
                    var children = item.Items ?? [];
                    if (children.Count > MaxItemsPerList) problems.Add($"\"{item.Label}\" holds more than {MaxItemsPerList} items.");
                    foreach (var child in children)
                    {
                        if (child.Type == MenuLayoutNode.PageType) Page(child, $"\"{item.Label}\"");
                        else problems.Add($"Max {MenuCatalog.MaxMenuDepth} levels: a folder cannot go inside the folder \"{item.Label}\".");
                    }
                }
                else problems.Add($"Unknown item type \"{item.Type}\".");
            }
        }
        foreach (var key in layout.Hidden)
            if (!keys.Add(key)) problems.Add($"\"{MenuCatalog.Find(key)?.Label ?? key}\" is both placed and hidden.");
        return problems;
    }

    [GeneratedRegex("^lucide[A-Z][A-Za-z0-9]{1,60}$")]
    private static partial Regex IconName();
}
