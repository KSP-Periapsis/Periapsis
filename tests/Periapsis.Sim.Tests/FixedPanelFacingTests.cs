// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1438: a fixed solar panel's facing goes through the same assembly-to-body map as everything drawn (it took the X mirror alone, so a panel
/// facing out along assembly +Z or -Z was computed to face body up or down while drawn along -Y or +Y: a stock static XL panel read 9 % in full sun).
/// With the sun along the panel's drawn face (its model +Z carried through the part's rotation and the map) every stock fixed panel must read 100 %.
/// </summary>
public class FixedPanelFacingTests
{
    private readonly ITestOutputHelper _out;

    public FixedPanelFacingTests(ITestOutputHelper output) => _out = output;

    private static IEnumerable<(string Name, Quat Rotation)> Orientations()
    {
        yield return ("identity", Quat.Identity);
        yield return ("x+90", Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI / 2));
        yield return ("x-90", Quat.FromAxisAngle(Vec3.UnitX, -System.Math.PI / 2));
        yield return ("y+90", Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
        yield return ("y180", Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI));
        yield return ("z+90", Quat.FromAxisAngle(Vec3.UnitZ, System.Math.PI / 2));
    }

    private static double ExposureWithSunOnFace(string partName, SolarPanelEntry entry, Quat rotation)
    {
        var part = new CraftAssemblyPart("panel_1", partName, new Pose(Vec3.Zero, rotation), MassKg: 100.0);
        var inventory = new ResourceInventory(1.0, new[] { ResourceTank.Create(ResourceDefinition.ElectricCharge, 0, 1000) });
        var snap = ElectricalSystem.BuildSnapshot(new List<CraftAssemblyPart> { part }, inventory, new Dictionary<string, SolarPanelEntry> { [partName] = entry },
            new Dictionary<string, GeneratorEntry>(), new Dictionary<string, CommandModuleEntry>(), new Dictionary<string, ReactionWheelEcEntry>());
        var drawnFace = CraftAssembly.AssemblyToBodyPosition(rotation.Rotate(Vec3.UnitZ)).Normalized;
        return Vec3.Dot(snap.VariableGenerators[0].NormalBodyFrame, drawnFace);
    }

    [Fact]
    public void A_fixed_panel_reads_full_output_when_the_sun_is_along_its_drawn_face_at_every_orientation()
    {
        var entry = new SolarPanelEntry(1.0, false, false, false);
        foreach (var (name, rotation) in Orientations())
            Assert.InRange(ExposureWithSunOnFace("p", entry, rotation), 0.999999, 1.000001);
    }

    [InstallFact]
    public void Every_stock_fixed_panel_reads_full_output_with_the_sun_on_its_face()
    {
        var root = KspCorpus.InstallRootRequired;
        var catalogue = PartCatalogue.FromDatabase(ConfigDatabase.ForInstall(root)).Catalogue;
        var table = SolarPanelData.BuildByPartName(catalogue.Parts);
        var fixedPanels = 0;
        foreach (var part in catalogue.Parts)
        {
            if (!table.TryGetValue(part.JoinKey, out var entry) || entry.IsTracking)
                continue;
            fixedPanels++;
            foreach (var (name, rotation) in Orientations())
            {
                var after = ExposureWithSunOnFace(part.Name, entry, rotation);
                var before = Vec3.Dot(CraftAssembly.Mirror(rotation.Rotate(Vec3.UnitZ)).Normalized, CraftAssembly.AssemblyToBodyPosition(rotation.Rotate(Vec3.UnitZ)).Normalized);
                _out.WriteLine($"{part.Name} {name}: before {System.Math.Max(0, before):P0}, after {System.Math.Max(0, after):P0}");
                Assert.InRange(after, 0.999999, 1.000001);
            }
        }
        _out.WriteLine($"{fixedPanels} fixed panels of {table.Count} stock panel entries");
        Assert.True(fixedPanels > 0);
    }
}
