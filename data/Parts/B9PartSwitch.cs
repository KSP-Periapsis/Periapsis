// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>One resource of a B9 tank type: <c>unitsPerVolume</c> units of it per unit of tank volume.</summary>
public sealed record B9TankResource(string Name, double UnitsPerVolume, double? PercentFilled);

/// <summary>
/// A <c>TEXTURE</c> node of a subtype (plan 679, <b>[H]</b>: the keys are those the mod's public README names as best we read them; no sample config was available to check them against).
/// <c>texture</c> (or <c>mainTextureURL</c>) is the main picture, a GameData-rooted path without extension; <c>normalMap</c> (or <c>_BumpMap</c>) the normal map (this head draws the main picture only);
/// each <c>transform</c> limits it to a model object (none: the whole part).
/// </summary>
public sealed record B9TextureEdit(string? MainUrl, string? BumpUrl, IReadOnlyList<string> Transforms);

/// <summary>
/// A <c>MATERIAL</c> node of a subtype (plan 679, <b>[H]</b>): <c>shader</c> (parsed, not drawn: the install's shaders are not found by name, docs/27), <c>color</c> or <c>_Color</c> (<c>r, g, b[, a]</c>, drawn
/// as the surface colour), each <c>transform</c> limits it to a model object (none: the whole part).
/// </summary>
public sealed record B9MaterialEdit(string? Shader, string? Colour, IReadOnlyList<string> Transforms);

/// <summary>
/// A <c>NODE</c> node of a subtype (plan 679, <b>[H]</b>): moves, turns or resizes the attachment node <c>name</c> (the id <c>top</c> is the part's <c>node_stack_top</c>; <c>srfAttach</c> its <c>node_attach</c>; a
/// full key is taken as written). Positions are config units like the part's own node lines. A node a subtype does not list keeps the part's own values; adding or disabling a node is not read.
/// </summary>
public sealed record B9NodeEdit(string Id, (double X, double Y, double Z)? Position, (double X, double Y, double Z)? Orientation, int? Size);

/// <summary>A <c>B9_TANK_TYPE</c> node:the structural mass and cost per unit of volume and the resources the volume holds.</summary>
public sealed record B9TankType(string Name, double TankMass, double TankCost, double? PercentFilled, IReadOnlyList<B9TankResource> Resources);

/// <summary>One <c>SUBTYPE</c> of a switcher module.</summary>
/// <param name="Name">The saved name (<c>currentSubtype</c> of a craft or save holds it as written).</param>
/// <param name="TankType">The <c>tankType</c> it fills the module's volume with, or null (structural).</param>
/// <param name="VolumeAddedToParent">Volume this subtype adds to the module named by the owning module's <c>parentID</c>.</param>
/// <param name="Transforms">The model transforms (child objects) this subtype shows; every other transform any subtype of the module names is hidden.</param>
/// <param name="Resources">The subtype's own <c>RESOURCE</c> nodes: they override the tank type's resource of that name, or add one.</param>
public sealed record B9Subtype(
    string Name,
    string? Title,
    string? TankType,
    double AddedMass,
    double AddedCost,
    double VolumeAddedToParent,
    double? PercentFilled,
    double DefaultPriority,
    IReadOnlyList<string> Transforms,
    IReadOnlyList<B9TankResource> Resources,
    IReadOnlyList<B9TextureEdit>? TextureEdits = null,
    IReadOnlyList<B9MaterialEdit>? MaterialEdits = null,
    IReadOnlyList<B9NodeEdit>? NodeEdits = null,
    IReadOnlyList<B9ModulePatch>? ModulePatches = null,
    IReadOnlyDictionary<string, string>? PartFields = null,
    string? UpgradeRequired = null,
    IReadOnlyList<string>? EnabledNodes = null);

/// <summary>
/// A <c>MODULE { IDENTIFIER { ... } DATA { ... } }</c> node of a subtype (plan 1390, <b>[P]</b>, from the mod's public documentation, https://github.com/blowfishpro/B9PartSwitch/wiki):
/// while the subtype is active, the part's first module whose keys equal every key of <c>IDENTIFIER</c> (<c>name</c> at least; <c>engineID</c> and the like narrow it) is loaded with <c>DATA</c> on top
/// of its own config. <see cref="B9PartSwitch.ApplyModulePatches"/> says what loading on top means.
/// </summary>
public sealed record B9ModulePatch(ConfigNode Identifier, ConfigNode Data);

/// <summary>A <c>ModuleB9PartSwitch</c> module of a part.</summary>
/// <param name="SwitchInFlight">The module's <c>switchInFlight</c> (default false <b>[P]</b>): whether the subtype may change on a placed, launched vessel.</param>
public sealed record B9SwitchModule(string ModuleId, string? ParentId, string? Description, double BaseVolume, string? TankType, IReadOnlyList<B9Subtype> Subtypes, bool SwitchInFlight = false)
{
    /// <summary>
    /// The subtype a freshly placed part takes: the highest <c>defaultSubtypePriority</c> (0 when absent), the first of them on a tie (the mod's documented rule, changelog 2.10.0).
    /// </summary>
    public B9Subtype? DefaultSubtype
    {
        get
        {
            B9Subtype? best = null;
            foreach (var s in Subtypes)
                if (best is null || s.DefaultPriority > best.DefaultPriority)
                    best = s;
            return best;
        }
    }
}

/// <summary>What a part is once its switchers are set: the mass, cost, resources and model objects (plan 673).</summary>
public sealed record B9Resolved(
    double MassTonnes,
    double? Cost,
    IReadOnlyList<B9ResolvedResource> Resources,
    IReadOnlyCollection<string> ShownTransforms,
    IReadOnlyCollection<string> HiddenTransforms,
    IReadOnlyDictionary<string, string> Chosen,
    IReadOnlyList<B9TextureEdit>? Textures = null,
    IReadOnlyList<B9MaterialEdit>? Materials = null,
    IReadOnlyList<B9NodeEdit>? NodeEdits = null,
    IReadOnlyList<B9ModulePatch>? ModulePatches = null,
    IReadOnlyDictionary<string, string>? PartFields = null,
    IReadOnlyCollection<string>? HiddenNodes = null)
{
    /// <summary>
    /// The attachment nodes (ids as written in a subtype's <c>node</c> lines: <c>top</c> is <c>node_stack_top</c>) some subtype of a module names but the bound one does not enable (plan 1390 <b>[P]</b>);
    /// <see cref="AttachmentNode.ParseAll(PartDefinition)"/> drops them from the part's nodes. Never null.
    /// </summary>
    public IReadOnlyCollection<string> HiddenNodeList => HiddenNodes ?? Array.Empty<string>();

    /// <summary>The module patches of the bound subtypes, module order (never null).</summary>
    public IReadOnlyList<B9ModulePatch> ModulePatchList => ModulePatches ?? Array.Empty<B9ModulePatch>();

    /// <summary>The part-level values (<see cref="B9PartSwitch.PartFieldKeys"/>) the bound subtypes set, later modules over earlier (never null).</summary>
    public IReadOnlyDictionary<string, string> PartFieldMap => PartFields ?? EmptyFields;

    private static readonly IReadOnlyDictionary<string, string> EmptyFields = new Dictionary<string, string>();

    /// <summary>The texture edits of the bound subtypes, module order (never null).</summary>
    public IReadOnlyList<B9TextureEdit> TextureList => Textures ?? Array.Empty<B9TextureEdit>();

    /// <summary>The material edits of the bound subtypes, module order (never null).</summary>
    public IReadOnlyList<B9MaterialEdit> MaterialList => Materials ?? Array.Empty<B9MaterialEdit>();

    /// <summary>The attachment node edits of the bound subtypes, module order (never null).</summary>
    public IReadOnlyList<B9NodeEdit> NodeEditList => NodeEdits ?? Array.Empty<B9NodeEdit>();
}

/// <summary>A resource a switcher gives the part: <c>maxAmount</c> and the starting <c>amount</c>.</summary>
public sealed record B9ResolvedResource(string Name, double MaxAmount, double Amount);

/// <summary>
/// The B9 part switch module, reimplemented from its configs and its public documentation only (plan 673, phase 7 of plan 623; no plugin file is opened). A part's
/// <c>MODULE { name = ModuleB9PartSwitch }</c> lists <c>SUBTYPE</c>s; exactly one is active per module (a craft or save keeps its name as <c>currentSubtype</c> beside the
/// <c>moduleID</c>). What a subtype does, as documented:
/// <list type="bullet">
/// <item>Tank: the module's volume (<c>baseVolume</c>, plus the <c>volumeAddedToParent</c> of every child module's active subtype) is filled with the subtype's
/// <c>tankType</c> (a <c>B9_TANK_TYPE</c> node): each of its resources holds <c>volume × unitsPerVolume</c> units, full unless a <c>percentFilled</c> (resource, then subtype,
/// then tank type; 0 to 100) says otherwise. A <c>RESOURCE</c> node on the subtype overrides or adds one. Every resource any subtype of the module can hold is managed by it:
/// the part's own <c>RESOURCE</c> of that name is replaced, and one the active subtype does not hold is removed.</item>
/// <item>Mass: the part's <c>mass</c> plus the subtype's <c>addedMass</c> plus <c>volume × tankMass</c>. Cost likewise: <c>cost</c> plus <c>addedCost</c> plus <c>volume × tankCost</c> <b>[H]</b>
/// (whether the file's <c>cost</c> already counts a tank is not in the docs).</item>
/// <item>Meshes: <c>transform</c> lines name the child objects a subtype shows. The union over the module's subtypes is what the module manages: those not in the active
/// subtype are hidden. A transform managed by several modules shows only when all of them show it (changelog 1.7.0).</item>
/// </list>
/// <b>[H]</b> not implemented, kept inert: texture and material switches, node moves, module switching, drag cube updates, upgrade gating, the PAW UI groups.
/// </summary>
public static class B9PartSwitch
{
    public const string SwitchModuleName = "ModuleB9PartSwitch";
    public const string InfoModuleName = "ModuleB9PartInfo";
    public const string TankTypeNodeName = "B9_TANK_TYPE";

    /// <summary>The plugin module names this project implements (the rest of a pack's plugin modules stay inert).</summary>
    public static readonly IReadOnlyCollection<string> ImplementedModules = new[] { SwitchModuleName, InfoModuleName, DisableTransformModuleName, AssignUiGroupsModuleName };

    /// <summary>Plan 1390: <c>ModuleB9DisableTransform</c> hides the model objects its <c>transform</c> lines name, for good.</summary>
    public const string DisableTransformModuleName = "ModuleB9DisableTransform";

    /// <summary>Plan 1390: <c>ModuleB9AssignUiGroups</c> only orders and groups the part's context-menu fields in the original; this project's part window has no such menu, so it is accepted and has no effect.</summary>
    public const string AssignUiGroupsModuleName = "ModuleB9AssignUiGroups";

    private static double? Num(ConfigNode n, string key)
    {
        var v = n.GetValues(key);
        return v.Count > 0 && double.TryParse(v[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && !double.IsNaN(d) && !double.IsInfinity(d) ? d : null;
    }

    private static string? Text(ConfigNode n, string key)
    {
        var v = n.GetValues(key);
        return v.Count > 0 && v[0].Trim() is { Length: > 0 } t ? t : null;
    }

    /// <summary>The tank types of every <c>B9_TANK_TYPE</c> node among <paramref name="nodes"/> (top level), by name; a later node of the same name replaces an earlier one.</summary>
    public static IReadOnlyDictionary<string, B9TankType> ReadTankTypes(IEnumerable<ConfigNode> nodes)
    {
        var result = new Dictionary<string, B9TankType>(StringComparer.Ordinal);
        foreach (var node in nodes)
        {
            if (!string.Equals(node.Name, TankTypeNodeName, StringComparison.Ordinal) || Text(node, "name") is not { } name)
                continue;
            result[name] = new B9TankType(name, Num(node, "tankMass") ?? 0.0, Num(node, "tankCost") ?? 0.0, Num(node, "percentFilled"), ReadResources(node));
        }
        return result;
    }

    private static List<B9TankResource> ReadResources(ConfigNode node)
    {
        var list = new List<B9TankResource>();
        foreach (var r in node.Nodes)
            if (string.Equals(r.Name, "RESOURCE", StringComparison.Ordinal) && Text(r, "name") is { } rn)
                list.Add(new B9TankResource(rn, Num(r, "unitsPerVolume") ?? 0.0, Num(r, "percentFilled")));
        return list;
    }

    private static List<string> TransformsOf(ConfigNode n)
    {
        var list = new List<string>();
        foreach (var t in n.GetValues("transform"))
            if (t.Trim() is { Length: > 0 } tt)
                list.Add(tt);
        return list;
    }

    private static string? FirstOf(ConfigNode n, params string[] keys)
    {
        foreach (var k in keys)
            if (Text(n, k) is { } t)
                return t;
        return null;
    }

    private static (double X, double Y, double Z)? Vector(ConfigNode n, string key)
    {
        var parts = Text(n, key)?.Split(',');
        if (parts is null || parts.Length < 3)
            return null;
        var v = new double[3];
        for (var i = 0; i < 3; i++)
            if (!double.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) || double.IsNaN(v[i]) || double.IsInfinity(v[i]))
                return null;
        return (v[0], v[1], v[2]);
    }

    private static List<B9TextureEdit> ReadTextureEdits(ConfigNode subtype)
    {
        var list = new List<B9TextureEdit>();
        foreach (var t in subtype.Nodes)
            if (string.Equals(t.Name, "TEXTURE", StringComparison.Ordinal))
            {
                var main = FirstOf(t, "texture", "mainTextureURL", "_MainTex");
                var bump = FirstOf(t, "normalMap", "_BumpMap");
                if (main is not null || bump is not null)
                    list.Add(new B9TextureEdit(main, bump, TransformsOf(t)));
            }
        return list;
    }

    private static List<B9MaterialEdit> ReadMaterialEdits(ConfigNode subtype)
    {
        var list = new List<B9MaterialEdit>();
        foreach (var m in subtype.Nodes)
            if (string.Equals(m.Name, "MATERIAL", StringComparison.Ordinal))
            {
                var shader = Text(m, "shader");
                var colour = FirstOf(m, "color", "_Color");
                if (shader is not null || colour is not null)
                    list.Add(new B9MaterialEdit(shader, colour, TransformsOf(m)));
            }
        return list;
    }

    private static List<B9NodeEdit> ReadNodeEdits(ConfigNode subtype)
    {
        var list = new List<B9NodeEdit>();
        foreach (var n in subtype.Nodes)
            if (string.Equals(n.Name, "NODE", StringComparison.Ordinal) && FirstOf(n, "name", "id") is { } id)
            {
                int? size = Num(n, "size") is { } sz ? (int)Math.Round(sz) : null;
                var position = Vector(n, "position");
                var orientation = Vector(n, "orientation");
                if (position is not null || orientation is not null || size is not null)
                    list.Add(new B9NodeEdit(id, position, orientation, size));
            }
        // Plan 1390 [P]: "attachNode = x, y, z, dx, dy, dz" moves the surface attach node.
        if (Text(subtype, "attachNode")?.Split(',') is { Length: >= 6 } a)
        {
            var v = new double[6];
            var ok = true;
            for (var i = 0; i < 6 && ok; i++)
                ok = double.TryParse(a[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) && !double.IsNaN(v[i]) && !double.IsInfinity(v[i]);
            if (ok)
                list.Add(new B9NodeEdit("srfAttach", (v[0], v[1], v[2]), (v[3], v[4], v[5]), null));
        }
        return list;
    }

    private static List<string>? ReadEnabledNodes(ConfigNode subtype)
    {
        List<string>? list = null;
        foreach (var n in subtype.GetValues("node"))
            if (n.Trim() is { Length: > 0 } id)
                (list ??= new List<string>()).Add(id);
        return list;
    }

    /// <summary>
    /// The part's attachment nodes with the bound subtypes' node edits applied (plan 679, <b>[H]</b>: see <see cref="B9NodeEdit"/>). The edited node keeps what an edit does not set; an edit naming a node
    /// the part does not have changes nothing. Positions stay in config units.
    /// </summary>
    public static IReadOnlyList<AttachmentNode> ApplyNodeEdits(IReadOnlyList<AttachmentNode> raw, IReadOnlyList<B9NodeEdit> edits)
    {
        if (edits.Count == 0)
            return raw;
        var list = new List<AttachmentNode>(raw);
        foreach (var edit in edits)
        {
            var key = NodeKeyOf(edit.Id);
            var at = list.FindIndex(n => string.Equals(n.Key, key, StringComparison.Ordinal));
            if (at < 0)
                continue;
            var node = list[at];
            if (edit.Position is { } p)
                node = node with { PosX = p.X, PosY = p.Y, PosZ = p.Z };
            if (edit.Orientation is { } o)
                node = node with { DirX = o.X, DirY = o.Y, DirZ = o.Z };
            if (edit.Size is { } size)
                node = node with { SizeClass = size };
            list[at] = node;
        }
        return list;
    }

    /// <summary>The switcher modules of a part's config, in file order (none for a part without any).</summary>
    public static IReadOnlyList<B9SwitchModule> ReadModules(ConfigNode partNode)
    {
        var list = new List<B9SwitchModule>();
        foreach (var m in partNode.Nodes)
        {
            if (!string.Equals(m.Name, "MODULE", StringComparison.Ordinal) || !string.Equals(Text(m, "name"), SwitchModuleName, StringComparison.Ordinal))
                continue;
            var subtypes = new List<B9Subtype>();
            foreach (var s in m.Nodes)
            {
                if (!string.Equals(s.Name, "SUBTYPE", StringComparison.Ordinal) || Text(s, "name") is not { } sname)
                    continue;
                var transforms = new List<string>();
                foreach (var t in s.GetValues("transform"))
                    if (t.Trim() is { Length: > 0 } tt)
                        transforms.Add(tt);
                subtypes.Add(new B9Subtype(
                    sname, Text(s, "title"), Text(s, "tankType"), Num(s, "addedMass") ?? 0.0, Num(s, "addedCost") ?? 0.0,
                    Num(s, "volumeAddedToParent") ?? 0.0, Num(s, "percentFilled"), Num(s, "defaultSubtypePriority") ?? 0.0, transforms, ReadResources(s),
                    ReadTextureEdits(s), ReadMaterialEdits(s), ReadNodeEdits(s), ReadModulePatches(s), ReadPartFields(s), Text(s, "upgradeRequired"), ReadEnabledNodes(s)));
            }
            list.Add(new B9SwitchModule(Text(m, "moduleID") ?? "", Text(m, "parentID"), Text(m, "switcherDescription"), Num(m, "baseVolume") ?? 0.0, Text(m, "tankType"), subtypes,
                Text(m, "switchInFlight") is { } flight && bool.TryParse(flight, out var inFlight) && inFlight));
        }
        return list;
    }

    /// <summary>The part-level keys a subtype can set (plan 1390 <b>[P]</b>, the wiki's subtype fields): written into the part's own config when the subtype is active.</summary>
    public static readonly IReadOnlyList<string> PartFieldKeys = new[] { "maxTemp", "skinMaxTemp", "crashTolerance", "breakingForce", "breakingTorque", "stackSymmetry" };

    /// <summary>The config key of an attachment node id as a subtype's <c>node</c> line or <c>NODE</c> node writes it (<c>top</c> is <c>node_stack_top</c>, <c>srfAttach</c> is <c>node_attach</c>).</summary>
    public static string NodeKeyOf(string id) =>
        id.StartsWith("node_", StringComparison.Ordinal) ? id
        : string.Equals(id, "srfAttach", StringComparison.OrdinalIgnoreCase) || string.Equals(id, "attach", StringComparison.OrdinalIgnoreCase) ? "node_attach"
        : "node_stack_" + id;

    private static IReadOnlyDictionary<string, string>? ReadPartFields(ConfigNode subtype)
    {
        Dictionary<string, string>? map = null;
        foreach (var key in PartFieldKeys)
            if (Num(subtype, key) is { } value)
                (map ??= new Dictionary<string, string>(StringComparer.Ordinal))[key] = value.ToString("R", CultureInfo.InvariantCulture);
        return map;
    }

    private static List<B9ModulePatch>? ReadModulePatches(ConfigNode subtype)
    {
        List<B9ModulePatch>? list = null;
        foreach (var m in subtype.Nodes)
        {
            if (!string.Equals(m.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var identifier = m.Nodes.FirstOrDefault(n => string.Equals(n.Name, "IDENTIFIER", StringComparison.Ordinal));
            if (identifier is null || Text(identifier, "name") is null)
                continue;
            var data = m.Nodes.FirstOrDefault(n => string.Equals(n.Name, "DATA", StringComparison.Ordinal)) ?? new ConfigNode("DATA");
            (list ??= new List<B9ModulePatch>()).Add(new B9ModulePatch(identifier, data));
        }
        return list;
    }

    /// <summary>The <c>transform</c> names every <c>ModuleB9DisableTransform</c> of a part's config hides for good (plan 1390 <b>[P]</b>).</summary>
    public static IReadOnlyList<string> ReadDisabledTransforms(ConfigNode partNode)
    {
        var list = new List<string>();
        foreach (var m in partNode.Nodes)
            if (string.Equals(m.Name, "MODULE", StringComparison.Ordinal) && string.Equals(Text(m, "name"), DisableTransformModuleName, StringComparison.Ordinal))
                list.AddRange(TransformsOf(m));
        return list;
    }

    /// <summary>
    /// Loads a subtype's module data on top of the part's modules (plan 1390 <b>[P]</b>): for each patch the first <c>MODULE</c> whose keys equal all of the patch's <c>IDENTIFIER</c> keys gets
    /// the <c>DATA</c> keys (a key replaces every value the module had for it) and nodes (a node name replaces every node of that name the module had, as the module's own load does for
    /// <c>PROPELLANT</c> or a curve). A patch that matches no module changes nothing. Returns a new node; the input is not edited.
    /// </summary>
    public static ConfigNode ApplyModulePatches(ConfigNode partNode, IReadOnlyList<B9ModulePatch> patches)
    {
        if (patches.Count == 0)
            return partNode;
        var children = new List<ConfigElement>(partNode.Children);
        foreach (var patch in patches)
        {
            var at = children.FindIndex(c => c is ConfigNode m && string.Equals(m.Name, "MODULE", StringComparison.Ordinal) && IdentifierMatches(m, patch.Identifier));
            if (at < 0)
                continue;
            var module = (ConfigNode)children[at];
            children[at] = new ConfigNode(module.Name, MergeData(module.Children, patch.Data)) { SourceFile = module.SourceFile, Line = module.Line };
        }
        return new ConfigNode(partNode.Name, children) { SourceFile = partNode.SourceFile, Line = partNode.Line };
    }

    private static bool IdentifierMatches(ConfigNode module, ConfigNode identifier)
    {
        foreach (var pair in identifier.Pairs)
        {
            var have = module.GetValues(pair.Key);
            if (have.Count == 0 || !string.Equals(have[0].Trim(), pair.Value.Trim(), StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    private static List<ConfigElement> MergeData(IReadOnlyList<ConfigElement> existing, ConfigNode data)
    {
        var dataKeys = new HashSet<string>(data.Pairs.Select(p => p.Key), StringComparer.Ordinal);
        var dataNodes = new HashSet<string>(data.Nodes.Select(n => n.Name), StringComparer.Ordinal);
        var result = new List<ConfigElement>(existing.Count + data.Children.Count);
        var keysWritten = new HashSet<string>(StringComparer.Ordinal);
        var nodesWritten = new HashSet<string>(StringComparer.Ordinal);
        void WriteKey(string key)
        {
            if (keysWritten.Add(key))
                foreach (var p in data.Pairs)
                    if (string.Equals(p.Key, key, StringComparison.Ordinal))
                        result.Add(p);
        }
        void WriteNodes(string name)
        {
            if (nodesWritten.Add(name))
                foreach (var n in data.Nodes)
                    if (string.Equals(n.Name, name, StringComparison.Ordinal))
                        result.Add(n);
        }
        foreach (var child in existing)
        {
            if (child is ConfigPair p && dataKeys.Contains(p.Key))
                WriteKey(p.Key);
            else if (child is ConfigNode n && dataNodes.Contains(n.Name))
                WriteNodes(n.Name);
            else
                result.Add(child);
        }
        foreach (var key in dataKeys)
            WriteKey(key);
        foreach (var name in dataNodes)
            WriteNodes(name);
        return result;
    }

    /// <summary>Sets <paramref name="fields"/> (key to value) on a part's own config: an existing key is replaced where it stood, a missing one is appended. Returns a new node.</summary>
    public static ConfigNode ApplyPartFields(ConfigNode partNode, IReadOnlyDictionary<string, string> fields)
    {
        if (fields.Count == 0)
            return partNode;
        var children = new List<ConfigElement>(partNode.Children.Count + fields.Count);
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (var child in partNode.Children)
        {
            if (child is ConfigPair p && fields.TryGetValue(p.Key, out var value))
            {
                if (written.Add(p.Key))
                    children.Add(new ConfigPair(p.Key, value));
                continue;
            }
            children.Add(child);
        }
        foreach (var (key, value) in fields)
            if (written.Add(key))
                children.Add(new ConfigPair(key, value));
        return new ConfigNode(partNode.Name, children) { SourceFile = partNode.SourceFile, Line = partNode.Line };
    }

    /// <summary>The <c>currentSubtype</c> each switcher module of a craft or saved part holds, by <c>moduleID</c> (empty when it keeps none).</summary>
    public static IReadOnlyDictionary<string, string> SavedChoices(IEnumerable<ConfigNode> partChildNodes)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var m in partChildNodes)
            if (string.Equals(m.Name, "MODULE", StringComparison.Ordinal) && string.Equals(Text(m, "name"), SwitchModuleName, StringComparison.Ordinal)
                && m.GetValues("currentSubtype") is { Count: > 0 } cs)
                result[Text(m, "moduleID") ?? ""] = cs[0].Trim();
        // Plan 753: a part's chosen ModuleDynamicNodes set travels with the saved choices (the key cannot be a module id).
        if (DynamicNodesData.SavedIndex(partChildNodes) is { } setIndex)
            result[DynamicNodesData.ChoiceKey] = setIndex.ToString(CultureInfo.InvariantCulture);
        return result;
    }

    private static B9Subtype? Active(B9SwitchModule module, IReadOnlyDictionary<string, string>? choices)
    {
        if (choices is not null && choices.TryGetValue(module.ModuleId, out var name))
            foreach (var s in module.Subtypes)
                if (Matches(s, name))
                    return s;
        return module.DefaultSubtype;
    }

    private static string? Localized(string? raw)
    {
        if (raw is null || !raw.StartsWith('#') || Periapsis.Data.Localization.LocalizationDictionary.Ambient is not { } dictionary)
            return raw;
        return dictionary.Lookup(Periapsis.Data.Localization.LocalizationDictionary.ActiveLanguage, raw.Trim()) is { Length: > 0 } text ? text : raw;
    }

    /// <summary>
    /// True when a saved <c>currentSubtype</c> names the subtype. The pack's own craft files hold the subtype's <b>displayed</b> text (a subtype named by a localisation key, such as
    /// <c>#LOC_M2X_Nosebay_S</c>, or one whose title says "Liquid Fuel" beside the name <c>LF</c>), not always the config's <c>name</c>: the name, the title and the language
    /// text of each count (corpus: 19 of 19 saved names match one of them). The language text needs <c>LocalizationDictionary.Ambient</c>.
    /// </summary>
    public static bool Matches(B9Subtype subtype, string saved) =>
        string.Equals(subtype.Name, saved, StringComparison.Ordinal)
        || string.Equals(subtype.Title, saved, StringComparison.Ordinal)
        || string.Equals(Localized(subtype.Name), saved, StringComparison.Ordinal)
        || string.Equals(Localized(subtype.Title), saved, StringComparison.Ordinal);

    /// <summary>
    /// The text a craft or save keeps as <c>currentSubtype</c> for a subtype (plan 678): what the pack's own craft files hold is the subtype's displayed text, its title (through the language
    /// file when it is a key), else its name; <see cref="Matches"/> reads that back, and the name too.
    /// </summary>
    public static string SavedText(B9Subtype subtype) => Localized(subtype.Title) ?? Localized(subtype.Name) ?? subtype.Name;

    /// <summary>True when two sets of saved choices bind a part alike (both null or empty count as the same).</summary>
    public static bool SameChoices(IReadOnlyDictionary<string, string>? a, IReadOnlyDictionary<string, string>? b)
    {
        if ((a?.Count ?? 0) != (b?.Count ?? 0))
            return false;
        if (a is null || b is null)
            return true;
        foreach (var pair in a)
            if (!b.TryGetValue(pair.Key, out var other) || !string.Equals(pair.Value, other, StringComparison.Ordinal))
                return false;
        return true;
    }

    /// <summary>
    /// The saved choices of a part's kept module nodes (plan 678), or null when it keeps none. The result is shared per list of nodes (a flight frame asks for every part's choices).
    /// </summary>
    public static IReadOnlyDictionary<string, string>? ChoicesOf(IReadOnlyList<ConfigNode>? keptModules)
    {
        if (keptModules is null || keptModules.Count == 0)
            return null;
        var choices = ChoicesCache.GetValue(keptModules, k => SavedChoices(k));
        return choices.Count == 0 ? null : choices;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<ConfigNode>, IReadOnlyDictionary<string, string>> ChoicesCache = new();

    /// <summary>
    /// The kept module nodes of a part with the switcher <paramref name="moduleId"/> set to <paramref name="subtype"/> (plan 678): the module's node gets (or keeps) its <c>currentSubtype</c> as
    /// <see cref="SavedText"/>, every other child of the node and every other node stays as it was; a part that kept no node for the module gets one. Returns new nodes; the input is not edited.
    /// </summary>
    public static IReadOnlyList<ConfigNode> WithChoice(IReadOnlyList<ConfigNode>? keptModules, string moduleId, B9Subtype subtype)
    {
        var result = new List<ConfigNode>(keptModules?.Count ?? 0);
        var text = SavedText(subtype);
        var done = false;
        foreach (var node in keptModules ?? Array.Empty<ConfigNode>())
        {
            if (!done && string.Equals(node.Name, "MODULE", StringComparison.Ordinal) && string.Equals(Text(node, "name"), SwitchModuleName, StringComparison.Ordinal)
                && string.Equals(Text(node, "moduleID") ?? "", moduleId, StringComparison.Ordinal))
            {
                var children = new List<ConfigElement>(node.Children.Count + 1);
                var written = false;
                foreach (var child in node.Children)
                {
                    if (child is ConfigPair p && string.Equals(p.Key, "currentSubtype", StringComparison.Ordinal))
                    {
                        if (!written)
                            children.Add(new ConfigPair("currentSubtype", text));
                        written = true;
                        continue;
                    }
                    children.Add(child);
                }
                if (!written)
                    children.Add(new ConfigPair("currentSubtype", text));
                result.Add(new ConfigNode(node.Name, children) { SourceFile = node.SourceFile, Line = node.Line });
                done = true;
                continue;
            }
            result.Add(node);
        }
        if (!done)
        {
            var fresh = new List<ConfigElement> { new ConfigPair("name", SwitchModuleName) };
            if (moduleId.Length > 0)
                fresh.Add(new ConfigPair("moduleID", moduleId));
            fresh.Add(new ConfigPair("currentSubtype", text));
            result.Add(new ConfigNode("MODULE", fresh));
        }
        return result;
    }

    /// <summary>Works out mass, cost, resources and objects of a part from its base values and the subtype each module is set to (a module with no choice takes its default).</summary>
    public static B9Resolved Resolve(
        IReadOnlyList<B9SwitchModule> modules,
        IReadOnlyDictionary<string, B9TankType> tankTypes,
        double baseMassTonnes,
        double? baseCost,
        IReadOnlyDictionary<string, string>? choices,
        IReadOnlyCollection<string>? disabledTransforms = null)
    {
        var active = new B9Subtype?[modules.Count];
        for (var i = 0; i < modules.Count; i++)
            active[i] = Active(modules[i], choices);

        double mass = baseMassTonnes, cost = baseCost ?? 0.0;
        var contributed = false;
        var amounts = new Dictionary<string, (double Max, double Amount)>(StringComparer.Ordinal);
        var chosen = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < modules.Count; i++)
        {
            var module = modules[i];
            if (active[i] is not { } subtype)
                continue;
            chosen[module.ModuleId] = subtype.Name;
            var volume = module.BaseVolume;
            for (var j = 0; j < modules.Count; j++)
                if (j != i && active[j] is { } child && modules[j].ParentId is { } pid && string.Equals(pid, module.ModuleId, StringComparison.Ordinal))
                    volume += child.VolumeAddedToParent;

            mass += subtype.AddedMass;
            cost += subtype.AddedCost;
            contributed |= subtype.AddedMass != 0.0 || subtype.AddedCost != 0.0;
            var typeName = subtype.TankType ?? module.TankType;
            B9TankType? tank = typeName is not null && tankTypes.TryGetValue(typeName, out var found) ? found : null;
            if (tank is not null)
            {
                mass += volume * tank.TankMass;
                cost += volume * tank.TankCost;
                contributed = true;
            }

            // The resources of the tank type, then the subtype's own (an own entry replaces the tank's of that name).
            var resources = new List<B9TankResource>(tank?.Resources ?? (IReadOnlyList<B9TankResource>)Array.Empty<B9TankResource>());
            foreach (var own in subtype.Resources)
            {
                var at = resources.FindIndex(r => string.Equals(r.Name, own.Name, StringComparison.Ordinal));
                if (at >= 0)
                    resources[at] = own;
                else
                    resources.Add(own);
            }
            foreach (var r in resources)
            {
                var percent = r.PercentFilled ?? subtype.PercentFilled ?? tank?.PercentFilled ?? 100.0;
                var max = volume * r.UnitsPerVolume;
                var amount = max * (Math.Clamp(percent, 0.0, 100.0) / 100.0);
                amounts.TryGetValue(r.Name, out var sum);
                amounts[r.Name] = (sum.Max + max, sum.Amount + amount);
            }
        }

        // Objects: a transform any module's subtypes name is managed; it shows only when every module that manages it shows it.
        var shown = new HashSet<string>(StringComparer.Ordinal);
        var managed = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < modules.Count; i++)
            foreach (var s in modules[i].Subtypes)
                foreach (var t in s.Transforms)
                    managed.Add(t);
        foreach (var t in managed)
        {
            var all = true;
            for (var i = 0; i < modules.Count && all; i++)
            {
                if (!modules[i].Subtypes.Any(s => s.Transforms.Contains(t)))
                    continue;
                all = active[i] is { } a && a.Transforms.Contains(t);
            }
            if (all)
                shown.Add(t);
        }
        var hidden = new List<string>();
        // Plan 1390: a ModuleB9DisableTransform object is hidden whatever any subtype shows.
        if (disabledTransforms is not null)
            foreach (var t in disabledTransforms)
            {
                shown.Remove(t);
                if (!hidden.Contains(t))
                    hidden.Add(t);
            }
        foreach (var t in managed)
            if (!shown.Contains(t) && !hidden.Contains(t))
                hidden.Add(t);

        // Plan 1390 [P]: a node some subtype of a module lists in its node lines is that module's to manage; it stays only when the module's active subtype lists it.
        var hiddenNodes = new List<string>();
        for (var i = 0; i < modules.Count; i++)
        {
            var managedNodes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in modules[i].Subtypes)
                if (s.EnabledNodes is { } listed)
                    foreach (var id in listed)
                        managedNodes.Add(NodeKeyOf(id));
            var enabled = new HashSet<string>(active[i]?.EnabledNodes?.Select(NodeKeyOf) ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            foreach (var key in managedNodes)
                if (!enabled.Contains(key) && !hiddenNodes.Contains(key))
                    hiddenNodes.Add(key);
        }

        var list = new List<B9ResolvedResource>(amounts.Count);
        foreach (var (name, v) in amounts)
            list.Add(new B9ResolvedResource(name, v.Max, v.Amount));
        // Plan 679: the texture, material and attachment node edits of the active subtypes, module order.
        var textures = new List<B9TextureEdit>();
        var materials = new List<B9MaterialEdit>();
        var nodeEdits = new List<B9NodeEdit>();
        var patches = new List<B9ModulePatch>();
        Dictionary<string, string>? fields = null;
        for (var i = 0; i < modules.Count; i++)
            if (active[i] is { } chosenSubtype)
            {
                if (chosenSubtype.ModulePatches is { } mp)
                    patches.AddRange(mp);
                if (chosenSubtype.PartFields is { } pf)
                    foreach (var (k, v) in pf)
                        (fields ??= new Dictionary<string, string>(StringComparer.Ordinal))[k] = v;
                if (chosenSubtype.TextureEdits is { } te)
                    textures.AddRange(te);
                if (chosenSubtype.MaterialEdits is { } me)
                    materials.AddRange(me);
                if (chosenSubtype.NodeEdits is { } ne)
                    nodeEdits.AddRange(ne);
            }
        return new B9Resolved(Math.Max(0.0, mass), baseCost is null && !contributed ? null : cost, list, shown, hidden, chosen,
            textures.Count == 0 ? null : textures, materials.Count == 0 ? null : materials, nodeEdits.Count == 0 ? null : nodeEdits,
            patches.Count == 0 ? null : patches, fields, hiddenNodes.Count == 0 ? null : hiddenNodes);
    }

    /// <summary>The most subtype combinations <see cref="HiddenAlternatives"/> tries for one part (a part with several big switchers keeps the default's boxes for the rest).</summary>
    public const int MaxCombinations = 64;

    /// <summary>
    /// The part bound to every combination of its switchers' subtypes whose hidden objects differ from the default's (plan 679), one per distinct <see cref="PartDefinition.B9ExtentKey"/>:
    /// what the per-subtype hull, extent box and computed drag cube are built for. Empty for a part with no switcher or whose subtypes all hide the same objects. At most
    /// <see cref="MaxCombinations"/> combinations are tried.
    /// </summary>
    public static IReadOnlyList<PartDefinition> HiddenAlternatives(PartDefinition part)
    {
        var modules = part.B9Modules;
        var result = new List<PartDefinition>();
        if (modules.Count == 0)
            return result;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var counts = modules.Select(m => Math.Max(1, m.Subtypes.Count)).ToArray();
        long total = 1;
        foreach (var c in counts)
            total = Math.Min(total * c, MaxCombinations);
        for (long n = 0; n < total; n++)
        {
            var choices = new Dictionary<string, string>(StringComparer.Ordinal);
            var rest = n;
            for (var i = 0; i < modules.Count; i++)
            {
                var at = (int)(rest % counts[i]);
                rest /= counts[i];
                if (modules[i].Subtypes.Count > 0)
                    choices[modules[i].ModuleId] = modules[i].Subtypes[at].Name;
            }
            var bound = part.WithB9Choices(choices);
            if (bound.B9ExtentKey is { } key && seen.Add(key))
                result.Add(bound);
        }
        return result;
    }

    /// <summary>The names of every resource any subtype of the modules can hold (the part's own <c>RESOURCE</c> of those names is the switcher's to set).</summary>
    public static HashSet<string> ManagedResources(IReadOnlyList<B9SwitchModule> modules, IReadOnlyDictionary<string, B9TankType> tankTypes)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var module in modules)
            foreach (var s in module.Subtypes)
            {
                if ((s.TankType ?? module.TankType) is { } tn && tankTypes.TryGetValue(tn, out var tank))
                    foreach (var r in tank.Resources)
                        names.Add(r.Name);
                foreach (var r in s.Resources)
                    names.Add(r.Name);
            }
        return names;
    }

    /// <summary>
    /// The part's config node with the resolved resources written in: the managed <c>RESOURCE</c> nodes are replaced by the switcher's (<c>amount</c> and <c>maxAmount</c>),
    /// every other child stays. Returns a new node; the input is not edited.
    /// </summary>
    public static ConfigNode ApplyToNode(ConfigNode partNode, HashSet<string> managed, B9Resolved resolved)
    {
        var children = new List<ConfigElement>(partNode.Children.Count + resolved.Resources.Count);
        var at = -1;
        var massWritten = false;
        foreach (var child in partNode.Children)
        {
            if (child is ConfigNode n && string.Equals(n.Name, "RESOURCE", StringComparison.Ordinal) && Text(n, "name") is { } rn && managed.Contains(rn))
            {
                if (at < 0)
                    at = children.Count;
                continue;
            }
            if (child is ConfigPair p && string.Equals(p.Key, "mass", StringComparison.Ordinal))
            {
                children.Add(new ConfigPair("mass", resolved.MassTonnes.ToString("R", CultureInfo.InvariantCulture)));
                massWritten = true;
                continue;
            }
            if (child is ConfigPair c && string.Equals(c.Key, "cost", StringComparison.Ordinal) && resolved.Cost is { } cost)
            {
                children.Add(new ConfigPair("cost", cost.ToString("R", CultureInfo.InvariantCulture)));
                continue;
            }
            children.Add(child);
        }
        var nodes = new List<ConfigElement>(resolved.Resources.Count);
        foreach (var r in resolved.Resources)
            nodes.Add(new ConfigNode("RESOURCE", new ConfigElement[]
            {
                new ConfigPair("name", r.Name),
                new ConfigPair("amount", r.Amount.ToString("R", CultureInfo.InvariantCulture)),
                new ConfigPair("maxAmount", r.MaxAmount.ToString("R", CultureInfo.InvariantCulture)),
            }));
        children.InsertRange(at < 0 ? children.Count : at, nodes);
        if (!massWritten)
            children.Add(new ConfigPair("mass", resolved.MassTonnes.ToString("R", CultureInfo.InvariantCulture)));
        var node = new ConfigNode(partNode.Name, children) { SourceFile = partNode.SourceFile, Line = partNode.Line };
        // Plan 1390: the bound subtypes' module data and part-level values go on last.
        return ApplyPartFields(ApplyModulePatches(node, resolved.ModulePatchList), resolved.PartFieldMap);
    }
}
