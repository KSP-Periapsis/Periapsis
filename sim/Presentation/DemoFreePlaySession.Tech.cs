// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Parts;
using Periapsis.Data.Science;
using Periapsis.Sim.Career;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Science;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 407 (career step 07): the tech tree in the session. The tree is read from the install (<see cref="TechTree"/>), what is researched is a <see cref="TechState"/> (<see cref="Tech"/>), the
/// rules are <see cref="TechRules"/> and the part filter every consumer takes is <see cref="PartAvailability"/> (sandbox: always true). Career step 01's <c>CareerState</c> can own the state later; this
/// session only needs the object and a mode check, so nothing here knows the step 01 files.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private TechState? _tech;
    private PartAvailability? _partAvailability;

    /// <summary>The tech tree of the install (set by <c>FlightSessionBootstrap</c>), or null when none was loaded.</summary>
    public TechTreeCatalogue? TechTree
    {
        get => _techTree;
        set
        {
            _techTree = value;
            TechTreeLoaded();
        }
    }

    private TechTreeCatalogue? _techTree;

    /// <summary>The part catalogue the R&amp;D screen lists a node's parts from (set by the bootstrap), or null.</summary>
    public PartCatalogue? TechParts { get; set; }

    /// <summary>What the game has researched. A new state starts with the tree's start nodes; the session keeps it in the save (<c>World.TechState</c>).</summary>
    public TechState Tech
    {
        get
        {
            if (_tech is null)
            {
                _tech = TechState.NewGame(TechTree);
                HookTech(_tech);
            }
            return _tech;
        }
    }

    /// <summary>
    /// Plan 2055: the career the mods read in an editor or the hub (<see cref="Periapsis.Sim.World.ExternalCareer"/>): funds, reputation, science and the tech
    /// nodes researched. The nodes are null in a sandbox (no tech gate), so a mod's tech query (TweakScale's scale steps) offers everything there.
    /// </summary>
    public Periapsis.Sim.World.ExternalCareer ExternalCareerForMods()
    {
        var mode = _gameMode;
        var career = Periapsis.Sim.Save.GameModeRules.HasFunds(mode) && Periapsis.Sim.Save.GameModeRules.HasReputation(mode);
        return new Periapsis.Sim.World.ExternalCareer(career, _funds?.Balance ?? 0.0, Reputation?.Value ?? 0.0, ScienceBalance, System.Array.Empty<(string, string, bool)>())
        {
            Researched = TechEnabled ? Tech.Nodes.ToList() : null,
        };
    }

    private void HookTech(TechState state)
    {
        state.Changed += () => World.TechState = state.ToNode();
        World.TechState = state.ToNode();
    }

    /// <summary>
    /// Puts the tree back in step with a freshly set <see cref="TechTree"/> (the bootstrap sets it after the session exists): a state built before the tree was there starts from its start nodes, one that
    /// already holds nodes is left alone.
    /// </summary>
    public void TechTreeLoaded()
    {
        if (_tech is { } state && state.Nodes.Count == 0 && TechTree is { } tree)
            foreach (var n in tree.StartNodes)
                state.Add(n.Id);
    }

    /// <summary>True when this game uses the tree (a science or career game); sandbox does not, and every part is available.</summary>
    public bool TechEnabled => TechTree is not null && ScienceModeGate.Enabled(_gameMode);

    /// <summary>The filter on parts every consumer takes (the editor's grid, the launch check). Sandbox: everything is available.</summary>
    public PartAvailability PartAvailability => _partAvailability ??= new PartAvailability(() => TechTree, () => Tech, () => ScienceModeGate.Enabled(_gameMode)) { EntryGate = EntryPaid };

    /// <summary>The display name of a part (the localisation resolves its title key).</summary>
    public string PartDisplayName(PartDefinition part) => PartNameResolver.ResolveDisplayName(part, Localization);

    /// <summary>
    /// Buys a node with science (plan 407). Posts a message for the outcome the player cares about (a node researched) and returns the result either way; nothing changes unless it is
    /// <see cref="ResearchResult.Researched"/>.
    /// </summary>
    public ResearchResult ResearchNode(string nodeId)
    {
        if (TechTree is not { } tree || RealScienceLedger is not { } ledger || TechNodeHidden(nodeId))
            return ResearchResult.UnknownNode;
        // Plan 417: the research building's level caps the cost of a node that can be bought (a node already researched or not yet reachable says that first).
        if (tree.Find(nodeId) is { } limited && TechOverResearchLimit(limited.Cost)
            && TechRules.Check(tree, Tech, nodeId, ledger.Balance, ledger.Enabled) is ResearchResult.Researched or ResearchResult.NotEnoughScience)
            return ResearchResult.OverResearchLimit;
        var result = TechRules.TryResearch(tree, Tech, ledger, nodeId);
        if (result == ResearchResult.Researched && tree.Find(nodeId) is { } node)
        {
            var parts = TechParts is null ? 0 : TechRules.PartsOf(TechParts, node.Id).Count;
            PostMessage(MessageCategory.Science, MessageSeverity.Good, Periapsis.Data.Localization.OwnText.Get("#PERI_msg_tech_title", node.Title),
                parts > 1 ? Periapsis.Data.Localization.OwnText.Get("#PERI_msg_tech_n", parts.ToString(CultureInfo.InvariantCulture), ledger.Balance.ToString("0.##", CultureInfo.InvariantCulture))
                : parts == 1 ? Periapsis.Data.Localization.OwnText.Get("#PERI_msg_tech_one", ledger.Balance.ToString("0.##", CultureInfo.InvariantCulture))
                : Periapsis.Data.Localization.OwnText.Get("#PERI_msg_tech_balance", ledger.Balance.ToString("0.##", CultureInfo.InvariantCulture)));
        }
        return result;
    }

    /// <summary>The parts of a craft file's text that are not available (none in sandbox or when every part is researched), each once, in the order the file names them.</summary>
    public IReadOnlyList<PartDefinition> LockedPartsInCraftText(string craftText, PartCatalogue catalogue)
    {
        if (!PartAvailability.Gated)
            return Array.Empty<PartDefinition>();
        var document = Periapsis.Data.Craft.CraftDocument.Parse(craftText);
        return PartAvailability.LockedAmong(catalogue, document.Parts.Select(p => Periapsis.Data.Craft.CraftDocument.GetPartName(p.PartValue)));
    }

    /// <summary>
    /// Why a craft file may not launch (plan 407): its text lists the locked parts with the node each needs, or null when it may. A file that cannot be read gives null (the spawn reports its own failure).
    /// </summary>
    public string? LaunchRefusalForCraftFile(string path, PartCatalogue catalogue)
    {
        if (!PartAvailability.Gated)
            return null;
        try
        {
            return PartAvailability.LaunchRefusal(LockedPartsInCraftText(File.ReadAllText(path), catalogue), PartDisplayName);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The debug cheat: researches every node without spending anything.</summary>
    public void UnlockAllTech()
    {
        if (TechTree is { } tree)
            Tech.AddAll(tree);
    }

    /// <summary>The debug cheat: adds science points to the balance (a science or career game).</summary>
    public void AddSciencePoints(double points) => RealScienceLedger?.Add(points);

    /// <summary>
    /// True for a node the screen does not show: the file marks it <c>hideEmpty</c> and no listed part names it. In the install that is exactly <c>nanolathing</c> and <c>experimentalMotors</c>, the two
    /// nodes that unlock no part (<c>docs/34</c> section 1), both ends of the tree. With no part catalogue nothing is hidden.
    /// </summary>
    public bool TechNodeHidden(string nodeId)
    {
        if (TechTree?.Find(nodeId) is not { HideEmpty: true } node || TechParts is null)
            return false;
        return TechRules.PartsOf(TechParts, node.Id).Count == 0;
    }

    /// <summary>The whole tree for the R&amp;D screen, with each node's status under the current state and balance.</summary>
    public TechTreeModel BuildTechTree()
    {
        if (TechTree is not { } tree)
            return new TechTreeModel(false, 0.0, Array.Empty<TechNodeView>(), Array.Empty<TechEdgeView>());
        var enabled = TechEnabled;
        var balance = ScienceBalance;
        var state = Tech;
        var counts = TechParts is null ? null : TechParts.ListedParts.Where(p => !string.IsNullOrEmpty(p.TechRequired)).GroupBy(p => p.TechRequired!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var nodes = new List<TechNodeView>();
        var edges = new List<TechEdgeView>();
        foreach (var n in tree.All)
        {
            var partCount = counts is not null && counts.TryGetValue(n.Id, out var c) ? c : 0;
            if (n.HideEmpty && counts is not null && partCount == 0)
                continue;
            nodes.Add(new TechNodeView(n.Id, n.Title, n.Icon, n.Cost, n.X, n.Y, n.Scale, TechRules.StatusOf(n, state), balance + 1e-9 >= n.Cost, n.AnyToUnlock, partCount));
            foreach (var p in n.Parents)
                edges.Add(new TechEdgeView(p.ParentId, n.Id, state.Has(p.ParentId)));
        }
        return new TechTreeModel(enabled, balance, nodes, edges);
    }

    /// <summary>The side panel of one node: its words, parents, parts and what the Research button would do. Null for an unknown id.</summary>
    public TechNodeDetail? BuildTechNodeDetail(string nodeId)
    {
        if (TechTree is not { } tree || tree.Find(nodeId) is not { } node || TechNodeHidden(nodeId))
            return null;
        var model = BuildTechTree();
        var view = model.Find(node.Id)!;
        var parents = node.Parents.Select(p => (p.ParentId, tree.Find(p.ParentId)?.Title ?? p.ParentId, Tech.Has(p.ParentId))).ToList();
        var rule = node.Parents.Count == 0 ? "" : node.Parents.Count == 1 ? "Needs the technology before it." : node.AnyToUnlock ? "Needs any one of the technologies before it." : "Needs all of the technologies before it.";
        var parts = new List<TechPartView>();
        if (TechParts is not null)
            foreach (var p in TechRules.PartsOf(TechParts, node.Id))
                parts.Add(new TechPartView(p.Name, PartDisplayName(p), p.MassTonnes, p.Cost, p.EntryCost, PartCatalogueQuery.CategoryOf(p), PartAvailability.IsAvailable(p)));
        var check = TechRules.Check(tree, Tech, node.Id, ScienceBalance, TechEnabled);
        if (check is ResearchResult.Researched or ResearchResult.NotEnoughScience && TechOverResearchLimit(node.Cost))
            check = ResearchResult.OverResearchLimit;
        return new TechNodeDetail(view, node.Description, rule, parents, parts, check, TechRules.Words(check, node));
    }

    /// <summary>
    /// Plan 412: what a search of the tech tree looks in, per node: its title and id and the name and title of every part it unlocks, lower case. Built from the tree's hidden-node rule, so it holds the
    /// nodes the screen draws. Empty with no tree.
    /// </summary>
    public IReadOnlyDictionary<string, string> BuildTechSearchIndex()
    {
        var index = new Dictionary<string, string>(StringComparer.Ordinal);
        if (TechTree is null)
            return index;
        foreach (var view in BuildTechTree().Nodes)
        {
            var text = new System.Text.StringBuilder();
            text.Append(view.Title).Append(' ').Append(view.Id);
            if (TechParts is not null)
                foreach (var p in TechRules.PartsOf(TechParts, view.Id))
                    text.Append(' ').Append(PartDisplayName(p)).Append(' ').Append(p.Name);
            index[view.Id] = text.ToString().ToLowerInvariant();
        }
        return index;
    }
}
