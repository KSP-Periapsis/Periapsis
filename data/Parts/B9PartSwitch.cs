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
    IReadOnlyList<B9NodeEdit>? NodeEdits = null);

/// <summary>A <c>ModuleB9PartSwitch</c> module of a part.</summary>
public sealed record B9SwitchModule(string ModuleId, string? ParentId, string? Description, double BaseVolume, string? TankType, IReadOnlyList<B9Subtype> Subtypes)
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
    IReadOnlyList<B9NodeEdit>? NodeEdits = null)
{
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
    public static readonly IReadOnlyCollection<string> ImplementedModules = new[] { SwitchModuleName, InfoModuleName };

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
            var key = edit.Id.StartsWith("node_", StringComparison.Ordinal) ? edit.Id
                : string.Equals(edit.Id, "srfAttach", StringComparison.OrdinalIgnoreCase) || string.Equals(edit.Id, "attach", StringComparison.OrdinalIgnoreCase) ? "node_attach"
                : "node_stack_" + edit.Id;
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
                    ReadTextureEdits(s), ReadMaterialEdits(s), ReadNodeEdits(s)));
            }
            list.Add(new B9SwitchModule(Text(m, "moduleID") ?? "", Text(m, "parentID"), Text(m, "switcherDescription"), Num(m, "baseVolume") ?? 0.0, Text(m, "tankType"), subtypes));
        }
        return list;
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
        return dictionary.Lookup("en-us", raw.Trim()) is { Length: > 0 } text ? text : raw;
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
        IReadOnlyDictionary<string, string>? choices)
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
        foreach (var t in managed)
            if (!shown.Contains(t))
                hidden.Add(t);

        var list = new List<B9ResolvedResource>(amounts.Count);
        foreach (var (name, v) in amounts)
            list.Add(new B9ResolvedResource(name, v.Max, v.Amount));
        // Plan 679: the texture, material and attachment node edits of the active subtypes, module order.
        var textures = new List<B9TextureEdit>();
        var materials = new List<B9MaterialEdit>();
        var nodeEdits = new List<B9NodeEdit>();
        for (var i = 0; i < modules.Count; i++)
            if (active[i] is { } chosenSubtype)
            {
                if (chosenSubtype.TextureEdits is { } te)
                    textures.AddRange(te);
                if (chosenSubtype.MaterialEdits is { } me)
                    materials.AddRange(me);
                if (chosenSubtype.NodeEdits is { } ne)
                    nodeEdits.AddRange(ne);
            }
        return new B9Resolved(Math.Max(0.0, mass), baseCost is null && !contributed ? null : cost, list, shown, hidden, chosen,
            textures.Count == 0 ? null : textures, materials.Count == 0 ? null : materials, nodeEdits.Count == 0 ? null : nodeEdits);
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
        return new ConfigNode(partNode.Name, children) { SourceFile = partNode.SourceFile, Line = partNode.Line };
    }
}
