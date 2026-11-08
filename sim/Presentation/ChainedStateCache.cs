// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1574: the plan's chained states (the vessel's state before the first node and after each burn, folded through the sphere changes on the way) and the nodes' bases, kept while
/// nothing they depend on changes. A coasting vessel's orbit does not change from one frame to the next, nor therefore do the states at its nodes: the fold (6 ms for a transfer node
/// on the star's orbit, asked by the navball twice, the node panel, the landing aids and the target's approaches) was done again for each ask of each frame. The key is the plan's content
/// (<see cref="OrbitLines.ComputePlanHash"/>), the pinned post-burn state, the body the vessel is about and its orbit's shape (<see cref="SameOrbit"/>, so the noise of rebuilding the
/// elements from a state vector does not miss), and the vessel being before the first node. Index 0 of what is returned is always the caller's own vessel (its epoch is the one the
/// caller has); the later entries are the cached states about the nodes, which do not depend on the vessel's epoch on an unchanged orbit.
/// </summary>
public sealed class ChainedStateCache
{
    private const double RelativeTolerance = 1e-9;
    private const double AngleTolerance = 1e-10;

    private bool _have;
    private int _planHash;
    private int _nodeCount;
    private int _bodyId;
    private OrbitalElements _elements;
    private double _firstNodeUt;
    private RailsVessel? _pinned;
    private IReadOnlyList<BodyRecord>? _bodies;
    private IReadOnlyList<RailsVessel>? _states;
    private OrbitalBasis?[]? _bases;

    /// <summary>Asks answered from the cache (a test and the harness read these).</summary>
    public int Hits { get; private set; }

    /// <summary>Asks that folded the plan.</summary>
    public int Misses { get; private set; }

    /// <summary>True when two orbits are the same conic about the same body (the epoch and mean anomaly are where the vessel is on it, not which orbit it is).</summary>
    public static bool SameOrbit(in OrbitalElements a, in OrbitalElements b) =>
        a.BodyRefId == b.BodyRefId
        && System.Math.Abs(a.SemiMajorAxis - b.SemiMajorAxis) <= RelativeTolerance * System.Math.Max(System.Math.Abs(a.SemiMajorAxis), 1.0)
        && System.Math.Abs(a.Eccentricity - b.Eccentricity) <= RelativeTolerance
        && System.Math.Abs(a.Inclination - b.Inclination) <= AngleTolerance
        && AngleClose(a.ArgumentOfPeriapsis, b.ArgumentOfPeriapsis)
        && AngleClose(a.LongitudeOfAscendingNode, b.LongitudeOfAscendingNode);

    private static bool AngleClose(double a, double b)
    {
        var d = System.Math.IEEERemainder(a - b, 2.0 * System.Math.PI);
        return System.Math.Abs(d) <= AngleTolerance;
    }

    /// <summary>Forgets what is kept (the next ask folds the plan).</summary>
    public void Clear()
    {
        _have = false;
        _states = null;
        _bases = null;
    }

    private bool Matches(ManoeuvrePlan plan, RailsVessel live, IReadOnlyList<BodyRecord> bodies, RailsVessel? pinned, int planHash) =>
        _have
        && _states is not null
        && ReferenceEquals(_bodies, bodies)
        && _planHash == planHash
        && _nodeCount == plan.Count
        && ReferenceEquals(_pinned, pinned)
        && _bodyId == live.DominantBodyId
        && live.UniversalTime <= _firstNodeUt
        && SameOrbit(_elements, live.Elements);

    /// <summary>
    /// <see cref="ManoeuvrePlan.GetChainedStates"/>, from the cache while the vessel's orbit, the plan and the pinned state are as they were. Null when the chain cannot be computed
    /// (not kept: asked again next time).
    /// </summary>
    public IReadOnlyList<RailsVessel>? States(
        ManoeuvrePlan plan,
        RailsVessel live,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities,
        RailsVessel? pinned = null)
    {
        if (plan.Count == 0)
            return plan.GetChainedStates(live, bodies, bodyPositions, bodyVelocities, pinned);
        var hash = OrbitLines.ComputePlanHash(plan, pinned);
        if (Matches(plan, live, bodies, pinned, hash))
        {
            Hits++;
            return WithLive(_states!, live);
        }
        Misses++;
        var states = plan.GetChainedStates(live, bodies, bodyPositions, bodyVelocities, pinned);
        if (states is null)
        {
            Clear();
            return null;
        }
        _have = true;
        _planHash = hash;
        _nodeCount = plan.Count;
        _bodyId = live.DominantBodyId;
        _elements = live.Elements;
        _firstNodeUt = plan.Nodes[0].UniversalTime;
        _pinned = pinned;
        _bodies = bodies;
        _states = states;
        _bases = null;
        return states;
    }

    /// <summary>The bases of the nodes (<see cref="ManoeuvrePlan.GetAllNodeBasesAtEpoch(IReadOnlyList{RailsVessel}, IReadOnlyList{BodyRecord}, IReadOnlyDictionary{int, Vec3}, IReadOnlyDictionary{int, Vec3})"/>) on the same terms as <see cref="States"/>; null when the chain cannot be computed.</summary>
    public OrbitalBasis?[]? Bases(
        ManoeuvrePlan plan,
        RailsVessel live,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities,
        RailsVessel? pinned = null)
    {
        var states = States(plan, live, bodies, bodyPositions, bodyVelocities, pinned);
        if (states is null)
            return null;
        if (plan.Count == 0)
            return plan.GetAllNodeBasesAtEpoch(states, bodies, bodyPositions, bodyVelocities);
        // States left the cache holding this plan's fold (a hit, or the fold it just made), and no bases for it yet after a fold.
        return _bases ??= plan.GetAllNodeBasesAtEpoch(states, bodies, bodyPositions, bodyVelocities);
    }

    /// <summary>The cached list with the caller's vessel as its first entry (a copy only when the vessel is not the one the list was made for).</summary>
    private static IReadOnlyList<RailsVessel> WithLive(IReadOnlyList<RailsVessel> cached, RailsVessel live)
    {
        if (ReferenceEquals(cached[0], live))
            return cached;
        var list = new RailsVessel[cached.Count];
        list[0] = live;
        for (var i = 1; i < list.Length; i++)
            list[i] = cached[i];
        return list;
    }
}
