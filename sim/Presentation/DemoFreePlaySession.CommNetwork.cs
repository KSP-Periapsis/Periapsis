// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.CommNet;
using Periapsis.Sim.Math;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Commnet steps 03 and 04 in the session: the link graph between the craft and the ground stations, solved on a time step, with the line of sight past every body, and the debug readout
/// of the current link. Nothing reads the result yet (control and science are steps 05 and 06): <see cref="CommNetEnabled"/> only decides whether the session keeps solving on its own.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The network is solved at most this often in game time (commnet roadmap rule 4); on rails a warp step is one solve.</summary>
    public const double CommNetUpdateSeconds = 1.0;

    private CommNetSolution? _commNetSolution;
    private double _commNetUt = double.NaN;
    private int _commNetVesselCount = -1;
    private readonly OcclusionMemory _commNetMemory = new();

    /// <summary>
    /// Whether the session solves the network by itself every <see cref="CommNetUpdateSeconds"/> of game time. Off by default (commnet roadmap rule 3: with the network off the game is
    /// exactly as before; step 08 makes it a game option); the debug readout solves on demand regardless.
    /// </summary>
    public bool CommNetEnabled { get; set; }

    /// <summary>The node id of vessel <paramref name="vesselIndex"/> in a solution.</summary>
    public static string CommNetNodeId(int vesselIndex) => "vessel-" + vesselIndex.ToString(CultureInfo.InvariantCulture);

    private void TickCommNet()
    {
        if (CommNetEnabled)
            RefreshCommNet();
    }

    /// <summary>The network at the current time: the last solve when it is less than <see cref="CommNetUpdateSeconds"/> old, else a new one.</summary>
    public CommNetSolution CommNetNow()
    {
        RefreshCommNet();
        return _commNetSolution ?? CommNetSolution.Empty;
    }

    /// <summary>The connection of vessel <paramref name="vesselIndex"/> at the current time, or null when that vessel is not a node (no active antenna, a person, a flag, debris).</summary>
    public CommConnection? CommNetConnectionOf(int vesselIndex) => CommNetNow().Of(CommNetNodeId(vesselIndex));

    private void RefreshCommNet()
    {
        var ut = UniversalTime;
        var count = World.Vessels.Count;
        if (_commNetSolution is not null && count == _commNetVesselCount && ut >= _commNetUt && ut - _commNetUt < CommNetUpdateSeconds)
            return;
        if (ut < _commNetUt)
            _commNetMemory.Clear();
        _commNetUt = ut;
        _commNetVesselCount = count;
        _commNetSolution = CommNetwork.Solve(BuildCommNodes(ut), BuildCommOccluders(), CommNetTuning.Current, _commNetMemory);
    }

    private IReadOnlyList<CommOccluder> BuildCommOccluders()
    {
        var list = new List<CommOccluder>();
        foreach (var body in World.Bodies)
        {
            if (body.EquatorialRadius is not { } radius || !World.BodyPositions.TryGetValue(body.Id, out var centre))
                continue;
            list.Add(new CommOccluder(body.Id, string.IsNullOrEmpty(body.Name) ? "body " + body.Id.ToString(CultureInfo.InvariantCulture) : body.Name, centre, radius));
        }
        return list;
    }

    /// <summary>Position of vessel <paramref name="index"/> in the world's common frame (its body's centre plus its inertial offset).</summary>
    private bool TryCommNetPosition(int index, out Vec3 position)
    {
        position = Vec3.Zero;
        var entry = World.Vessels[index];
        Bodies.BodyRecord body;
        (Vec3 Position, Vec3 Velocity)? relative;
        if (index == PrimaryVesselIndex && TryPrimaryPhys(out var phys, out body))
            relative = (phys.Position, phys.Velocity);
        else
        {
            body = FindBody(World, entry.Vessel.DominantBodyId);
            relative = PositionOf(index, body);
        }
        if (relative is not { } r || !World.BodyPositions.TryGetValue(body.Id, out var centre))
            return false;
        position = centre + r.Position;
        return true;
    }

    private IReadOnlyList<CommNode> BuildCommNodes(double ut)
    {
        var nodes = new List<CommNode>();
        var stationPower = DsnPowerRules.StationPower(DsnPowerNow) ?? 0.0;
        foreach (var station in GroundStations.Active(includeRemote: true))
        {
            var body = World.Bodies.FirstOrDefault(b => b.Id == station.BodyId);
            if (body.EquatorialRadius is null || !World.BodyPositions.TryGetValue(body.Id, out var centre))
                continue;
            nodes.Add(CommNode.Station("station-" + station.Id, string.IsNullOrEmpty(station.Name) ? station.Id : station.Name, station.IsHome,
                centre + station.InertialPosition(body, ut), stationPower));
        }
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            var entry = World.Vessels[i];
            if (entry.Kind != VesselKind.Craft || IsDebrisName(entry.Vessel.Name) || string.Equals(VesselTypes.Canonical(entry.TypeName), VesselTypes.Debris, StringComparison.Ordinal))
                continue;
            var summary = AntennaSummaryOf(i);
            var best = summary.BestCombinedMetres;
            if (best <= 0.0 || !TryCommNetPosition(i, out var position))
                continue;
            nodes.Add(CommNode.Vessel(CommNetNodeId(i), string.IsNullOrEmpty(entry.Vessel.Name) ? "vessel " + i.ToString(CultureInfo.InvariantCulture) : entry.Vessel.Name!,
                position, best, summary.HasRelay ? summary.Relay.CombinedMetres : 0.0));
        }
        return nodes;
    }

    /// <summary>
    /// The debug lines of the network for vessel <paramref name="vesselIndex"/> (commnet steps 03 and 04): its path to home with hops and signal, or why it has none (the body that blocks
    /// its nearest link), the other vessels' state, and a note when the deep space network's power is not recorded (then no craft can reach a station).
    /// </summary>
    public IReadOnlyList<string> CommNetLinkReadout(int vesselIndex)
    {
        var lines = new List<string>();
        var solution = CommNetNow();
        var id = CommNetNodeId(vesselIndex);
        lines.Add("Link: " + (solution.Of(id) is null ? "this vessel is not a network node (no active antenna)" : solution.DescribePath(id)));
        if (DsnPowerNow is null)
            lines.Add("  no DSN power is recorded, so no vessel can reach a station");
        if (solution.Of(id) is { Connected: false, GroupId: > 0 } alone)
        {
            var mates = solution.Connections.Where(c => c.GroupId == alone.GroupId && c.NodeId != id).Select(c => solution.NameOf(c.NodeId)).ToList();
            if (mates.Count > 0)
                lines.Add("  linked locally with " + string.Join(", ", mates));
        }
        var others = solution.Connections.Where(c => c.NodeId != id).Select(c => solution.NameOf(c.NodeId) + (c.Connected ? " " + (c.SignalStrength * 100.0).ToString("F0", CultureInfo.InvariantCulture) + "%" : " no connection")).ToList();
        lines.Add("Network: " + solution.Connections.Count.ToString(CultureInfo.InvariantCulture) + " vessels, " + solution.ConnectedCount.ToString(CultureInfo.InvariantCulture)
            + " connected, " + solution.Links.Count.ToString(CultureInfo.InvariantCulture) + " links, " + solution.Blocked.Count.ToString(CultureInfo.InvariantCulture) + " blocked by a body"
            + (others.Count > 0 ? " (" + string.Join(", ", others) + ")" : ""));
        return lines;
    }
}
