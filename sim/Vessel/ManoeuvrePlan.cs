// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Ordered plan of impulsive manoeuvre nodes for a vessel (plan 023d, Block 1; plan 033, Blocks 1–2).
/// Pure sim type — no Unity references. The plan owns the node list and selection;
/// preview/execute delegate to <see cref="RailsPropagator"/>.
///
/// <b>Chained evaluation (plan 033):</b> Nodes store no parent links. The chain is derived by folding
/// <see cref="RailsPropagator.PreviewManoeuvre"/> over the UT-ordered node list, starting from the live
/// vessel. Node <i>i</i>'s originating state is the accumulator after nodes 0…<i>i−1</i>.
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
        out string? reason,
        double? exitUt = null)
    {
        if (universalTime < currentUt)
        {
            reason = "Node UT is in the past.";
            return false;
        }

        // Plan 435: a hyperbolic path (a flyby or an encounter) takes nodes too, until it leaves the sphere of influence it is in (the caller gives that time).
        var situation = OrbitSituationClassifier.Classify(currentElements);
        if (situation != OrbitSituation.BoundEllipse && situation != OrbitSituation.Escaping)
        {
            reason = "Cannot place a node on this orbit (no usable orbit).";
            return false;
        }
        if (situation == OrbitSituation.Escaping && exitUt is double limit && universalTime > limit)
        {
            reason = "Node UT is after the path leaves this sphere of influence.";
            return false;
        }

        _nodes.Add(new ManoeuvreNode(universalTime, deltaVPrograde, deltaVNormal, deltaVRadial));

        // Keep sorted by UT for predictable selection cycling.
        _nodes.Sort((a, b) => a.UniversalTime.CompareTo(b.UniversalTime));

        // Always select the newly added node so the player can edit it immediately.
        _selectedIndex = FindNodeExact(deltaVPrograde, deltaVNormal, deltaVRadial, universalTime);
        if (_selectedIndex < 0)
            _selectedIndex = 0;

        reason = null;
        return true;
    }

    /// <summary>
    /// Replace every node with <paramref name="nodes"/> and select <paramref name="selectedIndex"/>
    /// (051: loading a save). A save is authoritative, so the placement checks of
    /// <see cref="TryAddNode"/> do not apply; out-of-range selections select nothing.
    /// </summary>
    public void Restore(IEnumerable<ManoeuvreNode> nodes, int selectedIndex)
    {
        _nodes.Clear();
        _nodes.AddRange(nodes);
        _nodes.Sort((a, b) => a.UniversalTime.CompareTo(b.UniversalTime));
        _selectedIndex = selectedIndex >= 0 && selectedIndex < _nodes.Count ? selectedIndex : -1;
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
        _selectedIndex = FindNodeExact(old.DeltaVPrograde, old.DeltaVNormal, old.DeltaVRadial, newUt);
    }

    /// <summary>
    /// Set the selected node's Δv to the given absolute values (m/s, orbital local frame).
    /// Replaces the node with a new one carrying the given components.
    /// No-op when nothing is selected.
    /// </summary>
    public void SetSelectedDeltaV(double deltaVPrograde, double deltaVNormal, double deltaVRadial)
    {
        if (_selectedIndex < 0 || _selectedIndex >= _nodes.Count)
            return;

        var old = _nodes[_selectedIndex];
        _nodes[_selectedIndex] = new ManoeuvreNode(
            old.UniversalTime, deltaVPrograde, deltaVNormal, deltaVRadial);
    }

    /// <summary>
    /// Set node at <paramref name="index"/>'s Δv to the given absolute values (m/s, orbital local frame).
    /// No-op when <paramref name="index"/> is out of range.
    /// </summary>
    public void SetNodeDeltaVByIndex(int index, double deltaVPrograde, double deltaVNormal, double deltaVRadial)
    {
        if (index < 0 || index >= _nodes.Count)
            return;

        var old = _nodes[index];
        _nodes[index] = new ManoeuvreNode(
            old.UniversalTime, deltaVPrograde, deltaVNormal, deltaVRadial);
    }

    /// <summary>
    /// Set the selected node's UT to the given absolute value (seconds).
    /// Clamped so it never goes below <paramref name="currentUt"/>.
    /// Preserves UT ordering; selection follows the moved node.
    /// No-op when nothing is selected.
    /// </summary>
    public void SetSelectedTime(double universalTime, double currentUt)
    {
        if (_selectedIndex < 0 || _selectedIndex >= _nodes.Count)
            return;

        var old = _nodes[_selectedIndex];
        var newUt = System.Math.Max(universalTime, currentUt);
        _nodes[_selectedIndex] = new ManoeuvreNode(
            newUt, old.DeltaVPrograde, old.DeltaVNormal, old.DeltaVRadial);

        // Re-sort to maintain UT ordering.
        _nodes.Sort((a, b) => a.UniversalTime.CompareTo(b.UniversalTime));

        // Track the moved node so selection stays on it.
        _selectedIndex = FindNodeExact(old.DeltaVPrograde, old.DeltaVNormal, old.DeltaVRadial, newUt);
    }

    /// <summary>
    /// Select a node by its index in the ordered list (0 to Count-1).
    /// Out-of-range indices are clamped to the valid range.
    /// No-op when the plan is empty.
    /// </summary>
    public void SelectIndex(int index)
    {
        if (_nodes.Count == 0)
        {
            _selectedIndex = -1;
            return;
        }

        if (index < 0)
            _selectedIndex = 0;
        else if (index >= _nodes.Count)
            _selectedIndex = _nodes.Count - 1;
        else
            _selectedIndex = index;
    }

    /// <summary>
    /// Relative tolerance for comparing node fields (UT in seconds, Δv in m/s) across a re-find
    /// after sorting. Per AGENTS.md, doubles are never compared with <c>==</c>.
    /// <para>
    /// This used <c>&lt; double.Epsilon</c> for UT and plain <c>==</c> for the three Δv
    /// components. <c>double.Epsilon</c> is ~4.9e-324 — the smallest representable positive
    /// double — so that comparison was, for any practical purpose, still exact equality; it
    /// looked like a tolerance without being one. A UT that has been sorted, re-added to a list,
    /// or passed through any arithmetic can differ from itself by far more than that and still
    /// be the same node.
    /// </para>
    /// </summary>
    private const double NodeFieldRelativeTolerance = 1e-9;

    private static bool NodeFieldsNearlyEqual(double a, double b) =>
        System.Math.Abs(a - b)
            <= NodeFieldRelativeTolerance * System.Math.Max(1.0, System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    /// <summary>
    /// Helper to find a node by its Δv components and UT, used to track selection after reordering.
    /// Returns -1 if no match is found.
    /// </summary>
    private int FindNodeExact(double prograde, double normal, double radial, double ut)
    {
        for (int i = 0; i < _nodes.Count; i++)
        {
            var n = _nodes[i];
            if (NodeFieldsNearlyEqual(n.UniversalTime, ut) &&
                NodeFieldsNearlyEqual(n.DeltaVPrograde, prograde) &&
                NodeFieldsNearlyEqual(n.DeltaVNormal, normal) &&
                NodeFieldsNearlyEqual(n.DeltaVRadial, radial))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>
    /// Find a node by its full field set (UT and all three Δv components), the same
    /// tolerance-based match <see cref="FindNodeExact"/> uses internally. Public so callers
    /// that add a node and then need to re-find or re-select it (e.g. after the list resorts)
    /// use the same comparison as the plan itself, rather than hand-rolling their own — which is
    /// how the pre-existing Hohmann-planning call site ended up with plain <c>==</c> on doubles.
    /// </summary>
    public int IndexOfNode(in ManoeuvreNode target) =>
        FindNodeExact(target.DeltaVPrograde, target.DeltaVNormal, target.DeltaVRadial, target.UniversalTime);

    /// <summary>
    /// Advance any node whose burn epoch has slipped into the past by whole orbital periods,
    /// so it lands at the same point on a later orbit rather than being stranded behind the
    /// vessel. A coasted-past node is a missed burn opportunity, not a cancelled plan: it stays
    /// in the plan, keeps its Δv, and comes round again.
    /// </summary>
    /// <param name="currentUt">The vessel's current epoch.</param>
    /// <param name="period">Orbital period in seconds; ignored when not positive and finite.</param>
    /// <returns>True when at least one node moved.</returns>
    public bool RollPassedNodesForward(double currentUt, double period)
    {
        if (_nodes.Count == 0)
            return false;
        if (!(period > 0) || double.IsNaN(period) || double.IsInfinity(period))
            return false;

        ManoeuvreNode? selected = SelectedNode;
        var changed = false;

        for (var i = 0; i < _nodes.Count; i++)
        {
            var n = _nodes[i];
            if (n.UniversalTime >= currentUt)
                continue;

            // Whole periods only, so the node keeps its position on the orbit.
            var periods = System.Math.Ceiling((currentUt - n.UniversalTime) / period);
            if (periods <= 0)
                continue;

            var moved = new ManoeuvreNode(
                n.UniversalTime + periods * period,
                n.DeltaVPrograde, n.DeltaVNormal, n.DeltaVRadial);

            if (selected.HasValue && i == _selectedIndex)
                selected = moved;

            _nodes[i] = moved;
            changed = true;
        }

        if (!changed)
            return false;

        _nodes.Sort((a, b) => a.UniversalTime.CompareTo(b.UniversalTime));

        // Rolling can reorder the plan, so re-find the node that was selected. Per AGENTS.md,
        // doubles are never compared with ==; IndexOfNode uses the same tolerance-based match
        // FindNodeExact uses for every other re-find in this class.
        if (selected.HasValue)
        {
            _selectedIndex = IndexOfNode(selected.Value);
            if (_selectedIndex < 0)
                _selectedIndex = _nodes.Count > 0 ? 0 : -1;
        }

        return true;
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
    /// Compute the chain of originating states by folding <see cref="RailsPropagator.PreviewManoeuvre"/>
    /// over the UT-ordered node list, starting from <paramref name="vessel"/>.
    /// Returns a list where index <i>i</i> is the vessel state after applying nodes 0…<i−1</i>.
    /// The first entry is <paramref name="vessel"/> unchanged; the last entry is after all nodes.
    /// Returns null if any manoeuvre fails to preview.
    /// </summary>
    private IReadOnlyList<RailsVessel>? ComputeChainedStates(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities,
        RailsVessel? pinnedFirstPostBurn = null)
    {
        var states = new List<RailsVessel> { vessel };

        for (int i = 0; i < _nodes.Count; i++)
        {
            var node = _nodes[i];
            RailsVessel postBurn;
            // Plan 705: while the first node is burned its planned result is the one made when the burn began, not what the burn has left of it from the vessel's changing state.
            if (i == 0 && pinnedFirstPostBurn is not null)
            {
                states.Add(pinnedFirstPostBurn);
                continue;
            }
            try
            {
                postBurn = RailsPropagator.PreviewManoeuvre(
                    states[i], bodies, bodyPositions, node,
                    maxStep: RailsPropagator.DefaultMaxStep,
                    bodyVelocities);
            }
            catch (ArgumentOutOfRangeException)
            {
                // Node epoch is in the past — the vessel has already passed it.
                // Reconstruct the vessel's state AT the node's epoch via Keplerian
                // back-propagation (same elements, different UT) and apply the burn
                // there.  This keeps the ghost orbit anchored at the node's spatial
                // position instead of sliding along with the craft.
                var atEpoch = new RailsVessel(
                    states[i].DominantBodyId, states[i].Elements,
                    node.UniversalTime, states[i].Name);
                postBurn = RailsPropagator.ApplyImpulsiveDeltaVLocal(
                    atEpoch, bodies, bodyPositions,
                    node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial,
                    bodyVelocities);
            }

            states.Add(postBurn);
        }

        return states;
    }

    /// <summary>
    /// Get the originating state for the node at <paramref name="nodeIndex"/>.
    /// This is the vessel state that the node's burn is applied to — the result of folding
    /// all prior nodes (0…<paramref name="nodeIndex"/>−1) from the live vessel.
    /// Returns null if the chain cannot be computed.
    /// </summary>
    public RailsVessel? GetNodeOriginatingState(
        int nodeIndex,
        RailsVessel liveVessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities)
    {
        if (nodeIndex < 0 || nodeIndex >= _nodes.Count)
            return null;

        var states = ComputeChainedStates(liveVessel, bodies, bodyPositions, bodyVelocities);
        return states?[nodeIndex];
    }

    /// <summary>
    /// Get the orbital basis at <paramref name="nodeIndex"/>'s burn epoch,
    /// computed from the node's originating state on the chained trajectory.
    /// Returns null if the chain cannot be computed or the basis degenerates.
    /// </summary>
    public OrbitalBasis? GetNodeBasisAtEpoch(
        int nodeIndex,
        RailsVessel liveVessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities)
    {
        if (nodeIndex < 0 || nodeIndex >= _nodes.Count)
            return null;

        var originatingState = GetNodeOriginatingState(nodeIndex, liveVessel, bodies, bodyPositions, bodyVelocities);
        if (originatingState is null)
            return null;

        return BasisAtBurn(originatingState, _nodes[nodeIndex].UniversalTime, bodies, bodyPositions, bodyVelocities);
    }

    /// <summary>
    /// The orbital basis where <paramref name="originatingState"/>'s path is at <paramref name="nodeUt"/>. The state sits at the PRECEDING node's epoch (or the live vessel's, for node 0), not at
    /// the node's: it is carried to the node's burn epoch before the basis is built, or the frame would be the one the vessel had before the coast to the node, wrong by the true anomaly swept
    /// in between. Plan 1562: through the sphere changes on the way when the node is later (the basis is then about the body the node is in).
    /// </summary>
    private static OrbitalBasis? BasisAtBurn(
        RailsVessel originatingState,
        double nodeUt,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities)
    {
        var at = originatingState;
        if (nodeUt > originatingState.UniversalTime)
        {
            try
            {
                at = PatchedPropagation.Propagate(originatingState, bodies, bodyPositions, bodyVelocities, nodeUt);
            }
            catch (ArgumentException)
            {
                at = originatingState;
            }
        }

        var body = FindBody(bodies, at.DominantBodyId);
        StateVector relative;
        try
        {
            // Always at the node's own epoch, forward or back: Kepler propagation runs either way,
            // and a passed node must keep its basis rather than borrow the vessel's current one
            // (playtest 2026-09-29 — the marker stays put until the node is deleted).
            relative = TwoBody.StateFromElements(body.Mu, at.Elements, nodeUt);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }

        try
        {
            return OrbitalBasis.FromState(relative);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Batch version of <see cref="GetNodeBasisAtEpoch"/>: computes the chained states once
    /// and returns the orbital basis at every node's burn epoch. O(N) instead of O(N²).
    /// Returns null if the chain cannot be computed; individual entries may be null if a
    /// node's basis degenerates.
    /// </summary>
    public OrbitalBasis?[]? GetAllNodeBasesAtEpoch(
        RailsVessel liveVessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities)
    {
        var states = ComputeChainedStates(liveVessel, bodies, bodyPositions, bodyVelocities);
        return states is null ? null : GetAllNodeBasesAtEpoch(states, bodies, bodyPositions, bodyVelocities);
    }

    /// <summary>
    /// The chained states (<see cref="GetChainedStates"/>) folded once, for the callers that need segments, bases and the post-burn elements together (plan 331). Plan 1562: with the bodies'
    /// places, a node later than a sphere change gets its basis about the body it is then in.
    /// </summary>
    public OrbitalBasis?[] GetAllNodeBasesAtEpoch(
        IReadOnlyList<RailsVessel> states,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3>? bodyPositions = null,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities = null)
    {
        var results = new OrbitalBasis?[_nodes.Count];
        for (int i = 0; i < _nodes.Count; i++)
        {
            var originatingState = states[i];
            var nodeUt = _nodes[i].UniversalTime;
            if (bodyPositions is not null)
            {
                results[i] = BasisAtBurn(originatingState, nodeUt, bodies, bodyPositions, bodyVelocities);
                continue;
            }

            var body = FindBody(bodies, originatingState.DominantBodyId);
            StateVector relative;
            try
            {
                relative = TwoBody.StateFromElements(body.Mu, originatingState.Elements, nodeUt);
            }
            catch (ArgumentOutOfRangeException)
            {
                continue;
            }

            try
            {
                results[i] = OrbitalBasis.FromState(relative);
            }
            catch (ArgumentException)
            {
                // degenerate basis — leave null
            }
        }

        return results;
    }

    /// <summary>
    /// Get all per-node preview segments. Each segment runs from the node's epoch to the next
    /// node's epoch (or to the sampling horizon for the last node).
    /// Returns a list of Results, one per node, or null if the chain cannot be computed.
    /// </summary>
    public IReadOnlyList<ForwardOrbitPath.Result>? GetChainedSegments(
        RailsVessel liveVessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities,
        int maxSamplesPerSegment = 200)
    {
        if (_nodes.Count == 0)
            return null;

        var states = ComputeChainedStates(liveVessel, bodies, bodyPositions, bodyVelocities);
        return states is null ? null : GetChainedSegments(states, bodies, bodyPositions, bodyVelocities, maxSamplesPerSegment);
    }

    /// <summary>
    /// The vessel's state before the first node (index 0) and right after each node's burn (index i + 1), folded through the plan once (plan 331: the post-burn elements
    /// give the planned orbit's apoapsis and periapsis). Null if the chain cannot be computed.
    /// </summary>
    public IReadOnlyList<RailsVessel>? GetChainedStates(
        RailsVessel liveVessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities,
        RailsVessel? pinnedFirstPostBurn = null) =>
        ComputeChainedStates(liveVessel, bodies, bodyPositions, bodyVelocities, pinnedFirstPostBurn);

    /// <summary><see cref="GetChainedSegments(RailsVessel, IReadOnlyList{BodyRecord}, IReadOnlyDictionary{int, Vec3}, IReadOnlyDictionary{int, Vec3}, int)"/> from states already folded.</summary>
    public IReadOnlyList<ForwardOrbitPath.Result>? GetChainedSegments(
        IReadOnlyList<RailsVessel> states,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities,
        int maxSamplesPerSegment = 200)
    {
        if (_nodes.Count == 0)
            return null;

        var segments = new List<ForwardOrbitPath.Result>(_nodes.Count);

        for (int i = 0; i < _nodes.Count; i++)
        {
            // Node i's segment starts from the post-burn state (states[i+1])
            // and runs until the next node's epoch or the horizon.
            var postBurnState = states[i + 1];
            double endUt = (i + 1 < _nodes.Count) ? _nodes[i + 1].UniversalTime : double.MaxValue;

            var segment = SampleSegment(
                postBurnState, bodies, bodyPositions, bodyVelocities,
                endUt, maxSamplesPerSegment);

            if (segment is null)
                return null;

            segments.Add(segment);
        }

        return segments;
    }

    /// <summary>
    /// Sample a single segment from <paramref name="vessel"/>, starting at its current UT,
    /// up to <paramref name="endUt"/> or the natural sampling horizon.
    /// Reuses the logic from the current Preview method.
    /// </summary>
    private ForwardOrbitPath.Result? SampleSegment(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities,
        double endUt,
        int maxSamples)
    {
        var currentBody = FindBody(bodies, vessel.DominantBodyId);
        var surfaceRadius = currentBody.EquatorialRadius ?? 0;
        var sampleResult = ForwardOrbitPath.Sample(
            vessel, bodies, bodyPositions, bodyVelocities,
            startUt: vessel.UniversalTime,
            maxSamples,
            surfaceRadius: surfaceRadius);

        // Detect interplanetary departure (reusing current Preview logic).
        var parentId = currentBody.ParentId;
        bool isInterplanetary = sampleResult.NextBodyId.HasValue
            && parentId.HasValue
            && sampleResult.NextBodyId.Value == parentId.Value
            && sampleResult.Current.Count >= 2;

        if (!isInterplanetary || LeavesIntoPlanetSphere(bodies, parentId!.Value, sampleResult) || MeetsAnotherSphere(sampleResult, parentId!.Value))
            return sampleResult;

        // Compute the heliocentric transfer arc from the SOI exit point.
        // Limit to the next node's time if one exists (chained segments).
        var exitTime = sampleResult.Current[sampleResult.Current.Count - 1].Ut;
        var transferPoints = ComputeTransferArc(
            vessel, bodies, bodyPositions, bodyVelocities,
            currentBody, exitTime, maxSamples / 2, nextNodeTime: endUt);

        if (transferPoints.Count < 2)
            return sampleResult;

        return new ForwardOrbitPath.Result(
            sampleResult.Current,
            Array.Empty<ForwardOrbitPath.Point>(),
            nextBodyId: null,
            loop: false,
            transfer: transferPoints,
            transferAttractorId: parentId ?? 0);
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

        RailsVessel postBurn;
        if (node.UniversalTime < vessel.UniversalTime)
        {
            // Node epoch is in the past — reconstruct the vessel's state AT the
            // node's epoch via Keplerian back-propagation and apply the burn there,
            // so the preview stays anchored at the node's spatial position.
            var atEpoch = new RailsVessel(
                vessel.DominantBodyId, vessel.Elements,
                node.UniversalTime, vessel.Name);
            postBurn = RailsPropagator.ApplyImpulsiveDeltaVLocal(
                atEpoch, bodies, bodyPositions,
                node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial,
                bodyVelocities);
        }
        else
        {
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
        }

        var currentBody = FindBody(bodies, postBurn.DominantBodyId);
        var surfaceRadius = currentBody.EquatorialRadius ?? 0;
        var sampleResult = ForwardOrbitPath.Sample(
            postBurn, bodies, bodyPositions, bodyVelocities,
            startUt: postBurn.UniversalTime,
            maxSamples,
            surfaceRadius: surfaceRadius);

        // Detect interplanetary departure: post-burn orbit exits the current body's
        // SOI into the parent body (e.g., leaves a planet for the Sun).
        var parentId = currentBody.ParentId;
        bool isInterplanetary = sampleResult.NextBodyId.HasValue
            && parentId.HasValue
            && sampleResult.NextBodyId.Value == parentId.Value
            && sampleResult.Current.Count >= 2;

        if (!isInterplanetary || LeavesIntoPlanetSphere(bodies, parentId!.Value, sampleResult))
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
            transferAttractorId: parentId ?? 0);
    }

    /// <summary>
    /// Plan 603: a moon's escape into its planet's sphere is a patch of the chain (drawn whole, up to its periapsis, with its Pe and Ap markers), not the half-period
    /// transfer arc that only a departure from a planet into the star's frame uses. True when the parent has a parent of its own and the chain holds that patch.
    /// </summary>
    /// <summary>
    /// Plan 1570: the heliocentric path after an escape meets another body's sphere (an encounter with the target planet): the sampled chain, which has the encounter patch and ends the star's patch
    /// where it is met, is the path, not the transfer arc (a half period of the star orbit that ignores what it meets).
    /// </summary>
    private static bool MeetsAnotherSphere(ForwardOrbitPath.Result result, int parentId)
    {
        foreach (var patch in result.Patches)
        {
            if (patch.BodyId != parentId)
                return true;
        }
        return false;
    }

    private static bool LeavesIntoPlanetSphere(IReadOnlyList<BodyRecord> bodies, int parentId, ForwardOrbitPath.Result result)
    {
        if (result.Patches.Count == 0 || result.Patches[0].BodyId != parentId)
            return false;
        return FindBody(bodies, parentId).ParentId is int grand && grand != 0;
    }

    /// <summary>
    /// Compute a heliocentric transfer arc from the SOI exit point.
    /// Converts the post-burn state at exit time to parent-body orbital elements,
    /// then samples the resulting orbit for half a period (or a reasonable span).
    /// If <paramref name="nextNodeTime"/> is specified and falls within the span, limits the arc to that time.
    /// </summary>
    private static IReadOnlyList<ForwardOrbitPath.Point> ComputeTransferArc(
        RailsVessel postBurn,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities,
        BodyRecord currentBody,
        double exitTime,
        int maxSamples,
        double nextNodeTime = double.MaxValue)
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

        // Limit the span to the next node time if it's sooner (for chained segments).
        if (nextNodeTime < double.MaxValue && nextNodeTime > exitTime)
        {
            var timeToNextNode = nextNodeTime - exitTime;
            if (timeToNextNode < span)
                span = timeToNextNode;
        }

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
