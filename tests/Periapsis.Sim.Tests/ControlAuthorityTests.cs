using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Reaction-wheel and RCS control authority (plan 021d), and the corpus-wide reader counts the
/// original implementation of that plan never checked.
/// </summary>
public sealed class ControlAuthorityTests
{
    private static FlightControls RollCommand(double rollRate) =>
        new(Throttle: 0, Attitude: Quat.Identity, RollRate: rollRate);

    private static AttitudeState AtRest => new(Quat.Identity, Vec3.Zero);

    // ---- reaction wheels -------------------------------------------------------------------

    [Fact]
    public void No_wheels_and_no_rcs_produces_exactly_zero_torque()
    {
        var result = FlightControls.ControlTorque(
            RollCommand(1.0),
            AtRest,
            momentOfInertia: 1000,
            reactionWheelTorque: default,
            rcsThrusters: null,
            rcsEnabled: false);

        Assert.Equal(0, result.Torque.Magnitude);
        Assert.Equal(0, result.RcsPropellantMassFlowKgPerSec);
        Assert.Null(result.RcsResourceName);
    }

    [Fact]
    public void Wheel_torque_is_capped_by_capacity_not_by_demand()
    {
        var wheels = new ReactionWheelData.TorquePerAxis(Pitch: 500, Yaw: 500, Roll: 500);

        // Demand for a heavy craft far exceeds 500 N·m, so the wheels saturate.
        var heavy = FlightControls.ControlTorque(
            RollCommand(1.0), AtRest, momentOfInertia: 1_000_000, wheels, null, false);

        Assert.Equal(500, heavy.Torque.Z, 6);
    }

    [Fact]
    public void Same_wheels_spin_a_heavier_craft_up_more_slowly()
    {
        // This is the property plan 021d exists to produce, and the one that
        // `controlGain: momentOfInertia` silently destroyed: with gain == I, angular acceleration
        // is I·error/I == error for every craft, so mass stops mattering entirely.
        var wheels = new ReactionWheelData.TorquePerAxis(200, 200, 200);
        const double lightI = 500;
        const double heavyI = 50_000;

        var light = FlightControls.ControlTorque(RollCommand(1.0), AtRest, lightI, wheels, null, false);
        var heavy = FlightControls.ControlTorque(RollCommand(1.0), AtRest, heavyI, wheels, null, false);

        // Angular acceleration is torque / I — the quantity the integrator actually applies.
        var lightAlpha = light.Torque.Z / lightI;
        var heavyAlpha = heavy.Torque.Z / heavyI;

        Assert.True(
            heavyAlpha < lightAlpha * 0.5,
            $"heavy craft should spin up far slower: {heavyAlpha} vs {lightAlpha} rad/s²");
    }

    [Fact]
    public void Torque_falls_to_zero_as_the_commanded_rate_is_reached()
    {
        var wheels = new ReactionWheelData.TorquePerAxis(1e9, 1e9, 1e9);
        var atCommandedRate = new AttitudeState(Quat.Identity, new Vec3(0, 0, 1.0));

        var result = FlightControls.ControlTorque(
            RollCommand(1.0), atCommandedRate, momentOfInertia: 1000, wheels, null, false);

        Assert.Equal(0, result.Torque.Magnitude, 9);
    }

    // ---- RCS -------------------------------------------------------------------------------

    private static IReadOnlyList<FlightControls.RcsThruster> FourBlocks(double thrustNewtons = 1000) =>
        new[]
        {
            new FlightControls.RcsThruster(new Vec3(1, 0, 0), thrustNewtons, 240, "MonoPropellant"),
            new FlightControls.RcsThruster(new Vec3(-1, 0, 0), thrustNewtons, 240, "MonoPropellant"),
            new FlightControls.RcsThruster(new Vec3(0, 1, 0), thrustNewtons, 240, "MonoPropellant"),
            new FlightControls.RcsThruster(new Vec3(0, -1, 0), thrustNewtons, 240, "MonoPropellant"),
        };

    [Fact]
    public void Rcs_disabled_contributes_no_torque_and_no_propellant()
    {
        var result = FlightControls.ControlTorque(
            RollCommand(1.0), AtRest, 5000, default, FourBlocks(), rcsEnabled: false);

        Assert.Equal(0, result.Torque.Magnitude);
        Assert.Equal(0, result.RcsPropellantMassFlowKgPerSec);
    }

    [Fact]
    public void Rcs_enabled_produces_bounded_torque_and_costs_propellant()
    {
        var result = FlightControls.ControlTorque(
            RollCommand(1.0), AtRest, 5000, default, FourBlocks(), rcsEnabled: true);

        Assert.True(result.Torque.Magnitude > 0, "enabled RCS with a rate error must produce torque");
        Assert.True(result.RcsPropellantMassFlowKgPerSec > 0, "firing RCS must cost propellant");
        Assert.Equal("MonoPropellant", result.RcsResourceName);

        // Roll capacity is Σ F·√(x²+y²) = 4 × 1000 N × 1 m.
        Assert.True(result.Torque.Z <= 4000 + 1e-9, $"torque {result.Torque.Z} exceeded capacity 4000");
    }

    [Fact]
    public void Wheels_are_used_before_rcs_so_small_corrections_are_free()
    {
        var wheels = new ReactionWheelData.TorquePerAxis(1e6, 1e6, 1e6);

        // Wheels alone cover the whole demand, so RCS should stay dry.
        var result = FlightControls.ControlTorque(
            RollCommand(0.01), AtRest, 1000, wheels, FourBlocks(), rcsEnabled: true);

        Assert.True(result.Torque.Magnitude > 0);
        Assert.Equal(0, result.RcsPropellantMassFlowKgPerSec);
    }

    // ---- stability assist -------------------------------------------------------------------

    [Fact]
    public void Without_stability_assist_an_uncommanded_axis_produces_no_torque()
    {
        // The defect this covers: wheels acted as permanently-engaged SAS, so releasing the
        // controls mid-flip spent full capacity opposing the rotation and no aerodynamic departure
        // could ever build.
        var wheels = new ReactionWheelData.TorquePerAxis(5000, 5000, 5000);
        var tumbling = new AttitudeState(Quat.Identity, new Vec3(0.5, 0, 0));
        var noInput = new FlightControls(Throttle: 0, Attitude: Quat.Identity);

        var free = FlightControls.ControlTorque(
            noInput, tumbling, momentOfInertia: 80_000, wheels, null, rcsEnabled: false,
            stabilityAssist: false);

        Assert.Equal(0, free.Torque.Magnitude);
    }

    [Fact]
    public void With_stability_assist_an_uncommanded_axis_is_damped()
    {
        var wheels = new ReactionWheelData.TorquePerAxis(5000, 5000, 5000);
        var tumbling = new AttitudeState(Quat.Identity, new Vec3(0.5, 0, 0));
        var noInput = new FlightControls(Throttle: 0, Attitude: Quat.Identity);

        var held = FlightControls.ControlTorque(
            noInput, tumbling, momentOfInertia: 80_000, wheels, null, rcsEnabled: false,
            stabilityAssist: true);

        Assert.True(held.Torque.X < 0, "SAS must oppose an uncommanded positive rate");
        Assert.Equal(5000, System.Math.Abs(held.Torque.X), 6);
    }

    [Fact]
    public void A_commanded_axis_still_produces_torque_without_stability_assist()
    {
        var wheels = new ReactionWheelData.TorquePerAxis(5000, 5000, 5000);

        var result = FlightControls.ControlTorque(
            RollCommand(1.0), AtRest, momentOfInertia: 80_000, wheels, null, rcsEnabled: false,
            stabilityAssist: false);

        Assert.True(result.Torque.Z > 0, "holding a control must work with SAS off");
    }

    [Fact]
    public void Stability_assist_off_leaves_other_axes_free_while_one_is_commanded()
    {
        // Rolling deliberately while pitching uncommanded: the pitch axis must stay free.
        var wheels = new ReactionWheelData.TorquePerAxis(5000, 5000, 5000);
        var pitching = new AttitudeState(Quat.Identity, new Vec3(0.5, 0, 0));

        var result = FlightControls.ControlTorque(
            RollCommand(1.0), pitching, momentOfInertia: 80_000, wheels, null, rcsEnabled: false,
            stabilityAssist: false);

        Assert.Equal(0, result.Torque.X);
        Assert.True(result.Torque.Z > 0);
    }

    [Fact]
    public void Moment_of_inertia_must_be_positive()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FlightControls.ControlTorque(RollCommand(1), AtRest, 0, default, null, false));
    }

    // ---- corpus reader counts --------------------------------------------------------------

    private static PartCatalogue? StockParts()
    {
        var dataDir = Periapsis.Data.Tests.KspCorpus.KspDataDirectory;
        if (dataDir == null)
            return null;
        var installRoot = System.IO.Path.GetDirectoryName(dataDir);
        var partsPath = System.IO.Path.Combine(installRoot!, "GameData", "Squad", "Parts");
        if (!System.IO.Directory.Exists(partsPath))
            return null;
        var (catalogue, _) = PartCatalogue.FromDirectory(partsPath);
        return catalogue;
    }

    private static int PartsCarryingModules(PartCatalogue catalogue)
    {
        var n = 0;
        foreach (var def in catalogue.Parts)
        {
            foreach (var node in def.SourceNode.Nodes)
            {
                if (string.Equals(node.Name, ReactionWheelData.ModuleNodeName, StringComparison.Ordinal))
                {
                    n++;
                    break;
                }
            }
        }
        return n;
    }

    [Fact]
    public void Reaction_wheel_reader_resolves_stock_parts()
    {
        var catalogue = StockParts();
        if (catalogue is null)
            return; // No reference install on this machine.

        var byName = ReactionWheelData.BuildByPartName(catalogue.Parts);
        var denominator = PartsCarryingModules(catalogue);

        Assert.True(
            byName.Count > 0,
            $"reaction-wheel reader resolved 0 of {denominator} parts carrying MODULE nodes "
            + $"({catalogue.Parts.Count} parts total)");

        foreach (var (name, torque) in byName)
            Assert.False(torque.IsZero, $"{name} matched ModuleReactionWheel but has no torque on any axis");
    }

    [Fact]
    public void Rcs_reader_resolves_stock_parts()
    {
        var catalogue = StockParts();
        if (catalogue is null)
            return;

        var byName = RcsData.BuildByPartName(catalogue.Parts);
        var denominator = PartsCarryingModules(catalogue);

        Assert.True(
            byName.Count > 0,
            $"RCS reader resolved 0 of {denominator} parts carrying MODULE nodes "
            + $"({catalogue.Parts.Count} parts total)");

        foreach (var (name, entry) in byName)
        {
            Assert.True(entry.ThrustNewtons > 0, $"{name} has non-positive RCS thrust");
            Assert.True(entry.VacuumIspSeconds > 0, $"{name} has non-positive RCS Isp");
            Assert.False(string.IsNullOrEmpty(entry.ResourceName));
        }
    }

    [Fact]
    public void Reaction_wheel_capacity_sums_per_vessel_not_per_catalogue()
    {
        var catalogue = StockParts();
        if (catalogue is null)
            return;

        var byName = ReactionWheelData.BuildByPartName(catalogue.Parts);
        if (byName.Count < 2)
            return;

        // One vessel built from a single wheel-bearing part must get that part's capacity —
        // not the sum over every part in the game, which is what `Build(catalogue.Parts)` returned.
        var first = byName.First();
        var one = ReactionWheelData.SumForParts(byName, new[] { first.Key });

        Assert.Equal(first.Value.Pitch, one.Pitch, 9);
        Assert.Equal(first.Value.Yaw, one.Yaw, 9);
        Assert.Equal(first.Value.Roll, one.Roll, 9);

        // And two of the same part get twice as much.
        var two = ReactionWheelData.SumForParts(byName, new[] { first.Key, first.Key });
        Assert.Equal(first.Value.Pitch * 2, two.Pitch, 9);
    }
}
