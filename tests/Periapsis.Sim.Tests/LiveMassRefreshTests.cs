// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Units;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 232: the centre of mass and moment of inertia follow the propellant left.</summary>
public class LiveMassRefreshTests
{
    // Engine 1,500 kg dry at y=-4; two tanks 100 kg dry each at y=0 and y=4, 1,000 units of 1 kg/unit fuel apiece.
    private const string PartsText = """
        PART
        {
            name = eng
            mass = 1.5
        }
        PART
        {
            name = tnk
            mass = 0.1
            RESOURCE
            {
                name = LiquidFuel
                amount = 1000
                maxAmount = 1000
            }
        }
        """;

    private const string CraftText = """
        PART
        {
            part = eng_1
            pos = 0,-4,0
            rot = 0,0,0,1
            link = tnk_2
        }
        PART
        {
            part = tnk_2
            pos = 0,0,0
            rot = 0,0,0,1
            link = eng_1
            link = tnk_3
        }
        PART
        {
            part = tnk_3
            pos = 0,4,0
            rot = 0,0,0,1
            link = tnk_2
        }
        """;

    private static readonly Dictionary<string, double> Densities = new(StringComparer.Ordinal) { ["LiquidFuel"] = 1.0 };

    private static (CraftAssembly Asm, ResourceInventory Inv, Dictionary<string, double> Dry) Fixture()
    {
        var craft = CraftDocument.Parse(CraftText);
        var cat = PartCatalogue.FromText(PartsText);
        var asm = CraftAssembly.Build(craft, cat, Densities);
        var inv = CraftResourceBuilder.BuildInventory(craft, cat, Densities).Inventory;
        var dry = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var kv in cat.ByName)
            if (MassUnits.PartMassKg(kv.Value) is double m) dry[kv.Key] = m;
        return (asm, inv, dry);
    }

    private static double ComY(IReadOnlyList<CraftAssemblyPart> parts)
    {
        double m = 0, w = 0;
        foreach (var p in parts) { m += p.MassKg ?? 0; w += (p.MassKg ?? 0) * p.LocalPose.Position.Y; }
        return w / m;
    }

    private static ResourceInventory Drain(ResourceInventory inv, string ownerId)
    {
        var tanks = new List<ResourceTank>(inv.Tanks);
        for (var i = 0; i < tanks.Count; i++)
            if (tanks[i].OwnerPartInstanceId == ownerId) tanks[i] = tanks[i].WithAmount(0);
        return inv.WithTanks(tanks);
    }

    [Fact]
    public void At_spawn_nothing_is_refreshed_and_the_com_is_the_wet_com()
    {
        var (asm, inv, dry) = Fixture();
        // wet: (1500*-4 + 1100*0 + 1100*4) / 3700
        Assert.Equal((-6000.0 + 4400.0) / 3700.0, ComY(asm.Parts), 9);
        Assert.Null(LiveMassRefresh.Refresh(asm.Parts, inv, dry, new Dictionary<string, double>(), force: true));
    }

    [Fact]
    public void Draining_the_forward_tank_moves_the_com_aft_and_changes_the_inertia()
    {
        var (asm, inv, dry) = Fixture();
        var scratch = new Dictionary<string, double>();
        var drained = Drain(inv, "tnk_3");
        var fresh = LiveMassRefresh.Refresh(asm.Parts, drained, dry, scratch);
        Assert.NotNull(fresh);

        // forward tank 1,100 -> 100 kg: (1500*-4 + 1100*0 + 100*4) / 2700
        Assert.Equal((-6000.0 + 400.0) / 2700.0, ComY(fresh!), 9);
        Assert.True(ComY(fresh!) < ComY(asm.Parts));

        var comBefore = new Vec3(0, ComY(asm.Parts), 0);
        var comAfter = new Vec3(0, ComY(fresh!), 0);
        Assert.NotEqual(MomentOfInertia.Compute(asm.Parts, comBefore), MomentOfInertia.Compute(fresh!, comAfter));

        // Idempotent: the refreshed list against the same inventory has nothing left to do.
        Assert.Null(LiveMassRefresh.Refresh(fresh!, drained, dry, scratch, force: true));
    }

    [Fact]
    public void What_a_mods_module_added_to_a_part_stays_in_its_mass_through_a_refresh()
    {
        var (asm, inv, dry) = Fixture();
        var scratch = new Dictionary<string, double>();
        // A mod's module put 300 kg into the forward tank part in flight (CraftAssemblyPart.ExternalMassKg is part of MassKg).
        var parts = asm.Parts.ToList();
        var at = parts.FindIndex(p => p.PartInstanceId == "tnk_3");
        parts[at] = parts[at] with { MassKg = parts[at].MassKg + 300.0, ExternalMassKg = 300.0 };
        Assert.Null(LiveMassRefresh.Refresh(parts, inv, dry, scratch, force: true)); // already what the formula says: nothing to do
        var fresh = LiveMassRefresh.Refresh(parts, Drain(inv, "tnk_3"), dry, scratch, force: true);
        Assert.NotNull(fresh);
        Assert.Equal(100.0 + 300.0, fresh![at].MassKg!.Value, 9); // dry 100 + contents 0 + the added 300 (negative control: 100 without the field)
        Assert.Equal(300.0, fresh[at].ExternalMassKg, 9);
    }

    [Fact]
    public void A_change_under_the_threshold_keeps_the_list()
    {
        var (asm, inv, dry) = Fixture();
        var tanks = new List<ResourceTank>(inv.Tanks);
        tanks[1] = tanks[1].WithAmount(tanks[1].Amount - 0.5); // 0.5 kg of 3,700
        var nudged = inv.WithTanks(tanks);
        var scratch = new Dictionary<string, double>();
        Assert.Null(LiveMassRefresh.Refresh(asm.Parts, nudged, dry, scratch));
        Assert.NotNull(LiveMassRefresh.Refresh(asm.Parts, nudged, dry, scratch, force: true));
    }

    [Fact]
    public void A_stage_split_after_a_drain_reads_the_refreshed_masses()
    {
        var (asm, inv, dry) = Fixture();
        var fresh = LiveMassRefresh.Refresh(asm.Parts, Drain(inv, "tnk_3"), dry, new Dictionary<string, double>())!;
        double total = 0;
        foreach (var p in fresh) total += p.MassKg ?? 0;
        Assert.Equal(2700.0, total, 6);
    }

    private const string FlightParts = """
        PART
        {
            name = pod
            mass = 0.5
        }
        PART
        {
            name = dense
            mass = 0.1
            RESOURCE
            {
                name = LiquidFuel
                amount = 400000
                maxAmount = 400000
                flowMode = ALL_VESSEL
            }
        }
        """;

    private const string FlightCraft = """
        ship = Live Mass
        version = periapsis-test
        type = VAB
        PART
        {
            part = pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = dense_2
        }
        PART
        {
            part = dense_2
            pos = 0,-2,0
            rot = 0,0,0,1
            link = pod_1
        }
        """;

    [Fact]
    public void The_vessel_does_not_jump_when_the_com_moves()
    {
        var catalogue = PartCatalogue.FromText(FlightParts);
        var densities = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(TestTemp.Root, "periapsis-livemass-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "live-mass.craft");
        File.WriteAllText(craftPath, FlightCraft);
        var session = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: 0, bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: true, elevationSampler: null, externalCraftPath: craftPath,
            externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: DragCubeSamplerTests.Fixture());
        session.Step(0.05);

        var index = DemoFreePlaySession.PrimaryVesselIndex;
        var world = session.World;
        var mu = 3.5316e12;

        // Inertial position of the first part, from the vessel position (= the CoM) and the part's offset from it.
        Vec3 PartPoint()
        {
            var v = world.Vessels[index];
            var parts = v.AssemblyParts!;
            double m = 0; var w = Vec3.Zero;
            foreach (var p in parts) { m += p.MassKg ?? 0; w += p.LocalPose.Position * (p.MassKg ?? 0); }
            var com = w / m;
            var offset = CraftAssembly.AssemblyToBodyPosition(parts[0].LocalPose.Position - com);
            return v.Vessel.RelativeState(mu).Position + session.EffectiveAttitude.Rotate(offset);
        }

        var before = PartPoint();
        var inv = world.Vessels[index].Inventory!;
        var tanks = new List<ResourceTank>(inv.Tanks);
        for (var i = 0; i < tanks.Count; i++)
            if (tanks[i].Definition.Name == "LiquidFuel") tanks[i] = tanks[i].WithAmount(0);
        world.ReplaceInventory(index, inv.WithTanks(tanks));

        Assert.True(session.RefreshLiveMass());
        var after = PartPoint();
        Assert.True((after - before).Magnitude < 1e-3, $"a part moved {(after - before).Magnitude} m across the refresh");
        Assert.False(session.RefreshLiveMass(force: true)); // idempotent
        Assert.Contains("com(asm)", session.DescribeMassProperties());
    }
}
