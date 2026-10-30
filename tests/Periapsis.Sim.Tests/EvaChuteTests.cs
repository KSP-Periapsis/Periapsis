// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 196: the parachute a person outside carries. Everything runs on the install's own data: the <c>ModuleEvaChute</c> keys,
/// the stock chute cube set the open canopy flies, <c>Physics.cfg</c>, and the home body's atmosphere.
/// </summary>
[Trait("Tier", "Install")]
public class EvaChuteTests
{
    private readonly ITestOutputHelper _out;
    public EvaChuteTests(ITestOutputHelper o) => _out = o;

    private const string PodCraft = """
        ship = eva chute pod
        version = Periapsis 0.1
        type = VAB
        rot = 0,0,0,1
        PART
        {
        	part = mk1pod_v2_1
        	pos = 0,0,0
        	rot = 0,0,0,1
        	istg = -1
        	dstg = 0
        	sqor = -1
        }
        """;

    private static readonly int BodyId = StockBodyConfigGenerator.GetBodyId("Kerbin");

    private sealed class Rig : IDisposable
    {
        public DemoFreePlaySession Session = null!;
        public double Radius;
        public string Name = "";
        public string Dir = "";
        public void Dispose() { if (Directory.Exists(Dir)) Directory.Delete(Dir, recursive: true); }
    }

    /// <summary>A session on the home body with the pod's person put outside <paramref name="altitude"/> above the surface, still relative to the air.</summary>
    private static Rig? Outside(string? root, double altitude)
    {
        if (root == null)
            return null;
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var bodiesText = InstallCache.StockBodiesText(dataDir);
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var rig = new Rig { Dir = Path.Combine(Path.GetTempPath(), "periapsis-evachute-" + Guid.NewGuid().ToString("N")) };
        Directory.CreateDirectory(rig.Dir);
        var craftPath = Path.Combine(rig.Dir, "pod.craft");
        File.WriteAllText(craftPath, PodCraft);
        var s = DemoFreePlaySession.Create(
            bodyId: BodyId,
            bodiesConfigText: bodiesText,
            spawnOnPad: false,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
            dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        rig.Session = s;
        rig.Radius = s.World.Bodies.First(b => b.Id == BodyId).EquatorialRadius!.Value;
        var position = new Vec3(rig.Radius + altitude, 0, 0);
        var body = s.World.Bodies.First(b => b.Id == BodyId);
        s.SetPrimaryPhysics(new PhysicsState(BodyId, position, BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod),
            s.UniversalTime, s.PrimaryInventory?.TotalMassKg ?? 800));
        rig.Name = s.PrimaryCrew.Values.Single().Single();
        s.EvaStartsOnLadder = false; /* plan 428: these tests measure the plain hatch exit, not a hold on the ladder */
        Assert.Null(s.GoEva(rig.Name));
        Assert.Equal(VesselKind.Eva, s.PrimaryKind);
        return rig;
    }

    private static double Radar(DemoFreePlaySession s)
    {
        s.TryGetPrimaryAltitudes(out var radar, out _);
        return radar;
    }

    private static double Vertical(DemoFreePlaySession s)
    {
        s.TryPrimaryPhys(out var p, out var body);
        return Vec3.Dot(p.Velocity - BodyFixedFrame.SurfaceVelocity(p.Position, body.RotationPeriod), p.Position.Normalized);
    }

    [InstallFact]
    public void Terminal_speed_under_the_full_canopy_matches_the_cube_balance()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var physics = PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg"));
        var set = DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg"));
        var cubes = VesselAeroSampler.ResolveByPartName(set)[EvaChuteSpec.CanopyCubePartName];
        var cube = cubes.ByLabel[DragCubeBlend.DeployedLabel];

        const double rho = 1.2, mu = 3.5316e12, radius = 600_000.0;
        var g = mu / (radius * radius);
        var mass = EvaMotion.MassKg(EvaMotion.PropellantCapacityUnits);
        var down = new Vec3(0, -1, 0);

        // Expected, from the cube alone: sample the shipped cube and balance weight against canopy plus point drag. Bisection on
        // the sampler (monotone in speed), not the integration under test.
        double Balance(double v) => EvaCanopy.Force(cube, down * v, Vec3.UnitY, rho, 0, physics).Magnitude
                                    + 0.5 * rho * v * v * EvaMotion.DragAreaSquareMetres - mass * g;
        double lo = 0.01, hi = 200;
        for (var i = 0; i < 80; i++)
        {
            var mid = 0.5 * (lo + hi);
            if (Balance(mid) < 0) lo = mid; else hi = mid;
        }
        var expected = 0.5 * (lo + hi);
        var canopyDragArea = 2 * EvaCanopy.Force(cube, down * expected, Vec3.UnitY, rho, 0, physics).Magnitude / (rho * expected * expected);
        // The closed form with the effective drag area read off the cube at that speed.
        var closedForm = System.Math.Sqrt(2 * mass * g / (rho * (canopyDragArea + EvaMotion.DragAreaSquareMetres)));
        _out.WriteLine($"cube '{DragCubeBlend.DeployedLabel}' of {EvaChuteSpec.CanopyCubePartName}: effective canopy CdA {canopyDragArea:F2} m^2; expected terminal {expected:F3} m/s (closed form {closedForm:F3}); {mass} kg, g {g:F3}");
        Assert.True(System.Math.Abs(expected - closedForm) < 1e-6);

        // The integration: a person falling from rest relative to the air in a uniform field, up axis along +X (away from the centre).
        var position = new Vec3(radius, 0, 0);
        var velocity = Vec3.Zero;
        var attitude = EvaMotion.AlignUp(Quat.Identity, Vec3.UnitX);
        var up = attitude.Rotate(Vec3.UnitY);
        Func<Vec3, Vec3> canopy = v => EvaCanopy.Force(cube, v, up, rho, 0, physics);
        for (var i = 0; i < 2400; i++) // 120 s
        {
            var f = EvaMotion.StepFree(position, velocity, attitude, EvaMotion.PropellantCapacityUnits, mu, EvaInput.None, 0.05,
                rho, Vec3.Zero, canopy);
            position = f.Position; velocity = f.Velocity; attitude = f.Attitude;
        }
        var speed = -Vec3.Dot(velocity, Vec3.UnitX);
        _out.WriteLine($"after 120 s: {speed:F3} m/s down");
        Assert.InRange(speed, expected * 0.98, expected * 1.02);
    }

    [InstallFact]
    public void Stowed_adds_nothing_the_open_canopy_does()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var physics = PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg"));
        var set = DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg"));
        var cubes = VesselAeroSampler.ResolveByPartName(set)[EvaChuteSpec.CanopyCubePartName];
        var v = new Vec3(0, -10, 0);
        double Drag(ParachuteState s) => DragCubeBlend.ForParachuteState(s, cubes) is { } c && s.IsOpen
            ? EvaCanopy.Force(c, v, Vec3.UnitY, 1.2, 0, physics).Magnitude : 0.0;
        var semi = Drag(new ParachuteState(ParachutePhase.SemiDeployed, 1));
        var full = Drag(new ParachuteState(ParachutePhase.Deployed, 1));
        var half = Drag(new ParachuteState(ParachutePhase.Deploying, 0.5));
        _out.WriteLine($"10 m/s at 1.2 kg/m^3: semi {semi:F1} N, half-way {half:F1} N, full {full:F1} N");
        Assert.Equal(0.0, Drag(new ParachuteState()));
        Assert.Equal(0.0, Drag(new ParachuteState(ParachutePhase.Armed)));
        Assert.Equal(0.0, Drag(new ParachuteState(ParachutePhase.Cut)));
        Assert.True(semi > 0 && half > semi && full > half);
        // Force opposes the relative velocity.
        var f = EvaCanopy.Force(DragCubeBlend.ForParachuteState(new ParachuteState(ParachutePhase.Deployed, 1), cubes)!, new Vec3(3, 4, 0), Vec3.UnitY, 1.2, 0, physics);
        Assert.True(Vec3.Dot(f, new Vec3(3, 4, 0)) < 0 && System.Math.Abs(Vec3.Cross(f, new Vec3(3, 4, 0)).Magnitude) < 1e-6 * f.Magnitude * 5);
    }

    [InstallFact]
    public void Deploy_is_refused_in_vacuum_and_in_thin_air_and_the_data_is_the_installs()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        using var vacuum = Outside(root, 200_000)!;
        var spec = vacuum.Session.EvaChuteSpec!.Value;
        Assert.Equal(0.04, spec.MinAirPressureToOpen, 9);
        var refusedVacuum = vacuum.Session.DeployEvaChute();
        _out.WriteLine("200 km: " + refusedVacuum);
        Assert.NotNull(refusedVacuum);
        Assert.Equal(ParachutePhase.Stowed, vacuum.Session.EvaChuteState!.Value.Phase);

        // Find the pressure below the threshold: 40 km on the home body.
        using var thin = Outside(root, 40_000)!;
        var refusedThin = thin.Session.DeployEvaChute();
        _out.WriteLine("40 km: " + refusedThin + " | " + thin.Session.DescribeEvaChute());
        Assert.NotNull(refusedThin);
        Assert.Contains("thin", refusedThin);

        using var low = Outside(root, 3_000)!;
        _out.WriteLine("3 km: " + low.Session.DescribeEvaChute());
        Assert.Null(low.Session.DeployEvaChute());
        Assert.Equal(ParachutePhase.Armed, low.Session.EvaChuteState!.Value.Phase);
        Assert.NotNull(low.Session.DeployEvaChute()); // already armed
    }

    [InstallFact]
    public void Descent_semi_then_full_below_the_deploy_altitude_cut_on_landing_and_survived_from_a_save()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        using var rig = Outside(root, 1_500)!;
        var s = rig.Session;
        var spec = s.EvaChuteSpec!.Value;
        Assert.Null(s.DeployEvaChute());

        var phases = new List<ParachutePhase>();
        double? fullAtRadar = null, semiAtRadar = null;
        var savedMid = false;
        var lastAirVertical = 0.0;
        const double dt = 0.05;
        for (var i = 0; i < 20_000 && !s.EvaOnGround && !s.IsCrashed; i++)
        {
            s.Step(dt);
            var phase = s.EvaChuteState!.Value.Phase;
            if (phases.Count == 0 || phases[^1] != phase)
            {
                phases.Add(phase);
                _out.WriteLine($"t+{i * dt:F2} s radar {Radar(s):F1} m vertical {Vertical(s):F2} m/s: {phase}");
                if (phase == ParachutePhase.SemiDeploying) semiAtRadar = Radar(s);
                if (phase == ParachutePhase.Deploying) fullAtRadar = Radar(s);
            }
            if (!savedMid && phase == ParachutePhase.Deploying && s.EvaChuteState!.Value.DeployFraction > 0.2)
            {
                savedMid = true;
                var live = s.EvaChuteState!.Value;
                var loaded = Periapsis.Sim.World.World.FromFlightSave(s.World.ToFlightSaveText(), s.World.Bodies);
                var eva = loaded.Vessels.Single(v => v.Kind == VesselKind.Eva);
                var id = eva.AssemblyParts![0].PartInstanceId;
                var reloaded = eva.ParachuteStates![id];
                _out.WriteLine($"saved mid-opening: {live} -> loaded {reloaded}");
                Assert.Equal(ParachutePhase.Deploying, reloaded.Phase);
                Assert.True(System.Math.Abs(reloaded.DeployFraction - live.DeployFraction) < 1e-6);
            }
            if (!s.EvaOnGround)
                lastAirVertical = Vertical(s);
        }
        _out.WriteLine($"landed {s.EvaOnGround}, crashed {s.IsCrashed}, last airborne vertical speed {lastAirVertical:F2} m/s");

        Assert.True(savedMid);
        Assert.False(s.IsCrashed);
        Assert.True(s.EvaOnGround);
        Assert.True(-lastAirVertical < EvaMotion.CrashSpeedMetresPerSecond);
        // Armed -> semi -> full, in that order, no skipping.
        Assert.Equal(new[] { ParachutePhase.SemiDeploying, ParachutePhase.SemiDeployed, ParachutePhase.Deploying, ParachutePhase.Deployed }, phases);
        // The craft is put 1,500 m up; since plan 362 the person steps out of the pod's hatch (a metre above its centre when the pod stands on its tail) instead of beside its sphere.
        Assert.InRange(semiAtRadar!.Value, 1_400, 1_505);
        // Full opening starts at the deploy altitude (one step of fall of tolerance).
        Assert.InRange(fullAtRadar!.Value, spec.DeployAltitude - 25, spec.DeployAltitude + 1e-6);

        // On the ground and nearly still: cut on the next steps.
        for (var i = 0; i < 10; i++)
            s.Step(dt);
        Assert.Equal(ParachutePhase.Cut, s.EvaChuteState!.Value.Phase);
        Assert.NotNull(s.DeployEvaChute()); // on the ground: refused
    }

    [InstallFact]
    public void Cut_by_hand_stops_the_canopy_and_the_toggle_reopens_it()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        using var rig = Outside(root, 3_000)!;
        var s = rig.Session;
        Assert.Null(s.ToggleEvaChute());
        for (var i = 0; i < 60; i++)
            s.Step(0.05);
        Assert.Equal(ParachutePhase.SemiDeployed, s.EvaChuteState!.Value.Phase);
        var withCanopy = Vertical(s);
        Assert.Null(s.ToggleEvaChute()); // open -> cut
        Assert.Equal(ParachutePhase.Cut, s.EvaChuteState!.Value.Phase);
        for (var i = 0; i < 100; i++)
            s.Step(0.05);
        _out.WriteLine($"with the canopy {withCanopy:F2} m/s, 5 s after the cut {Vertical(s):F2} m/s");
        Assert.True(Vertical(s) < withCanopy - 5); // falling away again
        Assert.Null(s.ToggleEvaChute()); // cut -> repacked and opened again
        Assert.Equal(ParachutePhase.Armed, s.EvaChuteState!.Value.Phase);
    }
}
