// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Runtime.CompilerServices;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>A part module this build does not implement, with the parts that declare it (plan 663).</summary>
public sealed record UnsupportedModule(string Name, IReadOnlyList<string> Parts);

/// <summary>
/// Which part modules the engine implements, and which it leaves inert (plan 663, phase 6 of plan 623). A module is <b>known</b> when a part of the stock folders
/// (<c>Squad</c>, <c>SquadExpansion</c>, or a part with no source file) declares it: the engine either implements it or knows it has no effect. Every other
/// <c>MODULE</c> name on a part (a plugin's module of a third-party pack) is <b>unsupported</b>: the part still loads and is placeable, the module does nothing, and its
/// config and the state a craft or save kept for it are written back unchanged (<see cref="Periapsis.Data.Craft.CraftMissingParts"/> and the draft's kept module nodes).
/// A plugin file is never opened, so there is no other source of truth for "implemented" than what the stock parts need.
/// </summary>
public sealed class ModuleSupport
{
    /// <summary>True for a part declared in a folder other than the stock ones (<see cref="Periapsis.Data.Content.ModFolderReport.StockFolders"/>); a part with no source file counts as stock.</summary>
    private static bool IsModPart(PartDefinition part) =>
        part.SourceNode.SourceFile is { } file && file.IndexOf('/') > 0
        && !file.StartsWith("Squad/", StringComparison.OrdinalIgnoreCase) && !file.StartsWith("SquadExpansion/", StringComparison.OrdinalIgnoreCase);

    private readonly HashSet<string> _known;

    private readonly HashSet<string> _unsupportedNames;

    private ModuleSupport(HashSet<string> known, IReadOnlyList<UnsupportedModule> unsupported)
    {
        _known = known;
        Unsupported = unsupported;
        _unsupportedNames = new HashSet<string>(unsupported.Select(u => u.Name), StringComparer.Ordinal);
    }

    /// <summary>The unsupported modules, in ordinal name order, each with the (sorted) names of the parts that declare it.</summary>
    public IReadOnlyList<UnsupportedModule> Unsupported { get; }

    /// <summary>The module names the stock parts declare.</summary>
    public IReadOnlyCollection<string> KnownModules => _known;

    /// <summary>True when <paramref name="moduleName"/> is a module the stock parts declare (compared exactly: a loader must match the name byte for byte).</summary>
    public bool IsKnown(string moduleName) => _known.Contains(moduleName);

    /// <summary>The module names a part's own config declares, in order, without duplicates.</summary>
    public static IReadOnlyList<string> ModuleNamesOf(PartDefinition part) => ModuleNamesOf(part.SourceNode);

    /// <summary>The <c>name</c> of every <c>MODULE</c> child of a node, in order, without duplicates.</summary>
    public static IReadOnlyList<string> ModuleNamesOf(ConfigNode node)
    {
        var names = new List<string>();
        foreach (var child in node.Nodes)
        {
            if (!string.Equals(child.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var values = child.GetValues("name");
            if (values.Count == 0)
                continue;
            var name = values[0].Trim();
            if (name.Length > 0 && !names.Contains(name))
                names.Add(name);
        }
        return names;
    }

    /// <summary>The modules of <paramref name="part"/> this build leaves inert, in the part's order.</summary>
    public IReadOnlyList<string> UnsupportedOf(PartDefinition part)
    {
        List<string>? result = null;
        foreach (var name in ModuleNamesOf(part))
            if (!_known.Contains(name))
                (result ??= new List<string>()).Add(name);
        return result is null ? Array.Empty<string>() : result;
    }

    /// <summary>Builds the table from a part list: the stock parts' module names are known, any other part's remaining names are unsupported.</summary>
    public static ModuleSupport Build(IEnumerable<PartDefinition> parts, IEnumerable<string>? unpatchedStockModules = null)
    {
        // Plan 673: the plugin modules this project reimplements from their configs (phase 7) count as known whichever folder declares them.
        var known = new HashSet<string>(B9PartSwitch.ImplementedModules, StringComparer.Ordinal);
        // Plan 1395: a plugin module with a registered behaviour (stock equivalent or stepped) is implemented too.
        foreach (var registered in Periapsis.Data.Parts.Modules.ModuleBehaviourRegistry.Names)
            known.Add(registered);
        var list = parts as IReadOnlyList<PartDefinition> ?? parts.ToList();
        // Plan 1388: when the unpatched stock trees' names are given they are the stock set: a plugin module a mod patches onto a stock part must not count as stock.
        // Stock parts of no stock folder (no source file) still count by their own modules.
        if (unpatchedStockModules is not null)
            foreach (var name in unpatchedStockModules)
                known.Add(name);
        foreach (var part in list)
            if (!IsModPart(part) && (unpatchedStockModules is null || !(part.SourceNode.SourceFile is { } f && f.IndexOf('/') > 0)))
                foreach (var name in ModuleNamesOf(part))
                    known.Add(name);

        var byModule = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var part in list)
        {
            // Plan 1388: every part counts, a stock part too (a mod's patch may have put a plugin module on it); a stock part's own modules are all known.
            foreach (var name in ModuleNamesOf(part))
            {
                if (known.Contains(name))
                    continue;
                if (!byModule.TryGetValue(name, out var names))
                    byModule[name] = names = new List<string>();
                names.Add(part.Name);
            }
        }

        var unsupported = new List<UnsupportedModule>(byModule.Count);
        foreach (var (name, names) in byModule)
        {
            names.Sort(StringComparer.Ordinal);
            unsupported.Add(new UnsupportedModule(name, names));
        }
        return new ModuleSupport(known, unsupported);
    }

    private static readonly ConditionalWeakTable<object, ModuleSupport> Cache = new();

    /// <summary>The table of a catalogue (built with it).</summary>
    public static ModuleSupport For(PartCatalogue catalogue) => catalogue.Modules;

    /// <summary>The table of a name map (the catalogue's <see cref="PartCatalogue.ByName"/>), built once per map instance.</summary>
    public static ModuleSupport For(IReadOnlyDictionary<string, PartDefinition> byName) => Cache.GetValue(byName, m => Build(((IReadOnlyDictionary<string, PartDefinition>)m).Values));

    /// <summary>The boot report: one line per unsupported module, naming up to five parts, nothing when there is none.</summary>
    public IReadOnlyList<string> BootLines()
    {
        var lines = new List<string>(Unsupported.Count);
        foreach (var module in Unsupported)
        {
            // Plan 1801: a module a loaded mod DLL runs is supported (the native host's), not inert.
            if (ExternallySupplied?.Invoke(module.Name) == true)
                continue;
            var shown = string.Join(", ", module.Parts.Take(5));
            var more = module.Parts.Count > 5 ? $" and {module.Parts.Count - 5} more" : "";
            lines.Add($"[Periapsis] Module {module.Name} is not supported and stays inert on {module.Parts.Count} part(s): {shown}{more}");
        }
        return lines;
    }

    /// <summary>
    /// The <c>MODULE</c> nodes of a craft part (or saved part) this build does not implement: those whose name a part of the catalogue declares and no stock part does
    /// (<see cref="Unsupported"/>). The list is the nodes themselves, kept verbatim, in file order; null when there are none.
    /// </summary>
    public IReadOnlyList<ConfigNode>? UnsupportedNodesOf(IEnumerable<ConfigNode> childNodes) => KeptNodes(childNodes, includeImplemented: false);

    /// <summary>
    /// Plan 673: the nodes <see cref="UnsupportedNodesOf"/> keeps plus those of the plugin modules this build implements but writes no state for (the B9 part switch: its
    /// <c>currentSubtype</c> is read, never changed by the editor, and must survive a save). The editor draft and the saved part keep these.
    /// </summary>
    public IReadOnlyList<ConfigNode>? KeptNodesOf(IEnumerable<ConfigNode> childNodes) => KeptNodes(childNodes, includeImplemented: true);

    /// <summary>
    /// Plan 1616: module names whose craft nodes are kept as well (set by the sim while a module provider runs modules from outside: their persistent fields,
    /// edited in the editor, ride the craft file to the flight). Null: none.
    /// </summary>
    public static Func<string, bool>? ExternallyKept { get; set; }

    /// <summary>
    /// Plan 1801: module names a loaded mod DLL runs (the external provider's <c>SuppliesModule</c>, set with the provider): not reported as unsupported
    /// by <see cref="BootLines"/>. Null: none.
    /// </summary>
    public static Func<string, bool>? ExternallySupplied { get; set; }

    private IReadOnlyList<ConfigNode>? KeptNodes(IEnumerable<ConfigNode> childNodes, bool includeImplemented)
    {
        if (Unsupported.Count == 0 && !includeImplemented)
            return null;
        List<ConfigNode>? kept = null;
        foreach (var node in childNodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var values = node.GetValues("name");
            if (values.Count == 0)
                continue;
            var name = values[0].Trim();
            // Plan 753: the node-set choice (ModuleDynamicNodes) is read, and a part keeps its module node so a save writes it back.
            if (!_unsupportedNames.Contains(name) && !(includeImplemented && (B9PartSwitch.ImplementedModules.Contains(name) || name == DynamicNodesData.ModuleName || Modules.ModuleEngineTuning.KeepsNode(name)
                    || ExternallyKept?.Invoke(name) == true)))
                continue;
            (kept ??= new List<ConfigNode>()).Add(node);
        }
        return kept;
    }
}
