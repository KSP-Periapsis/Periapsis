using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 112 M1: every <c>ModuleControlSurface</c> part in the reference install becomes a lifting-surface entry,
/// and its normal axis is the axis of the part's broad drag-cube face.
/// </summary>
public class ControlSurfaces112Tests
{
    private readonly ITestOutputHelper _out;
    public ControlSurfaces112Tests(ITestOutputHelper o) => _out = o;

    private static readonly string[] ExpectedParts =
    {
        "AdvancedCanard", "airlinerCtrlSrf", "airlinerTailFin", "CanardController", "elevon2", "elevon3", "elevon5",
        "R8winglet", "smallCtrlSrf", "StandardCtrlSrf", "tailfin", "winglet3",
        "wingShuttleElevon1", "wingShuttleElevon2", "wingShuttleRudder",
    };

    [Fact]
    public void Corpus_has_15_control_surfaces_whose_normal_axis_is_the_broad_drag_cube_face()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var partsPath = Path.Combine(root, "GameData", "Squad", "Parts");
        var cubesPath = Path.Combine(root, "PartDatabase.cfg");
        if (!Directory.Exists(partsPath) || !File.Exists(cubesPath)) { _out.WriteLine("no parts dir / PartDatabase"); return; }

        var (catalogue, _) = PartCatalogue.FromDirectory(partsPath);
        var cubes = DragCubeSet.ParseFile(cubesPath);
        var data = LiftingSurfaceData.Build(catalogue.Parts);

        // Denominator: parts carrying a ModuleControlSurface block at all.
        var withModule = catalogue.Parts.Count(p => p.SourceNode.Nodes.Any(n =>
            n.Name == LiftingSurfaceData.ModuleNodeName
            && n.GetValues("name") is { Count: > 0 } names
            && names[0] == LiftingSurfaceData.ControlModuleName));
        var controls = data.Entries.Where(e => e.ControlRangeDegrees != null).ToList();
        _out.WriteLine($"ModuleControlSurface: {controls.Count} of {withModule} parts parsed ({catalogue.Parts.Count} parts in catalogue)");
        _out.WriteLine("part | area m2 | range deg | ctrl area | actuator | transform | axis sign | cube X/Y/Z area | broad | match");

        var mismatches = new List<string>();
        foreach (var e in controls.OrderBy(e => e.PartName, StringComparer.Ordinal))
        {
            var cube = cubes.Parts.FirstOrDefault(p => p.Url.EndsWith("/" + e.PartName, StringComparison.Ordinal))
                is { } pc ? (pc.ByLabel.TryGetValue("Default", out var d) ? d : pc.Cubes[0]) : null;
            string broad = "?", areas = "no cube";
            if (cube != null)
            {
                var x = System.Math.Max(cube.XA.Area, cube.XB.Area);
                var y = System.Math.Max(cube.YA.Area, cube.YB.Area);
                var z = System.Math.Max(cube.ZA.Area, cube.ZB.Area);
                broad = x >= y && x >= z ? "X" : y >= z ? "Y" : "Z";
                areas = $"{x:F3}/{y:F3}/{z:F3}";
            }
            var match = broad[0] == e.NormalAxis;
            _out.WriteLine($"{e.PartName} | {e.Area:F3} | {e.ControlRangeDegrees} | {e.ControlAreaFraction} | "
                + $"{e.ActuatorSpeedDegreesPerSecond} | {e.ControlTransformName ?? "-"} | {e.NormalAxis}{(e.NormalSign < 0 ? "-" : "+")} | {areas} | {broad} | {(match ? "ok" : "MISMATCH")}");
            if (!match) mismatches.Add(e.PartName);
        }

        Assert.Equal(withModule, controls.Count);
        Assert.Equal(15, controls.Count);
        Assert.Equal(ExpectedParts.OrderBy(n => n, StringComparer.Ordinal), controls.Select(e => e.PartName).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal(13, controls.Count(e => e.ControlTransformName != null));
        foreach (var e in controls)
        {
            Assert.InRange(e.ControlRangeDegrees!.Value, 10, 25);
            Assert.InRange(e.ControlAreaFraction!.Value, 0.2, 1.0);
            Assert.InRange(e.ActuatorSpeedDegreesPerSecond!.Value, 25, 40);
            Assert.True(e.Area > 0);
        }
        // No part carries both modules, and wings carry none of the control fields.
        Assert.All(data.Entries.Where(e => e.ControlRangeDegrees == null), e => Assert.Null(e.ControlTransformName));
        Assert.True(mismatches.Count == 0, "normal axis differs from the broad drag-cube face: " + string.Join(", ", mismatches));
    }
}
