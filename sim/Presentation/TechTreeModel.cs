// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Career;

namespace Periapsis.Sim.Presentation;

/// <summary>One node of the tree as the R&amp;D screen draws it (plan 407): where, what, and how it stands. Built by <see cref="DemoFreePlaySession.BuildTechTree"/>; the head only draws it.</summary>
/// <param name="Id">The node id.</param>
/// <param name="Title">The resolved title.</param>
/// <param name="Icon">The icon name (<c>RDicon_...</c>), for the head to find in the install's textures.</param>
/// <param name="Cost">Science points to research it.</param>
/// <param name="X">Position from the data (screen right).</param>
/// <param name="Y">Position from the data (up is larger: the head flips it).</param>
/// <param name="Scale">The data's <c>scale</c> of the node.</param>
/// <param name="Status">Researched, researchable or locked.</param>
/// <param name="Affordable">True when the balance holds the cost.</param>
/// <param name="AnyToUnlock">True when one researched parent is enough (else every parent).</param>
/// <param name="PartCount">How many listed parts the node unlocks.</param>
public sealed record TechNodeView(string Id, string Title, string Icon, double Cost, double X, double Y, double Scale, TechNodeStatus Status, bool Affordable, bool AnyToUnlock, int PartCount);

/// <summary>One link from a parent to a node (plan 407). <paramref name="Lit"/> is true when the parent is researched (the line is drawn bright).</summary>
public sealed record TechEdgeView(string From, string To, bool Lit);

/// <summary>A part a node unlocks, for the details panel (plan 407).</summary>
/// <param name="Name">The part name (the key the preview renderer takes).</param>
/// <param name="Title">The display name.</param>
/// <param name="MassTonnes">Mass in tonnes, when the file states one.</param>
/// <param name="Cost">Cost in funds, when stated.</param>
/// <param name="EntryCost">The entry cost (career), when stated.</param>
/// <param name="Category">The part's category.</param>
/// <param name="Available">True when the part may be used now.</param>
public sealed record TechPartView(string Name, string Title, double? MassTonnes, double? Cost, double? EntryCost, string Category, bool Available);

/// <summary>The details of one node (plan 407): what the side panel shows and what the Research button does.</summary>
public sealed record TechNodeDetail(
    TechNodeView Node,
    string Description,
    string ParentRule,
    IReadOnlyList<(string Id, string Title, bool Researched)> Parents,
    IReadOnlyList<TechPartView> Parts,
    ResearchResult Check,
    string CheckWords)
{
    /// <summary>True when the Research button is enabled.</summary>
    public bool CanResearch => Check == ResearchResult.Researched;
}

/// <summary>The whole tree for the R&amp;D screen (plan 407): the nodes, the links, the balance and a headline. Disabled in sandbox (the tree is hidden there).</summary>
public sealed class TechTreeModel
{
    public TechTreeModel(bool enabled, double balance, IReadOnlyList<TechNodeView> nodes, IReadOnlyList<TechEdgeView> edges)
    {
        Enabled = enabled;
        Balance = balance;
        Nodes = nodes;
        Edges = edges;
    }

    /// <summary>False in sandbox: everything is available and the tree is not shown.</summary>
    public bool Enabled { get; }

    /// <summary>The science points in hand.</summary>
    public double Balance { get; }

    public IReadOnlyList<TechNodeView> Nodes { get; }

    public IReadOnlyList<TechEdgeView> Edges { get; }

    /// <summary>How many nodes are researched.</summary>
    public int ResearchedCount => Nodes.Count(n => n.Status == TechNodeStatus.Researched);

    /// <summary>The node with this id, or null.</summary>
    public TechNodeView? Find(string id) => Nodes.FirstOrDefault(n => n.Id == id);

    /// <summary>The headline of the screen.</summary>
    public string Header => !Enabled
        ? Periapsis.Data.Localization.OwnText.Get("#PERI_l4_tt_sandbox")
        : Periapsis.Data.Localization.OwnText.Get("#PERI_l4_tt_header", Balance.ToString("0.##", CultureInfo.InvariantCulture), ResearchedCount.ToString(CultureInfo.InvariantCulture), Nodes.Count.ToString(CultureInfo.InvariantCulture));

    /// <summary>The bounding box of the nodes' positions (minX, minY, maxX, maxY), for fitting the view; zeros when empty.</summary>
    public (double MinX, double MinY, double MaxX, double MaxY) Bounds()
    {
        if (Nodes.Count == 0)
            return (0, 0, 0, 0);
        return (Nodes.Min(n => n.X), Nodes.Min(n => n.Y), Nodes.Max(n => n.X), Nodes.Max(n => n.Y));
    }
}
