// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Content;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 1757: TweakScale's own patches (<c>GameData/TweakScale/patches</c>, ModuleManager syntax) are what add <c>MODULE { name = TweakScale }</c> to the
/// stock parts. The patcher must apply them with the mod on, and the stock fuel tank must carry the module after the patch. Reads a root with
/// <c>GameData/TweakScale</c> (<c>PERIAPSIS_MOD_CORPUS</c>, else the install); skipped without one.
/// </summary>
[Trait("Tier", "Install")]
public sealed class TweakScalePatchTests
{
    private readonly ITestOutputHelper _out;

    public TweakScalePatchTests(ITestOutputHelper output) => _out = output;

    private static void Dump(ConfigNode node, string indent, List<string> into, int depth = 0)
    {
        into.Add(indent + node.Name + " {");
        foreach (var child in node.Children)
        {
            if (child is ConfigNode n)
                Dump(n, indent + "  ", into, depth + 1);
            else if (child is ConfigPair p)
                into.Add(indent + "  " + p.Key + " = " + p.Value);
        }
        into.Add(indent + "}");
    }

    [ModFact("TweakScale")]
    public void Fuel_tank_patched_by_TweakScale_carries_its_module()
    {
        var gameData = Path.Combine(ModTier.RootRequired("TweakScale"), "GameData");
        var db = ConfigDatabase.Build(gameData, mods: new ModSet(new[] { "TweakScale" }));
        _out.WriteLine("TweakScale folder present: " + ModSet.AllOf(ConfigDatabase.TopFolders(gameData)).Includes("TweakScale"));
        _out.WriteLine("patch report: " + db.PatchReport.Summary());
        _out.WriteLine("mods present: " + string.Join(",", db.PatchReport.ModsPresent));
        foreach (var skip in db.PatchReport.Skips.Where(s => s.File.Contains("TweakScale", StringComparison.OrdinalIgnoreCase) || s.Text.Contains("fuelTank", StringComparison.Ordinal)).Take(40))
            _out.WriteLine("skip: " + skip);
        foreach (var z in db.PatchReport.ZeroMatchList.Where(z => z.Contains("fuelTank", StringComparison.Ordinal) || z.Contains("TweakScale", StringComparison.OrdinalIgnoreCase)).Take(40))
            _out.WriteLine("zero: " + z);
        foreach (var g in db.PatchReport.Guarded.Where(g => g.Contains("fuelTank", StringComparison.Ordinal)).Take(40))
            _out.WriteLine("guarded: " + g);
        _out.WriteLine("tweakscale files: " + string.Join(" | ", db.Files.Where(f => f.RelativePath.Contains("TweakScale/patches/Squad", StringComparison.OrdinalIgnoreCase)).Select(f => f.RelativePath + (f.Parsed ? "" : " ERR " + f.Error)).Take(5)));
        _out.WriteLine("zero-match total: " + db.PatchReport.ZeroMatchList.Count + " executed " + db.PatchReport.Executed + " gate closed " + db.PatchReport.GateClosed);
        var tank = db.TopLevel("PART").FirstOrDefault(p => p.Node.GetValues("name").Contains("fuelTank")).Node;
        Assert.NotNull(tank);
        var lines = new List<string>();
        Dump(tank, "", lines);
        foreach (var l in lines)
            _out.WriteLine(l);
        Assert.Contains(tank.Nodes, m => m.Name == "MODULE" && m.GetValues("name").Contains("TweakScale"));
    }

    /// <summary>
    /// Plan 1779: TweakScale 2.4.8.9's <c>patches/020_ScaleExponents.cfg</c> ends inside its last block (its closing brace is hidden by a <c>//}</c> comment). The file
    /// loads with every node before that block, and that block alone is reported as dropped (upstream issue TweakScale#377).
    /// </summary>
    [ModFact("TweakScale")]
    public void Scale_exponents_file_drops_only_its_unclosed_final_block()
    {
        var path = Path.Combine(ModTier.RootRequired("TweakScale"), "GameData", "TweakScale", "patches", "020_ScaleExponents.cfg");
        Assert.True(File.Exists(path), "the install has no TweakScale 2.4.8.9 copy: " + path);
        var result = ConfigParser.ParseFile(path);
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));
        var dropped = Assert.Single(result.DroppedBlocks);
        Assert.Equal("TWEAKSCALEEXPONENTS:NEEDS[TweakScaleExperimental]", dropped.Header);
        // The outermost block the file ends inside starts at line 748: its closing brace is the commented "//}" at line 776. The blocks at 785, 810 and 823
        // sit inside it, so they go with it; the blocks before line 748 stay.
        Assert.Equal(748, dropped.Line);
        Assert.True(result.File!.Elements.OfType<ConfigNode>().Any(n => n.Name == "TWEAKSCALEEXPONENTS"), "the blocks before the dropped one are kept");
    }
}
