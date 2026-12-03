// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 1818: Ferram Aerospace Research adds its geometry and aero part modules to every part through a patch (its <c>_FARPartModule.cfg</c>, gated
/// on <c>FOR[FerramAerospaceResearch]</c>). The patched part nodes must carry those MODULE nodes, or the flight has no FAR geometry module and FAR
/// turns its aerodynamics off. This check runs the patch engine on the install with every non-stock folder enabled and reads the stock parts.
/// </summary>
[Trait("Tier", "Install")]
public class FarGeometryPatchTests
{
    private readonly ITestOutputHelper _out;

    public FarGeometryPatchTests(ITestOutputHelper output) => _out = output;

    [ModFact("FerramAerospaceResearch")]
    public void The_geometry_and_aero_part_modules_reach_the_stock_parts_under_the_patch()
    {
        // The mod copy (PERIAPSIS_MOD_CORPUS, as the native host's tests read it), or an install that has the mod's folder.
        var root = ModTier.RootRequired("FerramAerospaceResearch");
        var gameData = Path.Combine(root, "GameData");
        var folders = Directory.GetDirectories(gameData).Select(Path.GetFileName).Where(f => f is not null && f != "Squad" && f != "SquadExpansion").Select(f => f!).ToList();
        var db = ConfigDatabase.ForInstall(root, new ModSet(folders));

        var parts = db.TopLevel("PART").ToList();
        var withGeometry = 0;
        var withAero = 0;
        var stockWithGeometry = new List<string>();
        var stockWithout = new List<string>();
        foreach (var p in parts)
        {
            var modules = p.Node.Nodes.Where(n => n.Name == "MODULE").Select(n => n.GetValues("name") is { Count: > 0 } v ? v[0].Trim() : "").ToList();
            var geometry = modules.Contains("GeometryPartModule");
            if (geometry) withGeometry++;
            if (modules.Contains("FARAeroPartModule")) withAero++;
            var name = p.Node.GetValues("name") is { Count: > 0 } nv ? nv[0].Trim() : "?";
            if (p.File.RelativePath.StartsWith("Squad", StringComparison.OrdinalIgnoreCase))
            {
                if (geometry) stockWithGeometry.Add(name);
                else stockWithout.Add(name);
            }
        }
        _out.WriteLine($"PART nodes {parts.Count}; GeometryPartModule {withGeometry}; FARAeroPartModule {withAero}");
        _out.WriteLine($"stock parts with GeometryPartModule {stockWithGeometry.Count}, without {stockWithout.Count}; first without: {string.Join(", ", stockWithout.Take(8))}");
        var farFile = db.Files.FirstOrDefault(f => f.RelativePath.EndsWith("_FARPartModule.cfg", StringComparison.OrdinalIgnoreCase));
        _out.WriteLine($"files {db.Files.Count}, parsed {db.ParsedFiles.Count()}, folders {folders.Count}; FAR patch file: {farFile?.RelativePath ?? "missing"} parsed {farFile?.Parsed} error {farFile?.Error}; patch nodes {db.PatchNodes.Count}");
        _out.WriteLine($"patch report: statements {db.PatchReport.Statements}, gate closed {db.PatchReport.GateClosed}, executed {db.PatchReport.Executed}, zero match {db.PatchReport.ZeroMatch}");
        Assert.True(stockWithGeometry.Count > 0, "no stock part carries FAR's GeometryPartModule after the patch");
    }
}
