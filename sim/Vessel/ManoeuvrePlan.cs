using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Ordered plan of impulsive manoeuvre nodes for a vessel (plan 023d, Block 1).
/// Pure sim type — no Unity references. The plan owns the node list and selection;
/// preview/execute delegate to <see cref="RailsPropagator"/>.
/// </summary>
public sealed class ManoeuvrePlan
{
    private readonly List<ManoeuvreNode> _nodes = new();
    private int _selectedIndex = -1;

    /// <summary>Current number of nodes in the plan.</summary>
    public int Count => _nodes.Count;

    /// <summary>Index of the selected node, or −1 when none is selected.</summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        private set => _selectedIndex = value;
    }

    /// <summary>The selected node, or null when nothing is selected.</summary>
    public ManoeuvreNode? SelectedNode =>
        _selectedIndex >= 0 && _selectedIndex < _nodes.Count
            ? _nodes[_selectedIndex]
            : null;

    /// <summary>Read-only view of the node list (ordered by UT).</summary>
    public IReadOnlyList<ManoeuvreNode> Nodes => _nodes;

    /// <summary>
    /// Append a node. Rejects when <paramref name="universalTime"/> is before
    /// <paramref name="currentUt"/> or when the orbit is not a bound ellipse.
    /// </summary>
    /// <returns>True when the node was added; false with a reason otherwise.</returns>
    public bool TryAddNode(
        double universalTime,
        double deltaVPrograde,
        double deltaVNormal,
        double deltaVRadial,
        double currentUt,
        OrbitalElements currentElements,
        out string? reason)
    {
        if (universalTime < currentUt)
        {
            reason = "Node UT is in the past.";
            return false;
        }

        if (OrbitSituationClassifier.Classify(currentElements) != OrbitSituation.BoundEllipse)
        {
            reason = "Cannot place a node on a non-elliptical orbit.";
            return false;
        }

        _nodes.Add(new ManoeuvreNode(universalTime, deltaVPrograde, deltaVNormal, deltaVRadial));

        // Keep sorted by UT for predictable selection cycling.
        _nodes.Sort((a, b) => a.UniversalTime.CompareTo(b.UniversalTime));

        // Auto-select the newly added node if nothing was selected.
        if (_selectedIndex < 0)
            _selectedIndex = 0;

        reason = null;
        return true;
    }

    /// <summary>Remove the currently selected node. No-op when nothing is selected.</summary>
    public void RemoveSelected()
    {
        if (_selectedIndex < 0 || _selectedIndex >= _nodes.Count)
            return;

        _nodes.RemoveAt(_selectedIndex);

        if (_nodes.Count == 0)
        {
            _selectedIndex = -1;
            return;
        }

        // Clamp the selection to the valid range.
        if (_selectedIndex >= _nodes.Count)
            _selectedIndex = _nodes.Count - 1;
    }

    /// <summary>
    /// Adjust the selected node's Δv by the given deltas (m/s, orbital local frame).
    /// Replaces the node with a new one carrying the summed components.
    /// No-op when nothing is selected.
    /// </summary>
    public void AdjustSelectedDeltaV(double deltaPrograde, double deltaNormal, double deltaRadial)
    {
        if (_selectedIndex < 0 || _selectedIndex >= _nodes.Count)
            return;

        var old = _nodes[_selectedIndex];
        _nodes[_selectedIndex] = new ManoeuvreNode(
            old.UniversalTime,
            old.DeltaVPrograde + deltaPrograde,
            old.DeltaVNormal + deltaNormal,
            old.DeltaVRadial + deltaRadial);
    }

    /// <summary>
    /// Adjust the selected node's UT by <paramref name="deltaSeconds"/>.
    /// The UT is clamped so it never goes below <paramref name="currentUt"/>.
    /// No-op when nothing is selected.
    /// </summary>
    public void AdjustSelectedTime(double deltaSeconds, double currentUt)
    {
        if (_selectedIndex < 0 || _selectedIndex >= _nodes.Count)
            return;

        var old = _nodes[_selectedIndex];
        var newUt = System.Math.Max(old.UniversalTime + deltaSeconds, currentUt);
        _nodes[_selectedIndex] = new ManoeuvreNode(
            newUt, old.DeltaVPrograde, old.DeltaVNormal, old.DeltaVRadial);

        // Re-sort to maintain UT ordering.
        _nodes.Sort((a, b) => a.UniversalTime.CompareTo(b.UniversalTime));

        // Track the moved node so selection stays on it.
        _selectedIndex = _nodes.FindIndex(n =>
            System.Math.Abs(n.UniversalTime - newUt) < double.Epsilon &&
            n.DeltaVPrograde == old.DeltaVPrograde &&
            n.DeltaVNormal == old.DeltaVNormal &&
            n.DeltaVRadial == old.DeltaVRadial);
    }

    /// <summary>Cycle selection forward (wraps). No-op when fewer than 2 nodes.</summary>
    public void SelectNext()
    {
        if (_nodes.Count == 0)
        {
            _selectedIndex = -1;
            return;
        }

        _selectedIndex = (_selectedIndex + 1) % _nodes.Count;
    }

    /// <summary>Cycle selection backward (wraps). No-op when fewer than 2 nodes.</summary>
    public void SelectPrevious()
    {
        if (_nodes.Count == 0)
        {
            _selectedIndex = -1;
            return;
        }

        _selectedIndex = (_selectedIndex - 1 + _nodes.Count) % _nodes.Count;
    }

    /// <summary>
    /// Preview the selected node's post-burn orbit without mutating the vessel.
    /// Propagates to the node UT, applies the impulsive burn, then samples the forward path.
    /// For interplanetary departures, returns two segments: current-SOI arc and heliocentric
    /// transfer arc. For intra-SOI manoeuvres, returns the same single-segment result as before.
    /// Returns null when no node is selected or the preview fails.
    /// </summary>
    public ForwardOrbitPath.Result? Preview(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities,
        double currentUt,
        int maxSamples = 200)
    {
        if (SelectedNode is not { } node)
            return null;

        if (node.UniversalTime < vessel.UniversalTime)
            return null;

        RailsVessel postBurn;
        try
        {
            postBurn = RailsPropagator.PreviewManoeuvre(
                vessel, bodies, bodyPositions, node,
                maxStep: RailsPropagator.DefaultMaxStep,
                bodyVelocities);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }

        var sampleResult = ForwardOrbitPath.Sample(
            postBurn, bodies, bodyPositions, bodyVelocities,
            startUt: postBurn.UniversalTime,
            maxSamples);

        // Detect interplanetary departure: post-burn orbit exits the current body's
        // SOI into the parent body (e.g., leaves a planet for the Sun).
        var currentBody = FindBody(bodies, postBurn.DominantBodyId);
        var parentId = currentBody.ParentId;
        bool isInterplanetary = sampleResult.NextBodyId.HasValue
            && parentId.HasValue
            && sampleResult.NextBodyId.Value == parentId.Value
            && sampleResult.Current.Count >= 2;

        if (!isInterplanetary)
            return sampleResult;

        // Compute the heliocentric transfer arc from the SOI exit point.
        var exitTime = sampleResult.Current[sampleResult.Current.Count - 1].Ut;
        var transferPoints = ComputeTransferArc(
            postBurn, bodies, bodyPositions, bodyVelocities,
            currentBody, exitTime, maxSamples / 2);

        if (transferPoints.Count < 2)
            return sampleResult;

        return new ForwardOrbitPath.Result(
            sampleResult.Current,
            Array.Empty<ForwardOrbitPath.Point>(),
            nextBodyId: null,
            loop: false,
            transfer: transferPoints,
            transferAttractorId: parentId.Value);
    }

    /// <summary>
    /// Compute a heliocentric transfer arc from the SOI exit point.
    /// Converts the post-burn state at exit time to parent-body orbital elements,
    /// then samples the resulting orbit for half a period (or a reasonable span).
    /// </summary>
    private static IReadOnlyList<ForwardOrbitPath.Point> ComputeTransferArc(
        RailsVessel postBurn,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities,
        BodyRecord currentBody,
        double exitTime,
        int maxSamples)
    {
        if (maxSamples < 3 || currentBody.ParentId is not int parentId)
            return Array.Empty<ForwardOrbitPath.Point>();

        var parentBody = FindBody(bodies, parentId);

        // Compute post-burn relative state at exit time (relative to current body).
        StateVector relAtExit;
        try
        {
            relAtExit = TwoBody.StateFromElements(currentBody.Mu, postBurn.Elements, exitTime);
        }
        catch (ArgumentOutOfRangeException)
        {
            return Array.Empty<ForwardOrbitPath.Point>();
        }

        // Get body positions and velocities at exit time.
        var (posAtExit, velAtExit) = PositionsAt(bodies, exitTime, bodyPositions, bodyVelocities);

        if (!posAtExit.TryGetValue(currentBody.Id, out var currentPos))
            return Array.Empty<ForwardOrbitPath.Point>();
        if (!posAtExit.TryGetValue(parentId, out var parentPos))
            return Array.Empty<ForwardOrbitPath.Point>();

        // Heliocentric inertial state at SOI exit.
        var currentVel = velAtExit.TryGetValue(currentBody.Id, out var cv) ? cv : Vec3.Zero;
        var parentVel = velAtExit.TryGetValue(parentId, out var pv) ? pv : Vec3.Zero;
        var inertialPos = relAtExit.Position + currentPos;
        var inertialVel = relAtExit.Velocity + currentVel;
        var vesselInertial = new StateVector(inertialPos, inertialVel);

        // Convert to parent-body orbital elements.
        OrbitalElements helioElements;
        try
        {
            (_, helioElements) = SphereOfInfluence.TransitionToBody(
                parentBody, vesselInertial, parentPos, parentVel, exitTime);
        }
        catch (ArgumentOutOfRangeException)
        {
            return Array.Empty<ForwardOrbitPath.Point>();
        }

        // Determine the span: half a period for bound orbits, or a reasonable chord for hyperbolic.
        double span;
        try
        {
            var a = helioElements.SemiMajorAxis;
            if (a > 0 && helioElements.Eccentricity < 1.0)
            {
                var period = TwoBody.Period(parentBody.Mu, a);
                span = period > 0 && double.IsFinite(period) ? period * 0.5 : 0;
            }
            else if (a < 0 && helioElements.Eccentricity > 1.0)
            {
                var n = TwoBody.MeanMotion(parentBody.Mu, a);
                span = n > 0 && double.IsFinite(n) ? 4.0 / n : 0;
            }
            else
            {
                return Array.Empty<ForwardOrbitPath.Point>();
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            return Array.Empty<ForwardOrbitPath.Point>();
        }

        if (span <= 0 || !double.IsFinite(span))
            return Array.Empty<ForwardOrbitPath.Point>();

        // Sample the heliocentric orbit.
        var samples = System.Math.Min(maxSamples, 128);
        var points = new List<ForwardOrbitPath.Point>(samples);
        var denom = samples - 1;
        for (var i = 0; i < samples; i++)
        {
            var t = exitTime + span * i / denom;
            StateVector rel;
            try
            {
                rel = TwoBody.StateFromElements(parentBody.Mu, helioElements, t);
            }
            catch (ArgumentOutOfRangeException)
            {
                break;
            }

            if (!IsFinite(rel.Position))
                break;

            points.Add(new ForwardOrbitPath.Point(t, rel.Position, parentId));
        }

        return points.Count >= 2 ? points : Array.Empty<ForwardOrbitPath.Point>();
    }

    private static bool IsFinite(Vec3 v) =>
        !double.IsNaN(v.X) && !double.IsInfinity(v.X)
        && !double.IsNaN(v.Y) && !double.IsInfinity(v.Y)
        && !double.IsNaN(v.Z) && !double.IsInfinity(v.Z);

    private static (Dictionary<int, Vec3> Positions, Dictionary<int, Vec3> Velocities) PositionsAt(
        IReadOnlyList<BodyRecord> bodies,
        double ut,
        IReadOnlyDictionary<int, Vec3> fallbackPos,
        IReadOnlyDictionary<int, Vec3>? fallbackVel)
    {
        bool hasEphemeris = false;
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].Ephemeris is not null)
            {
                hasEphemeris = true;
                break;
            }
        }

        if (hasEphemeris)
        {
            var (pos, vel) = BodyPropagator.ComputeAll(bodies, ut);
            foreach (var b in bodies)
            {
                if (b.Ephemeris is not null) continue;
                if (fallbackPos.TryGetValue(b.Id, out var p)) pos[b.Id] = p;
                if (fallbackVel is not null && fallbackVel.TryGetValue(b.Id, out var v)) vel[b.Id] = v;
            }
            return (pos, vel);
        }
        else
        {
            var pos = new Dictionary<int, Vec3>(fallbackPos.Count);
            foreach (var kv in fallbackPos) pos[kv.Key] = kv.Value;
            var vel = new Dictionary<int, Vec3>();
            if (fallbackVel is not null)
            {
                foreach (var kv in fallbackVel) vel[kv.Key] = kv.Value;
            }
            return (pos, vel);
        }
    }

    private static BodyRecord FindBody(IReadOnlyList<BodyRecord> bodies, int id)
    {
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].Id == id)
                return bodies[i];
        }

        throw new InvalidOperationException($"Body id {id} is not in the catalogue.");
    }
}
