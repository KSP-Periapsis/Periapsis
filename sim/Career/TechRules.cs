// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Science;
using Periapsis.Sim.Science;

namespace Periapsis.Sim.Career;

/// <summary>Where a tech node stands (plan 407).</summary>
public enum TechNodeStatus
{
    /// <summary>Bought: its parts are available.</summary>
    Researched,

    /// <summary>Not bought, and the parents the node asks for are researched: it can be bought with enough science.</summary>
    Researchable,

    /// <summary>Not bought and the parents are not there yet.</summary>
    Locked,
}

/// <summary>What a research attempt came to (plan 407).</summary>
public enum ResearchResult
{
    /// <summary>The node is bought and its cost spent.</summary>
    Researched,

    /// <summary>The node was bought already; nothing changed.</summary>
    AlreadyResearched,

    /// <summary>No node has that id.</summary>
    UnknownNode,

    /// <summary>The parents the node needs (one with <c>anyToUnlock</c>, else all) are not researched.</summary>
    ParentsNotResearched,

    /// <summary>The balance is under the node's cost.</summary>
    NotEnoughScience,

    /// <summary>The game earns no science (sandbox): there is nothing to buy.</summary>
    NotInThisMode,

    /// <summary>The node costs more than the research building's level allows (plan 417); upgrade the building.</summary>
    OverResearchLimit,
}

/// <summary>
/// The tech tree's rules (plan 407, career step 07). A node can be bought when its parents are researched (one of them when <c>anyToUnlock</c> is set, else every one: <c>[P]</c>, the step doc's reading
/// of the key; a node with a single parent is the same either way) and the science balance holds its cost. A root has no parent to wait for.
/// </summary>
public static class TechRules
{
    /// <summary>True when the parents a node asks for are researched (a root always).</summary>
    public static bool ParentsSatisfied(TechNode node, TechState state)
    {
        if (node.Parents.Count == 0)
            return true;
        return node.AnyToUnlock ? node.Parents.Any(p => state.Has(p.ParentId)) : node.Parents.All(p => state.Has(p.ParentId));
    }

    /// <summary>The status of a node under a state.</summary>
    public static TechNodeStatus StatusOf(TechNode node, TechState state) =>
        state.Has(node.Id) ? TechNodeStatus.Researched : ParentsSatisfied(node, state) ? TechNodeStatus.Researchable : TechNodeStatus.Locked;

    /// <summary>What buying a node would come to now, without doing it (the Research button's enabled state and its tooltip).</summary>
    public static ResearchResult Check(TechTreeCatalogue tree, TechState state, string nodeId, double balance, bool inThisMode = true)
    {
        if (tree.Find(nodeId) is not { } node)
            return ResearchResult.UnknownNode;
        if (!inThisMode)
            return ResearchResult.NotInThisMode;
        if (state.Has(node.Id))
            return ResearchResult.AlreadyResearched;
        if (!ParentsSatisfied(node, state))
            return ResearchResult.ParentsNotResearched;
        return balance + 1e-9 < node.Cost ? ResearchResult.NotEnoughScience : ResearchResult.Researched;
    }

    /// <summary>
    /// Buys a node: checks the rules, spends its cost from the ledger and marks it researched. Nothing changes unless the result is <see cref="ResearchResult.Researched"/>. The ledger's balance is
    /// read through <see cref="ScienceLedger.Balance"/> (0 in sandbox, so <see cref="ResearchResult.NotInThisMode"/> comes first).
    /// </summary>
    public static ResearchResult TryResearch(TechTreeCatalogue tree, TechState state, ScienceLedger ledger, string nodeId)
    {
        var result = Check(tree, state, nodeId, ledger.Balance, ledger.Enabled);
        if (result != ResearchResult.Researched)
            return result;
        var node = tree.Find(nodeId)!;
        if (!ledger.TrySpend(node.Cost))
            return ResearchResult.NotEnoughScience;
        state.Add(node.Id);
        return ResearchResult.Researched;
    }

    /// <summary>One line for a result (the status line and the message log).</summary>
    public static string Words(ResearchResult result, TechNode? node) => result switch
    {
        ResearchResult.Researched => (node?.Title ?? "Node") + " researched.",
        ResearchResult.AlreadyResearched => (node?.Title ?? "Node") + " is researched already.",
        ResearchResult.UnknownNode => "No such technology.",
        ResearchResult.ParentsNotResearched => (node?.Title ?? "Node") + " needs " + (node is { AnyToUnlock: true } ? "one of the technologies before it" : "every technology before it") + " researched first.",
        ResearchResult.NotEnoughScience => "Not enough science for " + (node?.Title ?? "this node") + ".",
        ResearchResult.OverResearchLimit => (node?.Title ?? "This node") + " costs more than the Research and Development building can research at its level: upgrade it.",
        _ => "Sandbox: everything is available, so there is nothing to research.",
    };

    /// <summary>The parts a node unlocks (their <c>TechRequired</c> is its id), in the catalogue's listed order.</summary>
    public static IReadOnlyList<PartDefinition> PartsOf(PartCatalogue catalogue, string nodeId) =>
        catalogue.ListedParts.Where(p => string.Equals(p.TechRequired, nodeId, StringComparison.Ordinal)).ToList();
}

/// <summary>Why a part is not available (plan 407).</summary>
/// <param name="NodeId">The node that would unlock it (the part's <c>TechRequired</c>).</param>
/// <param name="NodeTitle">The node's title, or the id when the tree has no such node.</param>
/// <param name="Unresearchable">True when no node unlocks it (<see cref="TechTreeCatalogue.Unresearchable"/> or an id the tree lacks): researching never helps.</param>
/// <param name="NeedsEntryPurchase">True when the node is researched and only the entry cost (career) is unpaid.</param>
public sealed record PartLock(string NodeId, string NodeTitle, bool Unresearchable, bool NeedsEntryPurchase)
{
    /// <summary>The tooltip line for a locked part.</summary>
    public string Words =>
        Unresearchable ? "Not available in this game." :
        NeedsEntryPurchase ? "Researched. Buy it for its entry cost to use it." :
        "Research " + NodeTitle + " to unlock.";
}

/// <summary>
/// Which parts a game may use (plan 407, career README rule 7: gating is a filter, not a fork). Sandbox: all. Science: the parts of researched nodes. Career: the same, and, once funds exist, only the
/// parts whose entry cost is paid (<see cref="EntryGate"/>, the hook step 02 fills). A part with no <c>TechRequired</c> is always available (<c>[P]</c>: the prebuilt flag and the figure of a person
/// outside); one that names a node the tree lacks, or <see cref="TechTreeCatalogue.Unresearchable"/>, never is in a science or career game. A variant follows its part (the name is what is asked).
/// </summary>
public sealed class PartAvailability
{
    private readonly Func<TechTreeCatalogue?> _tree;
    private readonly Func<TechState?> _state;
    private readonly Func<bool> _enabled;

    /// <param name="tree">The tree (null: nothing is gated).</param>
    /// <param name="state">What is researched.</param>
    /// <param name="enabled">True when the game is a science or career one; sandbox is always available.</param>
    public PartAvailability(Func<TechTreeCatalogue?> tree, Func<TechState?> state, Func<bool> enabled)
    {
        _tree = tree;
        _state = state;
        _enabled = enabled;
    }

    /// <summary>The career hook (null until step 02): true when the part's entry cost is paid. Asked only for a part whose node is researched; a part with no entry cost is paid by definition.</summary>
    public Func<PartDefinition, bool>? EntryGate { get; set; }

    /// <summary>
    /// Plan 421: true for a part an accepted part-test contract hands out with the contract (<c>[H]</c>: the original offers such parts in the editor while the contract is active). Asked first, so such a part is
    /// available whatever its node or entry cost says. Null in a game without contracts.
    /// </summary>
    public Func<string, bool>? ContractProvides { get; set; }

    /// <summary>True when parts are gated at all (a science or career game with a tree).</summary>
    public bool Gated => _enabled() && _tree() is not null && _state() is not null;

    /// <summary>True when the part may be used.</summary>
    public bool IsAvailable(PartDefinition part) => LockOf(part) is null;

    /// <summary>
    /// Plan 1488: true when the part is unlocked by the tree and its entry cost, not merely handed out with an accepted part-test contract. What a contract may ask the player to build is judged by this:
    /// a test part is lent for the test and is not one the player can build a station from.
    /// </summary>
    public bool IsUnlocked(PartDefinition part) => LockOf(part, honourContractProvides: false) is null;

    /// <summary>Why the part is not available, or null when it is.</summary>
    public PartLock? LockOf(PartDefinition part) => LockOf(part, honourContractProvides: true);

    private PartLock? LockOf(PartDefinition part, bool honourContractProvides)
    {
        if (!Gated)
            return null;
        if (honourContractProvides && ContractProvides is { } provides && provides(part.Name))
            return null;
        var node = part.TechRequired;
        if (string.IsNullOrEmpty(node))
            return null;
        var tree = _tree()!;
        var state = _state()!;
        if (tree.Find(node) is not { } tech)
            return new PartLock(node!, node!, true, false);
        if (!state.Has(tech.Id))
            return new PartLock(tech.Id, tech.Title, false, false);
        if (EntryGate is { } gate && !gate(part))
            return new PartLock(tech.Id, tech.Title, false, true);
        return null;
    }

    /// <summary>The names of the parts in <paramref name="partNames"/> that are not available (looked up in the catalogue; a name the catalogue lacks is skipped), each once, in the order met.</summary>
    public IReadOnlyList<PartDefinition> LockedAmong(PartCatalogue catalogue, IEnumerable<string> partNames)
    {
        var result = new List<PartDefinition>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in partNames)
        {
            if (!catalogue.TryGet(name, out var def) || def is null || !seen.Add(def.Name))
                continue;
            if (!IsAvailable(def))
                result.Add(def);
        }
        return result;
    }

    /// <summary>
    /// The refusal text of a launch over locked parts: it names each part (through <paramref name="displayName"/>) with the node that unlocks it, or null when there are none. The editor's status line and the hub's notice show it.
    /// </summary>
    public string? LaunchRefusal(IReadOnlyList<PartDefinition> locked, Func<PartDefinition, string> displayName)
    {
        if (locked.Count == 0)
            return null;
        var items = locked.Select(p => displayName(p) + " (" + (LockOf(p)?.NodeTitle ?? "?") + ")").ToList();
        return "Cannot launch: " + (locked.Count == 1 ? "1 part is" : locked.Count + " parts are") + " not unlocked yet: " + string.Join(", ", items) + ".";
    }
}
