// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.CommNet;

/// <summary>
/// One node of the network: a vessel with antennas or a ground station, at a position in the common frame the occluders are in (commnet step 03).
/// A vessel carries its best combined power over every antenna group and its relay group's power apart; which of them a link uses is <see cref="CommNetwork.LinkPowers"/>.
/// </summary>
/// <param name="Id">A unique id (a session uses <c>vessel-N</c> and the station's id).</param>
/// <param name="Name">The name shown in a path report.</param>
/// <param name="IsStation">True for a ground station: always a relay, connected to home by definition.</param>
/// <param name="IsHome">True for the space centre's station.</param>
/// <param name="Position">Position in the common frame, metres.</param>
/// <param name="BestMetres">The best combined power over the internal, direct and relay groups (a station's own power).</param>
/// <param name="RelayMetres">The relay group's combined power, 0 when the vessel has no active relay antenna (a station's own power).</param>
public sealed record CommNode(string Id, string Name, bool IsStation, bool IsHome, Vec3 Position, double BestMetres, double RelayMetres)
{
    /// <summary>Whether the node can pass a signal on: a station, or a vessel with an active relay antenna.</summary>
    public bool IsRelay => IsStation || RelayMetres > 0.0;

    /// <summary>A ground station of <paramref name="powerMetres"/> (0 when the deep space network's power is not recorded: it then links with nothing).</summary>
    public static CommNode Station(string id, string name, bool isHome, Vec3 position, double powerMetres) =>
        new(id, name, true, isHome, position, powerMetres, powerMetres);

    /// <summary>A vessel node.</summary>
    public static CommNode Vessel(string id, string name, Vec3 position, double bestMetres, double relayMetres) =>
        new(id, name, false, false, position, bestMetres, relayMetres);
}

/// <summary>A link that exists: both ends have power, the distance is inside the range and no body is in the way.</summary>
/// <param name="A">Id of one end.</param>
/// <param name="B">Id of the other end.</param>
/// <param name="DistanceMetres">Straight-line distance.</param>
/// <param name="RangeMetres">The link's range, from both ends' powers.</param>
/// <param name="Strength">Signal strength of the link, 0 to 1 (greater than 0).</param>
public sealed record CommLink(string A, string B, double DistanceMetres, double RangeMetres, double Strength);

/// <summary>A pair that is in range but not linked because a body is between its ends.</summary>
/// <param name="A">Id of one end.</param>
/// <param name="B">Id of the other end.</param>
/// <param name="DistanceMetres">Straight-line distance.</param>
/// <param name="RangeMetres">The range the link would have.</param>
/// <param name="BodyId">The blocking body.</param>
/// <param name="BodyName">The blocking body's name.</param>
public sealed record CommBlockedLink(string A, string B, double DistanceMetres, double RangeMetres, int BodyId, string BodyName);

/// <summary>
/// One vessel's best connection to home (commnet step 03): the strongest path to any station through relay nodes.
/// </summary>
/// <param name="NodeId">The vessel node's id.</param>
/// <param name="Connected">True when a path to a station exists.</param>
/// <param name="SignalStrength">The path's strength (0 to 1), 0 when not connected.</param>
/// <param name="Path">Node ids from the vessel to the station, both included; empty when not connected.</param>
/// <param name="PathDistances">The distance of each link of the path.</param>
/// <param name="LinkStrengths">The strength of each link of the path.</param>
/// <param name="BottleneckLink">Index of the weakest link of the path (the first when equal), -1 when not connected.</param>
/// <param name="GroupId">0 for a vessel connected to home; otherwise the number of its local group of linked vessels (a vessel alone is its own group).</param>
/// <param name="BlockedByBodyId">For a vessel not connected, the body that blocks its nearest in-range link (the step 04 report); null otherwise or when none does.</param>
/// <param name="BlockedByBodyName">That body's name.</param>
public sealed record CommConnection(string NodeId, bool Connected, double SignalStrength, IReadOnlyList<string> Path, IReadOnlyList<double> PathDistances,
    IReadOnlyList<double> LinkStrengths, int BottleneckLink, int GroupId, int? BlockedByBodyId, string? BlockedByBodyName)
{
    /// <summary>The number of links on the path.</summary>
    public int Hops => Path.Count > 0 ? Path.Count - 1 : 0;
}

/// <summary>The result of one solve: every vessel's connection, the links that exist and the ones a body blocks.</summary>
public sealed class CommNetSolution
{
    private readonly Dictionary<string, CommConnection> _byId = new();

    /// <summary>The solve's nodes.</summary>
    public IReadOnlyList<CommNode> Nodes { get; }

    /// <summary>Every link that exists.</summary>
    public IReadOnlyList<CommLink> Links { get; }

    /// <summary>Pairs in range that a body blocks.</summary>
    public IReadOnlyList<CommBlockedLink> Blocked { get; }

    /// <summary>The connection of each vessel node, in node order.</summary>
    public IReadOnlyList<CommConnection> Connections { get; }

    /// <summary>The empty solution.</summary>
    public static CommNetSolution Empty { get; } = new(Array.Empty<CommNode>(), Array.Empty<CommLink>(), Array.Empty<CommBlockedLink>(), Array.Empty<CommConnection>());

    /// <summary>A solution over the given parts.</summary>
    public CommNetSolution(IReadOnlyList<CommNode> nodes, IReadOnlyList<CommLink> links, IReadOnlyList<CommBlockedLink> blocked, IReadOnlyList<CommConnection> connections)
    {
        Nodes = nodes;
        Links = links;
        Blocked = blocked;
        Connections = connections;
        foreach (var c in connections)
            _byId[c.NodeId] = c;
    }

    /// <summary>The connection of vessel node <paramref name="nodeId"/>, or null when it is not a vessel node of this solve.</summary>
    public CommConnection? Of(string nodeId) => _byId.TryGetValue(nodeId, out var c) ? c : null;

    /// <summary>The name of node <paramref name="nodeId"/> (the id when unknown).</summary>
    public string NameOf(string nodeId)
    {
        foreach (var n in Nodes)
            if (n.Id == nodeId)
                return n.Name;
        return nodeId;
    }

    /// <summary>How many vessels are connected to home.</summary>
    public int ConnectedCount => Connections.Count(c => c.Connected);

    /// <summary>
    /// The path of <paramref name="nodeId"/> as text: <c>probe -> relay 3 -> home station, 2 hops, signal 62%</c>; or <c>probe: no connection</c> with the blocking body when a body
    /// blocks its nearest link.
    /// </summary>
    public string DescribePath(string nodeId)
    {
        var name = NameOf(nodeId);
        if (Of(nodeId) is not { } c)
            return name + ": not a network node";
        if (!c.Connected)
            return name + ": no connection" + (c.BlockedByBodyName is { } body ? " (blocked by " + body + ")" : "");
        return string.Join(" -> ", c.Path.Select(NameOf)) + ", " + c.Hops.ToString(CultureInfo.InvariantCulture) + (c.Hops == 1 ? " hop" : " hops")
            + ", signal " + (c.SignalStrength * 100.0).ToString("F0", CultureInfo.InvariantCulture) + "%";
    }
}

/// <summary>
/// Remembers which pairs were blocked at the last solve so a link at the limb changes state only after the new state has held for two solves in a row (the step 04 hysteresis).
/// A solve without a memory has none and is a pure function of its input.
/// </summary>
public sealed class OcclusionMemory
{
    private sealed class Entry
    {
        public bool Occluded;
        public int BodyId;
        public string BodyName = "";
        public bool Pending;
        public bool Seen;
    }

    private readonly Dictionary<string, Entry> _entries = new();

    /// <summary>Forgets everything (after a time jump back, a load).</summary>
    public void Clear() => _entries.Clear();

    internal void Begin()
    {
        foreach (var e in _entries.Values)
            e.Seen = false;
    }

    internal (bool Occluded, int BodyId, string BodyName) Resolve(string key, CommOccluder? raw)
    {
        var occluded = raw is not null;
        if (!_entries.TryGetValue(key, out var e))
        {
            e = new Entry { Occluded = occluded, BodyId = raw?.Id ?? 0, BodyName = raw?.Name ?? "" };
            _entries[key] = e;
        }
        else if (e.Occluded == occluded)
        {
            e.Pending = false;
            if (raw is not null)
            {
                e.BodyId = raw.Id;
                e.BodyName = raw.Name;
            }
        }
        else if (e.Pending)
        {
            e.Occluded = occluded;
            e.Pending = false;
            e.BodyId = raw?.Id ?? 0;
            e.BodyName = raw?.Name ?? "";
        }
        else
        {
            e.Pending = true;
        }
        e.Seen = true;
        return (e.Occluded, e.BodyId, e.BodyName);
    }

    internal void End()
    {
        foreach (var key in _entries.Where(kv => !kv.Value.Seen).Select(kv => kv.Key).ToList())
            _entries.Remove(key);
    }
}

/// <summary>
/// The communication network as a pure function (commnet roadmap rule 2, steps 03 and 04): given the nodes and the bodies, which vessels reach a station, by which relay chain and how
/// strongly. No hidden state (an <see cref="OcclusionMemory"/> is passed in when the caller wants the limb hysteresis), deterministic, testable with hand-built geometry.
/// </summary>
public static class CommNetwork
{
    /// <summary>
    /// The powers the two ends of a link use, or (0, 0) when the pair cannot link. <c>[H]</c> (docs/38 section 7): at least one end must be a relay (two vessels with only direct
    /// antennas never link, a vessel reaches a station or a relay); a vessel linking to a station uses its best combined power; two vessels use the relay power at a relay end and the
    /// best power at a non-relay end; a station uses its own power; two stations never link (each is home-connected already).
    /// </summary>
    public static (double A, double B) LinkPowers(CommNode a, CommNode b)
    {
        Guard.ThrowIfNull(a);
        Guard.ThrowIfNull(b);
        if (!a.IsRelay && !b.IsRelay)
            return (0.0, 0.0);
        if (a.IsStation && b.IsStation)
            return (0.0, 0.0);
        return (EndPower(a, b), EndPower(b, a));
    }

    private static double EndPower(CommNode node, CommNode other)
    {
        if (node.IsStation)
            return node.RelayMetres;
        if (other.IsStation)
            return node.BestMetres;
        return node.IsRelay ? node.RelayMetres : node.BestMetres;
    }

    /// <summary>
    /// Solves the network. Links: every pair with power at both ends, a distance inside the range and a clear line of sight. Paths: the strongest path from each vessel to any station,
    /// passing only through relay nodes (a search that settles the strongest node first; with the product rule it is the shortest-path search on <c>-ln s</c>).
    /// </summary>
    /// <param name="nodes">Vessels and stations; ids must be unique.</param>
    /// <param name="bodies">The spheres that block a line of sight (all bodies of the system); may be empty.</param>
    /// <param name="tuning">The <c>[H]</c> table, default <see cref="CommNetTuning.Current"/>.</param>
    /// <param name="memory">The limb hysteresis state, or null for none.</param>
    public static CommNetSolution Solve(IReadOnlyList<CommNode> nodes, IReadOnlyList<CommOccluder> bodies, CommNetTuning? tuning = null, OcclusionMemory? memory = null)
    {
        Guard.ThrowIfNull(nodes);
        Guard.ThrowIfNull(bodies);
        tuning ??= CommNetTuning.Current;
        var curve = tuning.StrengthCurve;
        var rule = tuning.PathRule;
        var margin = tuning.OcclusionMarginMetres;
        var n = nodes.Count;
        var links = new List<CommLink>();
        var blocked = new List<CommBlockedLink>();
        var adjacency = new List<(int To, int Link)>[n];
        for (var i = 0; i < n; i++)
            adjacency[i] = new List<(int, int)>();

        memory?.Begin();
        for (var i = 0; i < n; i++)
        {
            for (var j = i + 1; j < n; j++)
            {
                var (pa, pb) = LinkPowers(nodes[i], nodes[j]);
                var range = LinkMath.RangeMetres(pa, pb);
                if (range <= 0.0)
                    continue;
                var distance = (nodes[i].Position - nodes[j].Position).Magnitude;
                if (distance >= range)
                    continue;
                var raw = Occlusion.BlockingBody(nodes[i].Position, nodes[j].Position, bodies, margin);
                var occluded = raw is not null;
                var bodyId = raw?.Id ?? 0;
                var bodyName = raw?.Name ?? "";
                if (memory is not null)
                    (occluded, bodyId, bodyName) = memory.Resolve(nodes[i].Id + "|" + nodes[j].Id, raw);
                if (occluded)
                {
                    blocked.Add(new CommBlockedLink(nodes[i].Id, nodes[j].Id, distance, range, bodyId, bodyName));
                    continue;
                }
                var strength = LinkMath.Strength(distance, range, curve);
                if (strength <= 0.0)
                    continue;
                links.Add(new CommLink(nodes[i].Id, nodes[j].Id, distance, range, strength));
                adjacency[i].Add((j, links.Count - 1));
                adjacency[j].Add((i, links.Count - 1));
            }
        }
        memory?.End();

        // Strongest path to any station: a search from the stations, each at strength 1, taking the strongest unsettled node each round (the strength never rises along a path).
        const double Tie = 1e-12;
        var best = new double[n];
        var parent = new int[n];
        var parentLink = new int[n];
        var hops = new int[n];
        var settled = new bool[n];
        for (var i = 0; i < n; i++)
        {
            parent[i] = -1;
            parentLink[i] = -1;
            if (nodes[i].IsStation)
                best[i] = 1.0;
        }
        while (true)
        {
            var u = -1;
            for (var i = 0; i < n; i++)
            {
                if (!settled[i] && best[i] > 0.0 && (u < 0 || best[i] > best[u]))
                    u = i;
            }
            if (u < 0)
                break;
            settled[u] = true;
            if (!nodes[u].IsRelay)
                continue; // a vessel without a relay antenna is reached but passes nothing on
            foreach (var (w, li) in adjacency[u])
            {
                if (settled[w] || nodes[w].IsStation)
                    continue;
                var candidate = LinkMath.Extend(best[u], links[li].Strength, rule);
                if (candidate > best[w] + Tie || (System.Math.Abs(candidate - best[w]) <= Tie && candidate > 0.0 && hops[u] + 1 < hops[w]))
                {
                    best[w] = candidate;
                    parent[w] = u;
                    parentLink[w] = li;
                    hops[w] = hops[u] + 1;
                }
            }
        }

        // Vessels that reach no station form local groups through the links among them.
        var local = new int[n];
        for (var i = 0; i < n; i++)
            local[i] = i;
        int Find(int x)
        {
            while (local[x] != x)
                x = local[x] = local[local[x]];
            return x;
        }
        for (var i = 0; i < n; i++)
        {
            if (nodes[i].IsStation || best[i] > 0.0)
                continue;
            foreach (var (w, _) in adjacency[i])
                if (!nodes[w].IsStation && best[w] <= 0.0)
                    local[Find(i)] = Find(w);
        }

        var connections = new List<CommConnection>();
        var groupNumbers = new Dictionary<int, int>();
        for (var i = 0; i < n; i++)
        {
            if (nodes[i].IsStation)
                continue;
            if (best[i] > 0.0)
            {
                var path = new List<string>();
                var distances = new List<double>();
                var strengths = new List<double>();
                for (var at = i; at >= 0; at = parent[at])
                {
                    path.Add(nodes[at].Id);
                    if (parentLink[at] >= 0)
                    {
                        distances.Add(links[parentLink[at]].DistanceMetres);
                        strengths.Add(links[parentLink[at]].Strength);
                    }
                }
                var bottleneck = 0;
                for (var k = 1; k < strengths.Count; k++)
                    if (strengths[k] < strengths[bottleneck])
                        bottleneck = k;
                connections.Add(new CommConnection(nodes[i].Id, true, best[i], path, distances, strengths, strengths.Count > 0 ? bottleneck : -1, 0, null, null));
                continue;
            }
            var root = Find(i);
            if (!groupNumbers.TryGetValue(root, out var group))
                groupNumbers[root] = group = groupNumbers.Count + 1;
            CommBlockedLink? nearest = null;
            foreach (var b in blocked)
            {
                if ((b.A == nodes[i].Id || b.B == nodes[i].Id) && (nearest is null || b.DistanceMetres < nearest.DistanceMetres))
                    nearest = b;
            }
            connections.Add(new CommConnection(nodes[i].Id, false, 0.0, Array.Empty<string>(), Array.Empty<double>(), Array.Empty<double>(), -1, group,
                nearest?.BodyId, nearest?.BodyName));
        }
        return new CommNetSolution(nodes, links, blocked, connections);
    }
}
