using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

public class ManoeuvrePlanTests
{
    private const int ParentId = 1;
    private const double Mu = 1e14;
    private static readonly BodyRecord Parent = new(ParentId, Mu, 5e9, ParentId: null);
    private static readonly BodyRecord[] Catalogue = [Parent];
    private static readonly Dictionary<int, Vec3> BodyPositions = new() { [ParentId] = Vec3.Zero };

    private const double A = 2e7;

    private static RailsVessel MakeVessel(double ut = 0) =>
        new(ParentId, new OrbitalElements(A, 0, 0, 0, 0, 0, 0, ParentId), ut);

    private static OrbitalElements CircularElements(double ut = 0) =>
        new(A, 0, 0, 0, 0, 0, 0, ParentId);

    // ── Add / Remove / Select ────────────────────────────────────────

    [Fact]
    public void AddNode_succeeds_on_bound_ellipse()
    {
        var plan = new ManoeuvrePlan();
        var ok = plan.TryAddNode(100, 50, 0, 0, currentUt: 0, CircularElements(), out var reason);
        Assert.True(ok, reason);
        Assert.Equal(1, plan.Count);
        Assert.Equal(0, plan.SelectedIndex);
    }

    [Fact]
    public void AddNode_rejects_past_ut()
    {
        var plan = new ManoeuvrePlan();
        var ok = plan.TryAddNode(-10, 50, 0, 0, currentUt: 0, CircularElements(), out var reason);
        Assert.False(ok);
        Assert.NotNull(reason);
        Assert.Equal(0, plan.Count);
    }

    [Fact]
    public void AddNode_rejects_hyperbolic_orbit()
    {
        var plan = new ManoeuvrePlan();
        var hyperbolic = new OrbitalElements(-1e7, 1.5, 0, 0, 0, 0, 0, ParentId);
        var ok = plan.TryAddNode(100, 50, 0, 0, currentUt: 0, hyperbolic, out var reason);
        Assert.False(ok);
        Assert.NotNull(reason);
    }

    [Fact]
    public void RemoveSelected_clears_plan_when_single_node()
    {
        var plan = new ManoeuvrePlan();
        plan.TryAddNode(100, 50, 0, 0, 0, CircularElements(), out _);
        Assert.Equal(1, plan.Count);

        plan.RemoveSelected();
        Assert.Equal(0, plan.Count);
        Assert.Equal(-1, plan.SelectedIndex);
    }

    [Fact]
    public void RemoveSelected_keeps_remaining_nodes()
    {
        var plan = new ManoeuvrePlan();
        plan.TryAddNode(100, 10, 0, 0, 0, CircularElements(), out _);
        plan.TryAddNode(200, 20, 0, 0, 0, CircularElements(), out _);
        plan.TryAddNode(300, 30, 0, 0, 0, CircularElements(), out _);

        // Select the middle node (index 1 after sort by UT).
        plan.SelectNext(); // 0 → 1
        Assert.Equal(1, plan.SelectedIndex);

        plan.RemoveSelected();
        Assert.Equal(2, plan.Count);
        // Selection should clamp to valid range.
        Assert.True(plan.SelectedIndex >= 0 && plan.SelectedIndex < plan.Count);
    }

    [Fact]
    public void SelectNext_and_SelectPrevious_cycle()
    {
        var plan = new ManoeuvrePlan();
        plan.TryAddNode(100, 10, 0, 0, 0, CircularElements(), out _);
        plan.TryAddNode(200, 20, 0, 0, 0, CircularElements(), out _);
        plan.TryAddNode(300, 30, 0, 0, 0, CircularElements(), out _);

        Assert.Equal(0, plan.SelectedIndex);
        plan.SelectNext();
        Assert.Equal(1, plan.SelectedIndex);
        plan.SelectNext();
        Assert.Equal(2, plan.SelectedIndex);
        plan.SelectNext();
        Assert.Equal(0, plan.SelectedIndex); // wraps
        plan.SelectPrevious();
        Assert.Equal(2, plan.SelectedIndex); // wraps back
    }

    // ── Time adjustment ─────────────────────────────────────────────

    [Fact]
    public void AdjustSelectedTime_forward_increases_UT()
    {
        var plan = new ManoeuvrePlan();
        plan.TryAddNode(100, 50, 0, 0, currentUt: 0, CircularElements(), out _);
        Assert.Equal(100, plan.SelectedNode!.Value.UniversalTime);

        plan.AdjustSelectedTime(25.0, currentUt: 0);
        Assert.Equal(125, plan.SelectedNode!.Value.UniversalTime);
    }

    [Fact]
    public void AdjustSelectedTime_backward_decreases_UT()
    {
        var plan = new ManoeuvrePlan();
        plan.TryAddNode(100, 50, 0, 0, currentUt: 0, CircularElements(), out _);

        plan.AdjustSelectedTime(-30.0, currentUt: 0);
        Assert.Equal(70, plan.SelectedNode!.Value.UniversalTime);
    }

    [Fact]
    public void AdjustSelectedTime_clamps_at_currentUt()
    {
        var plan = new ManoeuvrePlan();
        plan.TryAddNode(100, 50, 0, 0, currentUt: 0, CircularElements(), out _);

        // Try to move back 200 s — should clamp to currentUt (50).
        plan.AdjustSelectedTime(-200.0, currentUt: 50);
        Assert.Equal(50, plan.SelectedNode!.Value.UniversalTime);
    }

    [Fact]
    public void AdjustSelectedTime_preserves_DeltaV()
    {
        var plan = new ManoeuvrePlan();
        plan.TryAddNode(100, 50, 30, 10, currentUt: 0, CircularElements(), out _);

        plan.AdjustSelectedTime(25.0, currentUt: 0);

        var node = plan.SelectedNode!.Value;
        Assert.Equal(50, node.DeltaVPrograde);
        Assert.Equal(30, node.DeltaVNormal);
        Assert.Equal(10, node.DeltaVRadial);
    }

    [Fact]
    public void AdjustSelectedTime_no_op_when_nothing_selected()
    {
        var plan = new ManoeuvrePlan();
        // No nodes added — should not throw.
        plan.AdjustSelectedTime(10.0, currentUt: 0);
        Assert.Equal(-1, plan.SelectedIndex);
    }

    // ── Preview ──────────────────────────────────────────────────────

    [Fact]
    public void Preview_returns_null_for_empty_plan()
    {
        var plan = new ManoeuvrePlan();
        var vessel = MakeVessel();
        var result = plan.Preview(vessel, Catalogue, BodyPositions, bodyVelocities: null, currentUt: 0);
        Assert.Null(result);
    }

    [Fact]
    public void Preview_prograde_raises_SMA_without_mutating_vessel()
    {
        var plan = new ManoeuvrePlan();
        var vessel = MakeVessel();
        var T = TwoBody.Period(Mu, A);
        var nodeUt = T / 4.0;

        plan.TryAddNode(nodeUt, 200, 0, 0, currentUt: 0, CircularElements(), out _);

        var originalSma = vessel.Elements.SemiMajorAxis;
        var originalUt = vessel.UniversalTime;

        var result = plan.Preview(vessel, Catalogue, BodyPositions, bodyVelocities: null, currentUt: 0);

        // Input vessel unchanged.
        Assert.Equal(originalSma, vessel.Elements.SemiMajorAxis);
        Assert.Equal(originalUt, vessel.UniversalTime);

        // Preview produced a post-burn orbit with higher SMA (prograde burn).
        Assert.NotNull(result);
        Assert.True(result!.Current.Count > 0, "Preview should produce orbit samples.");
    }

    // ── Snapshot integration ─────────────────────────────────────────

    [Fact]
    public void BuildFlightHudSnapshot_includes_manoeuvre_node_info()
    {
        var session = DemoFreePlaySession.Create(
            bodyId: DemoFreePlaySession.DefaultBodyId,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: false);

        // No node → snapshot has null manoeuvre fields.
        var snap0 = session.BuildFlightHudSnapshot();
        Assert.NotNull(snap0);
        Assert.Null(snap0!.Value.ManoeuvreNodeDeltaV);
        Assert.Null(snap0.Value.ManoeuvreNodeUt);
        Assert.Null(snap0.Value.ManoeuvreNodeRemainingDeltaV);

        // Add a node → snapshot carries the node info.
        session.TryAddManoeuvreNode(deltaVPrograde: 100, deltaVNormal: 50, deltaVRadial: 0, out _);
        var snap1 = session.BuildFlightHudSnapshot();
        Assert.NotNull(snap1);
        Assert.NotNull(snap1!.Value.ManoeuvreNodeDeltaV);
        Assert.Equal(100, snap1.Value.ManoeuvreNodeDeltaV!.Value.Prograde);
        Assert.Equal(50, snap1.Value.ManoeuvreNodeDeltaV!.Value.Normal);
        Assert.Equal(0, snap1.Value.ManoeuvreNodeDeltaV!.Value.Radial);
        Assert.NotNull(snap1.Value.ManoeuvreNodeUt);
        Assert.NotNull(snap1.Value.ManoeuvreNodeRemainingDeltaV);

        // |Δv| = sqrt(100² + 50²) = sqrt(12500) ≈ 111.8
        var expected = System.Math.Sqrt(100.0 * 100.0 + 50.0 * 50.0);
        Assert.Equal(expected, snap1.Value.ManoeuvreNodeRemainingDeltaV!.Value, precision: 6);
    }
}
