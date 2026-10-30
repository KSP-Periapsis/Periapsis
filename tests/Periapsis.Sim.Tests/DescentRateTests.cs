// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.IO;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Vessel;
using Xunit;
using Xunit.Abstractions;
using SimBodyCatalogue = Periapsis.Sim.Config.BodyCatalogue;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 054 Block 1: measure the terminal descent velocity of a pod + parachute at sea level.
/// The reference from the original game is 5.2 m/s for a Mk1 pod + Mk16 (parachuteSingle).
/// Before plan 054 the DRAG_CD curve clamped past its last key, giving ~20 m/s. With
/// extrapolation it was 6.52 m/s; plan 204's deployed-drag fit brings it to 5.08 m/s.
/// </summary>
[Trait("Tier", "Install")]
public class DescentRateTests
{
    private readonly ITestOutputHelper _out;
    public DescentRateTests(ITestOutputHelper o) => _out = o;

    private const string CraftText = """
        ship = descent test
        version = Periapsis 0.1
        type = VAB
        rot = 0,0,0,1
        PART
        {
        	part = mk1pod_v2_1
        	pos = 0,0,0
        	rot = 0,0,0,1
        	link = parachuteSingle_2
        	istg = -1
        	dstg = 0
        	sqor = -1
        }
        PART
        {
        	part = parachuteSingle_2
        	pos = 0,0.2,0
        	rot = 0,0,0,1
        	attN = node_stack_top,mk1pod_v2_1
        	istg = 0
        	dstg = 0
        	sqor = 0
        }
        """;

    private const double PinnedTerminal = 5.076;

    [InstallFact]
    public void Deployed_chute_descent_rate_is_close_to_reference()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }

        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var physicsConfig = PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg"));
        var dragCubes = VesselAeroSampler.ResolveByPartName(
            DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        var catalogue = InstallCache.PartCatalogueFrom(Path.Combine(gameData, "Squad", "Parts")).Catalogue;
        var bodies = InstallCache.BodiesFromInstall(dataDir);
        var bodiesText = StockBodyConfigGenerator.Generate(bodies, dataDir);
        var bodyCatalogue = Periapsis.Sim.Config.BodyCatalogueConfig.Parse(bodiesText);

        var assembly = CraftAssembly.Build(CraftDocument.Parse(CraftText), catalogue.ByName);

        // Find the parachute part instance id.
        string? chuteInstanceId = null;
        foreach (var part in assembly.Parts)
        {
            if (part.PartName.StartsWith("parachuteSingle", System.StringComparison.Ordinal))
            {
                chuteInstanceId = part.PartInstanceId;
                break;
            }
        }
        Assert.NotNull(chuteInstanceId);

        // Get the DEPLOYED drag cube for the chute.
        Assert.True(dragCubes.TryGetValue("parachuteSingle", out var chuteCubes));
        var deployedCube = DragCubeBlend.ScaleArea(chuteCubes!.ByLabel[DragCubeBlend.DeployedLabel], DragCubeBlend.DeployedDragScale(DragCubeBlend.SingleChutePartName));

        // Set up cube overrides so the chute flies DEPLOYED.
        var cubeOverrides = new Dictionary<string, DragCube>(StringComparer.Ordinal)
        {
            [chuteInstanceId!] = deployedCube,
        };
        var occlusion = new VesselDragOcclusion(
            new Dictionary<string, double[]>(),
            new Dictionary<string, string>(),
            DisabledLiftingSurfaces: null,
            CubeOverrides: cubeOverrides);

        // Body data for Kerbin (body id 2).
        var kerbinId = StockBodyConfigGenerator.GetBodyId("Kerbin");
        var kerbin = bodyCatalogue[kerbinId];
        var mu = kerbin.Mu;
        var bodyRadius = kerbin.EquatorialRadius!.Value;

        // Sea-level density (constant for this simplified descent model).
        const double rho = 1.225;

        // Vessel mass: sum of part masses.
        var totalMassKg = assembly.Parts.Sum(p => p.MassKg ?? 0);

        // Body-frame parts sampled with an identity orientation, exactly as flight does
        // (PoweredPhysics): the stack runs along body +Z, chute on top, so a vessel falling
        // chute-up meets the air along body -Z... i.e. the relative wind is +Z into the canopy.
        var bodyParts = assembly.Parts
            .Select(p => p with { LocalPose = CraftAssembly.AssemblyToBodyPose(p.LocalPose) })
            .ToList();
        var identity = Quat.Identity;
        var descentDir = new Vec3(0, 0, -1);

        const double dt = 0.02;
        const int maxSteps = 5000;
        var altitude = 2000.0;
        var velocity = 0.0; // downward speed, m/s (positive = descending)
        var prevVelocity = 0.0;
        var terminalSteps = 0;

        var ci = CultureInfo.InvariantCulture;
        _out.WriteLine(string.Format(ci, "descent: mass={0:F1} kg, rho={1} kg/m3, dt={2}", totalMassKg, rho, dt));
        _out.WriteLine("step   alt      vel        dragForce");

        for (var step = 0; step < maxSteps; step++)
        {
            var r = bodyRadius + altitude;

            // Gravity (downward).
            var g = mu / (r * r);

            // Drag: use VesselAeroSampler with the deployed chute override.
            var speed = System.Math.Max(velocity, 0.001);
            var mach = speed / 340.0;

            var sample = VesselAeroSampler.Sample(
                identity,
                descentDir * speed,
                mach,
                rho,
                bodyParts,
                dragCubes,
                physicsConfig,
                dragOcclusion: occlusion);

            var dragForceMag = sample.DragForce.Magnitude;

            if ((step + 1) % 50 == 0 || step < 10)
            {
                _out.WriteLine(string.Format(ci, "{0,-7}{1,-9:F1}{2,-11:F3}{3:F1}",
                    step, altitude, velocity, dragForceMag));
            }

            // Net acceleration: gravity down, drag up.
            var dragAccel = dragForceMag / totalMassKg;
            var netAccel = g - dragAccel;

            // Step the velocity and altitude.
            prevVelocity = velocity;
            velocity += netAccel * dt;
            if (velocity < 0) velocity = 0;
            altitude -= velocity * dt;

            // Terminal: |acceleration| < 0.01 m/s² for 50 consecutive steps.
            if (System.Math.Abs(velocity - prevVelocity) < 0.01 * dt)
                terminalSteps++;
            else
                terminalSteps = 0;

            if (terminalSteps >= 50 || altitude <= 0)
                break;
        }

        _out.WriteLine("");
        _out.WriteLine(string.Format(ci, "terminal velocity: {0:F3} m/s", velocity));
        _out.WriteLine("reference:         5.2 m/s (original game)");
        _out.WriteLine(string.Format(ci, "gap:               {0:F1}%", (velocity / 5.2 - 1.0) * 100.0));

        Assert.True(terminalSteps >= 50, "the descent must converge before the ground");

        // The descent must run along the stack axis: chute above the pod on body +Z, falling along -Z.
        var chuteZ = bodyParts.First(p => p.PartInstanceId == chuteInstanceId).LocalPose.Position.Z;
        var podZ = bodyParts.First(p => p.PartInstanceId != chuteInstanceId).LocalPose.Position.Z;
        Assert.True(chuteZ > podZ, "chute must sit above the pod along body +Z");

        // Record drag per flow axis at the terminal speed. Known anomaly (known-bugs.md, plan 054):
        // sideways flow gives ~1.35x the axial drag, backwards for a canopy — a face-axis mapping
        // candidate (docs/09 Q5a). Logged, not asserted, until that is resolved.
        double DragAt(Vec3 dir) => VesselAeroSampler.Sample(identity, dir * velocity, velocity / 340.0, rho,
            bodyParts, dragCubes, physicsConfig, dragOcclusion: occlusion).DragForce.Magnitude;
        _out.WriteLine(string.Format(ci, "drag at terminal: axial Z {0:F1} N, side X {1:F1} N, side Y {2:F1} N",
            DragAt(descentDir), DragAt(new Vec3(1, 0, 0)), DragAt(new Vec3(0, 1, 0))));

        // Pin the measured value: 5.08 m/s with the plan 204 deployed-drag fit (1.65 on parachuteSingle), against
        // the 5.2 m/s reference. 6.52 m/s before that fit (plan 054); ~20 m/s before plan 054 (DRAG_CD clamp).
        Assert.InRange(velocity, PinnedTerminal * 0.99, PinnedTerminal * 1.01);
    }
}
