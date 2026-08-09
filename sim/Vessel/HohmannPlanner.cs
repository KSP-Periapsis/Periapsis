using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Plan and execute coplanar Hohmann transfers for near-circular vessels using existing manoeuvre APIs.
/// </summary>
public static class HohmannPlanner
{
    /// <summary>Maximum eccentricity treated as circular for planning.</summary>
    public const double CircularEccentricityTolerance = 1e-6;

    /// <summary>
    /// Plan two local-prograde manoeuvre nodes: burn 1 at current UT, burn 2 at UT + T_t.
    /// Vessel must be nearly circular about its dominant body.
    /// </summary>
    public static (ManoeuvreNode Node1, ManoeuvreNode Node2, HohmannTransferResult Transfer) Plan(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        double targetRadius)
    {
        ArgumentNullException.ThrowIfNull(vessel);
        ArgumentNullException.ThrowIfNull(bodies);

        var body = FindBody(bodies, vessel.DominantBodyId);
        if (vessel.Elements.Eccentricity > CircularEccentricityTolerance)
            throw new InvalidOperationException(
                $"Hohmann planner requires near-circular orbit (e ≤ {CircularEccentricityTolerance}); e={vessel.Elements.Eccentricity}.");

        if (vessel.Elements.SemiMajorAxis <= 0)
            throw new InvalidOperationException("Hohmann planner requires elliptical a > 0.");

        // For e ≈ 0, circular radius ≈ a (also ≈ |r| at any anomaly)
        var r1 = vessel.Elements.SemiMajorAxis;
        var transfer = HohmannTransfer.Plan(body.Mu, r1, targetRadius);

        var node1 = new ManoeuvreNode(
            vessel.UniversalTime,
            transfer.DeltaV1Prograde,
            DeltaVNormal: 0,
            DeltaVRadial: 0);

        var node2 = new ManoeuvreNode(
            vessel.UniversalTime + transfer.TransferTime,
            transfer.DeltaV2Prograde,
            DeltaVNormal: 0,
            DeltaVRadial: 0);

        return (node1, node2, transfer);
    }

    /// <summary>
    /// Plan then execute both Hohmann burns via <see cref="RailsPropagator.ExecuteManoeuvre"/>.
    /// </summary>
    public static RailsVessel Execute(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        double targetRadius,
        double maxStep,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null)
    {
        var (node1, node2, _) = Plan(vessel, bodies, targetRadius);
        var after1 = RailsPropagator.ExecuteManoeuvre(
            vessel, bodies, bodyPositionsInertial, node1, maxStep, bodyVelocitiesInertial);
        return RailsPropagator.ExecuteManoeuvre(
            after1, bodies, bodyPositionsInertial, node2, maxStep, bodyVelocitiesInertial);
    }

    private static BodyRecord FindBody(IReadOnlyList<BodyRecord> bodies, int id)
    {
        foreach (var b in bodies)
        {
            if (b.Id == id)
                return b;
        }

        throw new InvalidOperationException($"Unknown body id {id}.");
    }
}
