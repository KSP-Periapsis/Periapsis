// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.CommNet;

/// <summary>How strong a link is drawn (commnet step 07): the bands are cut at <see cref="CommNetTuning.WeakSignalBelow"/> and <see cref="CommNetTuning.StrongSignalFrom"/>.</summary>
public enum SignalBand
{
    Weak,
    Fair,
    Strong,
}

/// <summary>
/// The signal indicator's arithmetic (commnet step 07): how many of its bars are lit and which band a strength falls in. The bar count and the band cuts are <c>[H]</c> rows of
/// <see cref="CommNetTuning"/> (<c>[VERIFY]</c> against a screenshot of the original).
/// </summary>
public static class SignalDisplay
{
    /// <summary>Lit bars: 0 when not connected, else at least 1 and at most the table's bar count, rising with the strength (a full signal lights every bar).</summary>
    public static int Bars(double strength, bool connected, CommNetTuning? tuning = null)
    {
        tuning ??= CommNetTuning.Current;
        if (!connected)
            return 0;
        var bars = tuning.SignalBars;
        var lit = (int)System.Math.Ceiling(System.Math.Clamp(strength, 0.0, 1.0) * bars - 1e-9);
        return System.Math.Clamp(lit, 1, bars);
    }

    /// <summary>The band of a strength.</summary>
    public static SignalBand Band(double strength, CommNetTuning? tuning = null)
    {
        tuning ??= CommNetTuning.Current;
        if (strength < tuning.WeakSignalBelow)
            return SignalBand.Weak;
        return strength >= tuning.StrongSignalFrom ? SignalBand.Strong : SignalBand.Fair;
    }
}

/// <summary>Which links the map draws (commnet step 07). A setting of the player, not of a game.</summary>
public enum NetworkOverlayMode
{
    /// <summary>No network in the map.</summary>
    Off = 0,

    /// <summary>The active vessel's path home and the links that touch it (the default: no clutter on a large fleet).</summary>
    ActiveVessel = 1,

    /// <summary>Every link of the network.</summary>
    All = 2,

    /// <summary>
    /// Only the one path the active vessel's signal takes home (the solver's chosen path, each hop drawn), nothing else; a vessel with no connection shows the blocked pairs that touch it
    /// instead. The default (plan 880, owner). The value is 3 so a stored 1 or 2 keeps its meaning.
    /// </summary>
    ActivePath = 3,
}

/// <summary>One link as the map draws it.</summary>
/// <param name="A">Id of one end.</param>
/// <param name="B">Id of the other end.</param>
/// <param name="PositionA">The end's position in the common frame, metres.</param>
/// <param name="PositionB">The other end's position.</param>
/// <param name="Strength">The link's strength (0 for a blocked pair).</param>
/// <param name="Band">The colour band.</param>
/// <param name="OnActivePath">The link is one of the active vessel's path home (drawn thicker).</param>
/// <param name="Blocked">The pair is in range but a body is between its ends (drawn dim, for diagnosing).</param>
public readonly record struct OverlayLink(string A, string B, Vec3 PositionA, Vec3 PositionB, double Strength, SignalBand Band, bool OnActivePath, bool Blocked);

/// <summary>One node the map marks: a ground station, or a vessel at the end of a drawn link.</summary>
/// <param name="Id">The node id.</param>
/// <param name="Name">The name.</param>
/// <param name="IsStation">A ground station.</param>
/// <param name="IsHome">The space centre's station.</param>
/// <param name="IsActive">The active vessel.</param>
/// <param name="Position">Position in the common frame, metres.</param>
/// <param name="BodyId">A station's body, -1 for a vessel.</param>
/// <param name="BodyCentre">A station's body centre (a head hides a station on the far side of its body); zero for a vessel.</param>
public readonly record struct OverlayNode(string Id, string Name, bool IsStation, bool IsHome, bool IsActive, Vec3 Position, int BodyId, Vec3 BodyCentre);

/// <summary>
/// What the map draws of the network (commnet step 07): the links to draw with their strength band and whether they are on the active vessel's path home, the nodes to mark and the active
/// vessel's one-line summary. Engine-free and built from a <see cref="CommNetSolution"/> alone, so a hand-built network tests it; the Godot head only projects and draws it.
/// </summary>
public sealed class NetworkOverlayModel
{
    /// <summary>The empty model (the overlay is off, or the network is).</summary>
    public static NetworkOverlayModel Empty { get; } = new(NetworkOverlayMode.Off, Array.Empty<OverlayLink>(), Array.Empty<OverlayNode>(), "");

    /// <summary>The mode this was built for.</summary>
    public NetworkOverlayMode Mode { get; }

    /// <summary>The links to draw.</summary>
    public IReadOnlyList<OverlayLink> Links { get; }

    /// <summary>The nodes to mark.</summary>
    public IReadOnlyList<OverlayNode> Nodes { get; }

    /// <summary>The active vessel's summary ("signal 62 %, path via Relay 3", "no connection"), empty when it is not a node.</summary>
    public string Summary { get; }

    public NetworkOverlayModel(NetworkOverlayMode mode, IReadOnlyList<OverlayLink> links, IReadOnlyList<OverlayNode> nodes, string summary)
    {
        Mode = mode;
        Links = links;
        Nodes = nodes;
        Summary = summary;
    }

    /// <summary>
    /// Builds the model. In <see cref="NetworkOverlayMode.All"/> every link and blocked pair is drawn; in <see cref="NetworkOverlayMode.ActiveVessel"/> the links of the active vessel's path
    /// home and every link or blocked pair that touches the active vessel (all of them are in the model's <c>OnActivePath</c> flag when on the path). Stations are always marked.
    /// </summary>
    /// <param name="solution">The solve.</param>
    /// <param name="activeNodeId">The active vessel's node id, or null.</param>
    /// <param name="mode">Which links to draw.</param>
    /// <param name="stationBodies">For a station node id, its body id and body centre (for the head's far-side test); a station without an entry has body -1.</param>
    /// <param name="tuning">The table for the bands; default <see cref="CommNetTuning.Current"/>.</param>
    public static NetworkOverlayModel Build(CommNetSolution solution, string? activeNodeId, NetworkOverlayMode mode,
        IReadOnlyDictionary<string, (int BodyId, Vec3 BodyCentre)>? stationBodies = null, CommNetTuning? tuning = null)
    {
        Guard.ThrowIfNull(solution);
        if (mode == NetworkOverlayMode.Off)
            return Empty;
        tuning ??= CommNetTuning.Current;
        var byId = new Dictionary<string, CommNode>(StringComparer.Ordinal);
        foreach (var node in solution.Nodes)
            byId[node.Id] = node;
        var pathEdges = new HashSet<(string, string)>();
        var connection = activeNodeId is null ? null : solution.Of(activeNodeId);
        if (connection is { Connected: true })
        {
            for (var i = 0; i + 1 < connection.Path.Count; i++)
                pathEdges.Add(Edge(connection.Path[i], connection.Path[i + 1]));
        }
        var links = new List<OverlayLink>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in solution.Links)
        {
            var onPath = pathEdges.Contains(Edge(link.A, link.B));
            var touches = activeNodeId is not null && (link.A == activeNodeId || link.B == activeNodeId);
            if (mode == NetworkOverlayMode.ActiveVessel && !onPath && !touches)
                continue;
            if (mode == NetworkOverlayMode.ActivePath && !onPath)
                continue;
            if (!byId.TryGetValue(link.A, out var a) || !byId.TryGetValue(link.B, out var b))
                continue;
            links.Add(new OverlayLink(link.A, link.B, a.Position, b.Position, link.Strength, SignalDisplay.Band(link.Strength, tuning), onPath, false));
            used.Add(link.A);
            used.Add(link.B);
        }
        foreach (var blocked in solution.Blocked)
        {
            var touches = activeNodeId is not null && (blocked.A == activeNodeId || blocked.B == activeNodeId);
            if (mode == NetworkOverlayMode.ActiveVessel && !touches)
                continue;
            if (mode == NetworkOverlayMode.ActivePath && (!touches || pathEdges.Count > 0))
                continue;
            if (!byId.TryGetValue(blocked.A, out var a) || !byId.TryGetValue(blocked.B, out var b))
                continue;
            links.Add(new OverlayLink(blocked.A, blocked.B, a.Position, b.Position, 0.0, SignalBand.Weak, false, true));
            used.Add(blocked.A);
            used.Add(blocked.B);
        }
        var nodes = new List<OverlayNode>();
        foreach (var node in solution.Nodes)
        {
            var isActive = node.Id == activeNodeId;
            if (!node.IsStation && !isActive && !used.Contains(node.Id))
                continue;
            var body = -1;
            var centre = Vec3.Zero;
            if (node.IsStation && stationBodies is not null && stationBodies.TryGetValue(node.Id, out var found))
                (body, centre) = found;
            nodes.Add(new OverlayNode(node.Id, node.Name, node.IsStation, node.IsHome, isActive, node.Position, body, centre));
        }
        return new NetworkOverlayModel(mode, links, nodes, activeNodeId is null ? "" : Summarise(solution, activeNodeId));
    }

    /// <summary>
    /// The same model with every position taken from <paramref name="position"/> (a node's current place; null keeps the solved one) and every station's body centre from
    /// <paramref name="bodyCentre"/>. The solve is up to a game second old and a vessel in orbit moves several kilometres in that time, so the map draws the links from the live positions.
    /// </summary>
    public NetworkOverlayModel Reposition(Func<string, Vec3?> position, Func<int, Vec3?> bodyCentre)
    {
        var live = new Dictionary<string, Vec3>(StringComparer.Ordinal);
        foreach (var node in Nodes)
            live[node.Id] = position(node.Id) ?? node.Position;
        Vec3 Of(string id, Vec3 solved) => live.TryGetValue(id, out var p) ? p : position(id) ?? solved;
        var links = Links.Select(l => l with { PositionA = Of(l.A, l.PositionA), PositionB = Of(l.B, l.PositionB) }).ToList();
        var nodes = Nodes.Select(n => n with { Position = live[n.Id], BodyCentre = n.IsStation && n.BodyId >= 0 ? bodyCentre(n.BodyId) ?? n.BodyCentre : n.BodyCentre }).ToList();
        return new NetworkOverlayModel(Mode, links, nodes, Summary);
    }

    /// <summary>The one-line state of a vessel: "signal 62 %, path via Relay 3", "signal 62 %, direct to Home" or "no connection (blocked by Body)".</summary>
    public static string Summarise(CommNetSolution solution, string nodeId)
    {
        if (solution.Of(nodeId) is not { } c)
            return "";
        if (!c.Connected)
            return "no connection" + (c.BlockedByBodyName is { } body ? " (blocked by " + body + ")" : "");
        var text = "signal " + (c.SignalStrength * 100.0).ToString("F0", CultureInfo.InvariantCulture) + " %";
        if (c.Path.Count > 2)
            text += ", path via " + string.Join(", ", c.Path.Skip(1).Take(c.Path.Count - 2).Select(solution.NameOf));
        else if (c.Path.Count == 2)
            text += ", direct to " + solution.NameOf(c.Path[1]);
        return text;
    }

    private static (string, string) Edge(string a, string b) => string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);
}
