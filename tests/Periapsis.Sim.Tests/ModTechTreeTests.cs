// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Data.Science;
using Periapsis.Data.Tests;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1392: a tech-tree mod (Community Tech Tree, data only: ModuleManager patches of the stock <c>TechTree</c> plus the parts' own patches) on the modded copy of the install
/// (<c>KspCorpus.RealInstallRoot</c>; returns early without a <c>CommunityTechTree</c> folder). Counts the tree, the patches gated on it and the parts' tech nodes.
/// </summary>
[Trait("Tier", "Install")]
public class ModTechTreeTests
{
    private readonly ITestOutputHelper _out;

    public ModTechTreeTests(ITestOutputHelper output) => _out = output;

    private static string? Root()
    {
        var real = KspCorpus.RealInstallRoot;
        return real != null && Directory.Exists(Path.Combine(real, "GameData", "CommunityTechTree")) ? real : null;
    }

    [InstallFact]
    public void Tech_tree_mod_extends_the_tree_and_every_part_resolves_to_a_node()
    {
        var root = Root();
        if (root == null)
            return;
        var database = ConfigDatabase.ForInstall(root);
        var tree = TechTreeCatalogue.FromDatabase(database);
        var catalogue = PartCatalogue.FromDatabase(database).Catalogue;
        var report = database.PatchReport;
        _out.WriteLine($"tree: {tree.All.Count} nodes, {tree.EdgeCount} parent links, roots {string.Join(",", tree.Roots.Select(n => n.Id))}, problems {tree.Problems.Count}, unread keys {tree.UnreadKeys.Count}");
        foreach (var p in tree.Problems.Take(20))
            _out.WriteLine("  problem: " + p);
        _out.WriteLine($"patches: statements {report.Statements}, executed {report.Executed}, gate closed {report.GateClosed}, zero match {report.ZeroMatch}, items skipped {report.ItemsSkipped}");
        var holders = database.TopLevel("TechTree").Count();
        var unresolved = new List<string>();
        int none = 0, unresearchable = 0, resolved = 0;
        foreach (var part in catalogue.Parts)
        {
            if (part.TechRequired is null)
                none++;
            else if (part.TechRequired == TechTreeCatalogue.Unresearchable)
                unresearchable++;
            else if (tree.Find(part.TechRequired) is null)
                unresolved.Add(part.Name + " -> " + part.TechRequired);
            else
                resolved++;
        }
        var stock = TechTreeCatalogue.FromInstall(KspCorpus.InstallRootRequired);
        var added = tree.All.Where(n => stock.Find(n.Id) is null).Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        var onAdded = catalogue.Parts.Where(p => p.TechRequired != null && added.Contains(p.TechRequired)).ToList();
        _out.WriteLine($"stock tree {stock.All.Count} nodes, {stock.EdgeCount} links; nodes the mod adds {added.Count}; stock nodes with changed parents {tree.All.Count(n => stock.Find(n.Id) is { } s && !s.Parents.Select(p => p.ParentId).OrderBy(x => x).SequenceEqual(n.Parents.Select(p => p.ParentId).OrderBy(x => x)))}; "
            + $"parts that need an added node {onAdded.Count} ({onAdded.Select(p => p.SourceNode.SourceFile?.Split('/')[0]).Distinct().Count()} folders)");
        _out.WriteLine("parts with no TechRequired: " + string.Join(", ", catalogue.Parts.Where(p => p.TechRequired is null).Select(p => p.Name)));
        _out.WriteLine($"TechTree holders {holders}; parts {catalogue.Parts.Count}: resolved {resolved}, unresearchable {unresearchable}, no node named {none}, unresolved {unresolved.Count}");
        foreach (var u in unresolved.Take(60))
            _out.WriteLine("  unresolved: " + u);
        Assert.Empty(unresolved);
        Assert.Empty(tree.Problems);
    }
}
