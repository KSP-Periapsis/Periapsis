// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Geometry;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Curves;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Block 4's actual acceptance test (docs/plans/020-vessel-attitude-dynamics-task.md, "Wire into the
/// step loop"): a craft with a large drag-bearing part far AHEAD of its centre of mass should
/// genuinely destabilize under real aerodynamic torque (angular velocity grows, orientation departs
/// from its initial heading), while the same part placed far BEHIND the centre of mass should
/// weathervane back toward zero angle-of-attack (angular velocity stays bounded) — an emergent
/// result of <see cref="PoweredPhysics.StepWithAttitude"/>'s torque balance each step, not a
/// scripted "you flipped" trigger. A third fixture with the drag-bearing area split evenly fore and
/// aft (net zero torque) must stay at whatever attitude it started at, confirming the aero torque
/// isn't just generic per-step noise.
/// </summary>
/// <remarks>
/// Fixtures follow this project's own convention (<c>DragCubeSamplerTests</c>,
/// <c>VesselAeroSamplerTests</c>): hand-built, documented numbers, not stock parts — but the
/// atmosphere is the <b>real</b> published Kerbin data (docs/16-atmosphere-data.md), copied from
/// <c>StockAtmosphereTests</c>' own fixture, per the task doc's instruction to reuse 019's real
/// atmosphere pattern. No thruster is used (pure coast): the acceptance criterion is about
/// attitude divergence under aerodynamic torque during atmospheric flight, not the translational
/// ascent profile, and <c>StepWithAttitude</c>'s thruster path is already covered by
/// <c>PoweredPhysicsTests</c>-style wiring elsewhere.
/// </remarks>
public class AttitudeDynamicsIntegrationTests
{
    private readonly ITestOutputHelper _output;

    public AttitudeDynamicsIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    // --- Real Kerbin atmosphere (docs/16 §3.2/§4.1), copied from StockAtmosphereTests' fixture ---

    private const double HomeBodyRadius = 600_000.0;
    private const double HomeMu = 3.5316e12; // Real Kerbin mu (matches HeadlessAtmosphereTests' fixture).

    private static IReadOnlyList<Keyframe> HomeTemperatureCurve() => new[]
    {
        Keyframe.Explicit(0f, 288.15f, 0f, -0.008125f),
        Keyframe.Explicit(8815.22f, 216.65f, -0.008096968f, 0f),
        Keyframe.Explicit(16050.39f, 216.65f, 0f, 0.001242164f),
        Keyframe.Explicit(25729.23f, 228.65f, 0.001237475f, 0.003464929f),
        Keyframe.Explicit(37879.44f, 270.65f, 0.00344855f, 0f),
        Keyframe.Explicit(41129.24f, 270.65f, 0f, -0.003444189f),
        Keyframe.Explicit(57440.13f, 214.65f, -0.003422425f, -0.002444589f),
        Keyframe.Explicit(68797.88f, 186.946f, -0.002433851f, 0f),
        Keyframe.Explicit(70000f, 186.946f, 0f, 0f),
    };

    private static AtmosphereSource Kerbin() => AtmosphereSource.FromStock(StockAtmosphere.Create(
        "Kerbin",
        seaLevelPressureKPa: 101.325,
        meanMolarMass: 0.0289644,
        adiabaticIndex: 1.4,
        temperatureCurve: HomeTemperatureCurve(),
        atmosphereDepthMetres: 70_000,
        bodyRadius: HomeBodyRadius));

    private static PhysicsConfig Physics() => DragCubeSamplerTests.Fixture();

    /// <summary>A drag cube whose only nonzero faces are the X pair — see <c>VesselAeroSamplerTests</c>'
    /// identical fixture; a large synthetic area so the effect is observable in a short sim.</summary>
    private static DragCube XOnlyCube(double scale) => new(
        "Default",
        new[]
        {
            new DragCubeFace(scale, 0.8, 0.5), // +X
            new DragCubeFace(scale, 0.8, 0.5), // -X
            new DragCubeFace(0, 0, 0),         // +Y
            new DragCubeFace(0, 0, 0),         // -Y
            new DragCubeFace(0, 0, 0),         // +Z
            new DragCubeFace(0, 0, 0),         // -Z
        },
        new Vec3d(0, 0, 0),
        new Vec3d(1, 1, 1));

    private const double CoreMass = 1000.0;
    private const double FinMass = 50.0;
    private const double FinOffset = 5.0;
    private const double FinAreaScale = 0.3;

    /// <summary>
    /// Two-part craft (core + one large flat-plate fin), rebased to its own centre of mass, with
    /// the fin at raw <c>z = +finRawZ</c> (fore for a positive value, aft for negative) — the same
    /// "one drag-bearing part far from CoM on one side only" shape the plan's Verification section
    /// asks for. The core carries no drag-cube entry (contributes nothing); only the fin does.
    /// </summary>
    private static (IReadOnlyList<CraftAssemblyPart> Parts, double MomentOfInertia,
            IReadOnlyDictionary<string, PartDragCubes> DragCubes)
        OneSidedCraft(double finRawZ)
    {
        var coreRaw = new CraftAssemblyPart("core_1", "core", new Pose(Vec3.Zero, Quat.Identity), CoreMass);
        var finRaw = new CraftAssemblyPart(
            "fin_1", "fin", new Pose(new Vec3(0, 0, finRawZ), Quat.Identity), FinMass);
        var raw = new[] { coreRaw, finRaw };

        var com = new Vec3(0, 0, finRawZ * FinMass / (CoreMass + FinMass));
        var rebased = CraftAssembly.RebaseToCentreOfMass(raw, com);
        var momentOfInertia = MomentOfInertia.Compute(raw, com);

        var dragCubes = new Dictionary<string, PartDragCubes>
        {
            ["fin"] = new PartDragCubes("Test/fin", new[] { XOnlyCube(FinAreaScale) }),
        };

        return (rebased, momentOfInertia, dragCubes);
    }

    /// <summary>
    /// Symmetric craft: two equal fins, one fore one aft, canceling net torque exactly (mirrors
    /// <c>VesselAeroSamplerTests.Symmetric_fore_aft_drag_nets_to_near_zero_torque</c>'s fixture).
    /// </summary>
    private static (IReadOnlyList<CraftAssemblyPart> Parts, double MomentOfInertia,
            IReadOnlyDictionary<string, PartDragCubes> DragCubes)
        SymmetricCraft()
    {
        var core = new CraftAssemblyPart("core_1", "core", new Pose(Vec3.Zero, Quat.Identity), CoreMass);
        var fore = new CraftAssemblyPart(
            "fore_1", "fore", new Pose(new Vec3(0, 0, FinOffset), Quat.Identity), FinMass);
        var aft = new CraftAssemblyPart(
            "aft_1", "aft", new Pose(new Vec3(0, 0, -FinOffset), Quat.Identity), FinMass);
        var raw = new[] { core, fore, aft };

        // CoM at origin by construction (equal masses, equal and opposite offsets): no rebase needed.
        var momentOfInertia = MomentOfInertia.Compute(raw, Vec3.Zero);

        var dragCubes = new Dictionary<string, PartDragCubes>
        {
            ["fore"] = new PartDragCubes("Test/fore", new[] { XOnlyCube(FinAreaScale) }),
            ["aft"] = new PartDragCubes("Test/aft", new[] { XOnlyCube(FinAreaScale) }),
        };

        return (raw, momentOfInertia, dragCubes);
    }

    /// <summary>
    /// Flies one craft, uncontrolled (zero control torque — isolates the aerodynamic effect), through
    /// a 5 km-altitude Kerbin coast with a deliberate small initial angle of attack (nose along pure
    /// prograde-Y while velocity carries a modest crossflow component too — analogous to a wind gust
    /// or gravity-turn wobble a real ascent would have). Returns the final <see cref="AttitudeState"/>,
    /// the initial nose direction (for measuring how far it departed), and the <b>peak</b>
    /// <c>|AngularVelocity|</c> seen over the whole flight.
    /// </summary>
    /// <remarks>
    /// Peak (not final) angular velocity is the metric that actually discriminates: both fixtures'
    /// torque is strong enough, combined with this method's simple forward-Euler-per-substep
    /// integration (<see cref="AttitudeState.Integrate"/> is not itself RK4-staged, matching
    /// <see cref="FlightControls.Integrate"/>'s existing precedent), to overshoot and ring down via
    /// <c>angularDragMultiplier</c> damping before the 20 s budget ends — so <i>final</i> omega for
    /// both fixtures can land near zero even though their peak excursions (and, more robustly, their
    /// final <i>heading</i>) differ by roughly two orders of magnitude. This is a known limitation of
    /// a simple non-symplectic integrator applied to a stiff restoring torque, not a sign the
    /// destabilizing/stabilizing distinction is wrong — the heading-departure and peak-omega
    /// assertions below are chosen specifically to be robust to it.
    /// </remarks>
    private (AttitudeState Final, Vec3 InitialForward, double PeakOmega) FlyCoast(
        IReadOnlyList<CraftAssemblyPart> bodyFrameParts,
        double momentOfInertia,
        IReadOnlyDictionary<string, PartDragCubes> dragCubes,
        double deltaTime,
        int steps)
    {
        var physics = Physics();
        var atmosphere = Kerbin();

        var state = new PhysicsState(
            DominantBodyId: 1,
            Position: new Vec3(HomeBodyRadius + 5000, 0, 0),
            Velocity: new Vec3(0, 700, 50), // small crossflow baked in relative to the nose below
            UniversalTime: 0,
            Mass: CoreMass + (dragCubes.Count == 1 ? FinMass : 2 * FinMass));

        var inventory = new ResourceInventory(state.Mass);

        var orientation = FlightControls.LookRotation(new Vec3(0, 700, 0), new Vec3(1, 0, 0));
        var attitude = new AttitudeState(orientation, Vec3.Zero);
        var initialForward = orientation.Rotate(Vec3.UnitZ);
        var peakOmega = 0.0;

        for (var i = 0; i < steps; i++)
        {
            (state, inventory, _, attitude, _, _, _) = PoweredPhysics.StepWithAttitude(
                state, inventory, HomeMu, deltaTime, attitude, bodyFrameParts, dragCubes, physics,
                momentOfInertia, controlTorque: Vec3.Zero, thruster: null, firing: false,
                atmosphere: atmosphere);
            peakOmega = System.Math.Max(peakOmega, attitude.AngularVelocity.Magnitude);
        }

        return (attitude, initialForward, peakOmega);
    }

    [Fact]
    public void Fore_heavy_drag_destabilizes_while_aft_heavy_drag_stays_bounded()
    {
        const double dt = 0.05;
        const int steps = 400; // 20 s

        var (destabParts, destabI, destabCubes) = OneSidedCraft(finRawZ: +FinOffset); // fore = destabilizing
        var (stableParts, stableI, stableCubes) = OneSidedCraft(finRawZ: -FinOffset); // aft = stabilizing

        var (destabFinal, destabForward0, destabPeakOmega) = FlyCoast(destabParts, destabI, destabCubes, dt, steps);
        var (stableFinal, stableForward0, stablePeakOmega) = FlyCoast(stableParts, stableI, stableCubes, dt, steps);

        var destabFinalOmega = destabFinal.AngularVelocity.Magnitude;
        var stableFinalOmega = stableFinal.AngularVelocity.Magnitude;

        var destabForward1 = destabFinal.Orientation.Rotate(Vec3.UnitZ);
        var stableForward1 = stableFinal.Orientation.Rotate(Vec3.UnitZ);
        var destabDepartureDeg =
            System.Math.Acos(System.Math.Clamp(Vec3.Dot(destabForward0, destabForward1), -1.0, 1.0))
            * 180.0 / System.Math.PI;
        var stableDepartureDeg =
            System.Math.Acos(System.Math.Clamp(Vec3.Dot(stableForward0, stableForward1), -1.0, 1.0))
            * 180.0 / System.Math.PI;

        _output.WriteLine(
            $"destabilizing (fore fin): peak|omega|={destabPeakOmega:G6} rad/s, " +
            $"final|omega|={destabFinalOmega:G6} rad/s, heading departure={destabDepartureDeg:F2} deg, " +
            $"I={destabI:F1} kg*m^2");
        _output.WriteLine(
            $"stabilizing (aft fin):    peak|omega|={stablePeakOmega:G6} rad/s, " +
            $"final|omega|={stableFinalOmega:G6} rad/s, heading departure={stableDepartureDeg:F2} deg, " +
            $"I={stableI:F1} kg*m^2");

        // Stable craft's angular velocity stays bounded (never spikes far above its early transient)
        // and its heading recovers close to prograde.
        Assert.True(
            stablePeakOmega < 2.0,
            $"expected the aft-fin (stabilizing) craft's angular velocity to stay bounded, peaked at {stablePeakOmega} rad/s");
        Assert.True(
            stableDepartureDeg < 30.0,
            $"expected the aft-fin craft's heading to recover near prograde, departed {stableDepartureDeg} deg");

        // Destabilizing craft's angular velocity grows far larger and its heading visibly (and durably) departs.
        Assert.True(
            destabPeakOmega > 5.0,
            $"expected the fore-fin (destabilizing) craft's angular velocity to grow large, peaked at {destabPeakOmega} rad/s");
        Assert.True(
            destabDepartureDeg > 90.0,
            $"expected the fore-fin craft's heading to visibly (and durably) depart from prograde, only {destabDepartureDeg} deg");

        // The two must actually discriminate — this is the plan's central claim, not a coincidence.
        Assert.True(
            destabPeakOmega > stablePeakOmega * 5.0,
            $"expected a clear separation between the two craft's peak angular velocities " +
            $"(destabilizing={destabPeakOmega}, stabilizing={stablePeakOmega})");
    }

    [Fact]
    public void Symmetric_drag_distribution_leaves_attitude_undisturbed()
    {
        const double dt = 0.05;
        const int steps = 400;

        var (parts, momentOfInertia, dragCubes) = SymmetricCraft();
        var (final, forward0, _) = FlyCoast(parts, momentOfInertia, dragCubes, dt, steps);

        var omega = final.AngularVelocity.Magnitude;
        var forward1 = final.Orientation.Rotate(Vec3.UnitZ);
        var departureDeg =
            System.Math.Acos(System.Math.Clamp(Vec3.Dot(forward0, forward1), -1.0, 1.0)) * 180.0 / System.Math.PI;

        _output.WriteLine(
            $"symmetric craft: |omega|_final={omega:G6} rad/s, heading departure={departureDeg:F4} deg");

        Assert.Equal(0, omega, precision: 9);
        Assert.Equal(0, departureDeg, precision: 6);
    }
}
