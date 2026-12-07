using EAS.PropertyERP.Core.Accounts;

namespace EAS.PropertyERP.Modules.Accounts.Control;

/// <summary>What the structure rules need of a node; a copy, so a move or a new node can be tried before it is saved.</summary>
public sealed record NodeShape(Guid Id, Guid? ParentId, string Code, string Name, bool IsPostable, bool IsControl, AccountType Type, Guid? PartyId)
{
    public static NodeShape Of(AccountNode n) => new(n.Id, n.ParentId, n.Code, n.Name, n.IsPostable, n.IsControl, n.Type, n.PartyId);
}

/// <summary>Where a node sits: its level, the control above it (or itself) and how many groups deep under that control.</summary>
/// <param name="Depth">-1 above any control (categories), 0 the control, 1 a main group, 2+ groups; for accounts, the depth of their parent.</param>
public sealed record NodePlace(AccountRole Role, Guid? ControlId, int Depth);

/// <summary>A node that breaks a structure rule.</summary>
public sealed record StructureIssue(Guid NodeId, string Kind, string Message);

/// <summary>
/// Category › Control › Main group › Group (subgroups) › Account, read off the tree: a node is a control when flagged,
/// a category while no control is above it, and a main group or group by its depth under the control.
/// </summary>
public sealed class AccountStructure
{
    public const string ControlInControl = "control_in_control";
    public const string LevelDisabled = "level_disabled";
    public const string KindMismatch = "kind_mismatch";
    public const string UnderCategory = "under_category";
    public const string DirectUnderControl = "direct_under_control";
    public const string LevelMissing = "level_missing";
    public const string MissingParent = "missing_parent";
    public const string Cycle = "cycle";

    /// <summary>Kinds refused while Account Control is active; the rest are only reported.</summary>
    public static readonly IReadOnlySet<string> Enforced = new HashSet<string> { ControlInControl, LevelDisabled, UnderCategory, DirectUnderControl, LevelMissing };

    private readonly Dictionary<Guid, NodeShape> byId;
    private readonly Dictionary<Guid, NodePlace> places = [];
    private readonly AccountControlSettings settings;

    public AccountStructure(IEnumerable<NodeShape> nodes, AccountControlSettings settings)
    {
        this.settings = settings;
        byId = nodes.ToDictionary(n => n.Id);
        Nodes = byId.Values.ToList();
    }

    public IReadOnlyList<NodeShape> Nodes { get; }
    public NodeShape this[Guid id] => byId[id];
    public bool Contains(Guid id) => byId.ContainsKey(id);

    /// <summary>Group levels allowed under a control: the main group (if on) and up to MaxGroupDepth groups (if on).</summary>
    public static int AllowedDepth(AccountControlSettings s) => (s.UseMainGroup ? 1 : 0) + (s.UseGroup ? s.MaxGroupDepth : 0);

    /// <summary>Group levels an account needs above it when every enabled level is required.</summary>
    public static int RequiredDepth(AccountControlSettings s) => s.RequireAllEnabledLevels ? (s.UseMainGroup ? 1 : 0) + (s.UseGroup ? 1 : 0) : 0;

    public static AccountRole GroupRole(int depth, AccountControlSettings s) => depth == 1 && s.UseMainGroup ? AccountRole.MainGroup : AccountRole.Group;

    public NodePlace PlaceOf(Guid id)
    {
        if (places.TryGetValue(id, out var known)) return known;
        var node = byId[id];
        NodePlace place;
        var parent = node.ParentId is { } p && byId.TryGetValue(p, out var pn) && !IsCycle(node) ? PlaceOf(pn.Id) : null;
        if (node.IsPostable)
            place = new NodePlace(AccountRole.Account, parent?.ControlId, parent?.Depth ?? -1);
        else if (node.IsControl && (parent is null || parent.ControlId is null))
            place = new NodePlace(AccountRole.Control, node.Id, 0);
        else if (parent is null || parent.ControlId is null)
            place = new NodePlace(AccountRole.Category, null, -1);
        else
            place = new NodePlace(GroupRole(parent.Depth + 1, settings), parent.ControlId, parent.Depth + 1);
        places[id] = place;
        return place;
    }

    /// <summary>Every rule a node breaks under these settings. Structure checks only; names and kinds are checked by the chart.</summary>
    public IEnumerable<StructureIssue> IssuesOf(Guid id)
    {
        var node = byId[id];
        if (node.ParentId is { } pid && !byId.ContainsKey(pid))
        {
            yield return new(id, MissingParent, "Its parent is missing.");
            yield break;
        }
        if (IsCycle(node))
        {
            yield return new(id, Cycle, "It is its own ancestor.");
            yield break;
        }
        if (node.ParentId is null) yield break;
        var parent = byId[node.ParentId.Value];
        var place = PlaceOf(id);
        var parentPlace = PlaceOf(parent.Id);
        var allowed = AllowedDepth(settings);
        var control = place.ControlId is { } c ? byId[c] : null;

        if (node.IsPostable)
        {
            if (AccountIssueUnder(parent.Id) is { } issue) yield return issue with { NodeId = id };
        }
        else if (node.IsControl && parentPlace.ControlId is not null)
            yield return new(id, ControlInControl, "A control cannot sit under another control.");
        else if (place.Depth > allowed)
            yield return new(id, LevelDisabled, place.Depth == 1 && allowed == 0
                ? "Main groups and groups are switched off: accounts go directly under the control."
                : $"Groups can be {allowed} level{(allowed == 1 ? "" : "s")} deep under a control.");

        if (control is not null && control.Id != id && control.Type != AccountType.General && node.Type != control.Type
            && !(node.IsControl && parentPlace.ControlId is not null))
            yield return new(id, KindMismatch, node.PartyId is null
                ? $"Its kind ({node.Type}) differs from its control's ({control.Type})."
                : $"A {node.Type} party's account is under a {control.Type} control.");
    }

    /// <summary>What is wrong with an account under this group, by the level rules; null = it may hold accounts.</summary>
    public StructureIssue? AccountIssueUnder(Guid parentId)
    {
        var parentPlace = PlaceOf(parentId);
        var allowed = AllowedDepth(settings);
        if (parentPlace.ControlId is null)
            return new(parentId, UnderCategory, "Accounts go under a control (head) or a group below it, not directly under a category.");
        if (parentPlace.Depth > allowed)
            return new(parentId, LevelDisabled, "Its group is on a level Account Control has switched off.");
        if (parentPlace.Depth == 0 && allowed > 0 && !settings.AllowDirectAccountUnderControl)
            return new(parentId, DirectUnderControl, "Accounts go under a main group or group of this control, not directly under it.");
        if (parentPlace.Depth > 0 && parentPlace.Depth < RequiredDepth(settings))
            return new(parentId, LevelMissing, "Every enabled level is required: file the account under a group.");
        return null;
    }

    public IEnumerable<StructureIssue> Issues() => Nodes.SelectMany(n => IssuesOf(n.Id));

    /// <summary>The first enforced issue among these nodes, as a message; null when the rules hold.</summary>
    public string? FirstEnforced(IEnumerable<Guid> ids) =>
        ids.SelectMany(IssuesOf).FirstOrDefault(i => Enforced.Contains(i.Kind))?.Message;

    /// <summary>The nodes from below the control down to this node's parent (the main group and groups an account is filed in).</summary>
    public IReadOnlyList<NodeShape> GroupChain(Guid id)
    {
        var chain = new List<NodeShape>();
        for (var p = byId[id].ParentId; p is { } pid && byId.TryGetValue(pid, out var parent) && PlaceOf(pid).Depth > 0; p = parent.ParentId)
            chain.Insert(0, parent);
        return chain;
    }

    public string PathOf(Guid id)
    {
        var parts = new List<string>();
        var seen = new HashSet<Guid>();
        for (var p = byId[id].ParentId; p is { } pid && byId.TryGetValue(pid, out var parent) && seen.Add(pid); p = parent.ParentId) parts.Insert(0, parent.Name);
        return string.Join(" › ", parts);
    }

    private bool IsCycle(NodeShape node)
    {
        var seen = new HashSet<Guid> { node.Id };
        for (var p = node.ParentId; p is { } pid && byId.TryGetValue(pid, out var parent); p = parent.ParentId)
            if (!seen.Add(pid)) return true;
        return false;
    }
}
