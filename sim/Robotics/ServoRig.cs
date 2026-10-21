// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Robotics;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Robotics;

/// <summary>One servo of a vessel and the parts its moving side carries (plan 432, robotics step 4).</summary>
/// <param name="ServoId">The servo part's instance id.</param>
/// <param name="ServoIndex">Its index in the part list the rig was built for.</param>
/// <param name="Moving">The indices of the parts that move with its link: everything connected to the servo through its moving side only.</param>
/// <param name="Locked">The joint is held rigid: a loop joins its two sides (a strut or another servo across it), or two servos each carry the other.</param>
public sealed record ServoLink(string ServoId, int ServoIndex, IReadOnlyList<int> Moving, bool Locked);

/// <summary>
/// Which parts each servo of a vessel carries, and how a change of coordinate poses them (plan 432, robotics step 4). Built from a part list: the graph of attach links (parent, <c>AttachLinks</c> both ways, and rigid
/// struts), with each servo taken out: its neighbours fall into the parts on its moving side (a stack part mated at one of its <c>servoAttachNodes</c>, a surface part nearer the moving meshes than the fixed ones) and the rest,
/// and each side's component of the remaining graph is what moves or stays. A component reached from both sides is a loop and locks the joint (roadmap section 3: tree-shaped crafts only). The fixed side keeps its pose; the
/// whole vessel is one rigid body, so the centre of mass moves under the parts and the session shifts the vessel to keep it where it was.
/// </summary>
public sealed class ServoRig
{
    /// <summary>The servo parts' stack contact tolerance: a mated pair of nodes is this close (metres, <c>[H]</c> our choice; the editor snaps them exactly).</summary>
    public const double NodeMatchMetres = 0.2;

    private readonly List<ServoLink> _links;
    private readonly Dictionary<string, int> _byId;

    private ServoRig(List<ServoLink> links)
    {
        _links = links;
        _byId = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < links.Count; i++)
            _byId[links[i].ServoId] = i;
    }

    /// <summary>No servo.</summary>
    public static readonly ServoRig Empty = new(new List<ServoLink>());

    /// <summary>The servos of the vessel, the ones that carry the most first (the order a re-pose applies them in, so a servo that sits on another's link is posed after it).</summary>
    public IReadOnlyList<ServoLink> Links => _links;

    public bool HasServos => _links.Count > 0;

    /// <summary>The link of a servo part, or false.</summary>
    public bool TryGet(string servoId, out ServoLink link)
    {
        if (_byId.TryGetValue(servoId, out var i))
        {
            link = _links[i];
            return true;
        }
        link = null!;
        return false;
    }

    /// <summary>
    /// Builds the rig of <paramref name="parts"/> with the servos at <paramref name="coordinates"/> (by servo part id; a servo not named is at its authored coordinate): a part's side is read against the moving side
    /// where it is now.
    /// </summary>
    public static ServoRig Build(IReadOnlyList<CraftAssemblyPart> parts, ServoCatalogue catalogue, IReadOnlyDictionary<string, double>? coordinates = null)
    {
        Guard.ThrowIfNull(parts);
        Guard.ThrowIfNull(catalogue);
        if (!catalogue.HasServos || parts.Count == 0)
            return Empty;
        var servoIndices = new List<int>();
        for (var i = 0; i < parts.Count; i++)
        {
            if (catalogue.IsServo(parts[i].PartName))
                servoIndices.Add(i);
        }
        if (servoIndices.Count == 0)
            return Empty;

        var index = new Dictionary<string, int>(parts.Count, StringComparer.Ordinal);
        for (var i = 0; i < parts.Count; i++)
            index[parts[i].PartInstanceId] = i;
        var adjacency = BuildAdjacency(parts, index);

        var links = new List<ServoLink>();
        foreach (var s in servoIndices)
        {
            catalogue.TryGet(parts[s].PartName, out var servoPart);
            var coordinate = coordinates is not null && coordinates.TryGetValue(parts[s].PartInstanceId, out var c) ? c : servoPart.Spec.AuthoredCoordinate;
            links.Add(LinkOf(parts, s, adjacency, catalogue, servoPart, coordinate));
        }

        // A servo carried by another servo's link while that one is carried by it: neither can say which is fixed.
        var movingSets = links.Select(l => new HashSet<int>(l.Moving)).ToList();
        var locked = links.Select(l => l.Locked).ToArray();
        for (var a = 0; a < links.Count; a++)
        {
            for (var b = a + 1; b < links.Count; b++)
            {
                if (movingSets[a].Contains(links[b].ServoIndex) && movingSets[b].Contains(links[a].ServoIndex))
                    locked[a] = locked[b] = true;
            }
        }
        var result = new List<ServoLink>(links.Count);
        for (var i = 0; i < links.Count; i++)
            result.Add(links[i] with { Locked = locked[i] });
        // Descending size: a servo inside another's moving side comes after it. Stable by part index.
        result = result.OrderByDescending(l => l.Moving.Count).ThenBy(l => l.ServoIndex).ToList();
        return new ServoRig(result);
    }

    /// <summary>
    /// plan 458 (robotics step 6): the rig of the rotors and rotor engines of <paramref name="parts"/>, found the way a servo's moving side is: what hangs on a rotor's moving side (its blades, surface-mounted on the
    /// rotor's mesh, and anything stacked on its moving nodes) is what spins with it. A rotor is never re-posed (the blades are averaged over their revolution, not turned), so only <see cref="ServoLink.Moving"/> and
    /// <see cref="ServoLink.Locked"/> (a loop joins both sides: the rotor is braked) are used. In part order.
    /// </summary>
    public static ServoRig BuildRotors(IReadOnlyList<CraftAssemblyPart> parts, ServoCatalogue catalogue)
    {
        Guard.ThrowIfNull(parts);
        Guard.ThrowIfNull(catalogue);
        if (!catalogue.HasRotors || parts.Count == 0)
            return Empty;
        var rotorIndices = new List<int>();
        for (var i = 0; i < parts.Count; i++)
        {
            if (catalogue.IsRotor(parts[i].PartName))
                rotorIndices.Add(i);
        }
        if (rotorIndices.Count == 0)
            return Empty;
        var index = new Dictionary<string, int>(parts.Count, StringComparer.Ordinal);
        for (var i = 0; i < parts.Count; i++)
            index[parts[i].PartInstanceId] = i;
        var adjacency = BuildAdjacency(parts, index);
        var links = new List<ServoLink>(rotorIndices.Count);
        foreach (var s in rotorIndices)
        {
            catalogue.TryGetRotor(parts[s].PartName, out var rotorPart);
            links.Add(LinkOf(parts, s, adjacency, catalogue, rotorPart, rotorPart.Spec.AuthoredCoordinate));
        }
        return new ServoRig(links);
    }

    /// <summary>
    /// The part list posed at <paramref name="to"/> from the one posed at <paramref name="from"/> (servo part id to coordinate; a servo missing from either is left where it is). Each servo that moved turns or slides its
    /// moving side about its joint as it stands after the servos before it, so nested servos compose. Returns <paramref name="parts"/> itself when no servo moved by more than its pose tolerance, else a new list with the
    /// same parts in the same order (and the same lineage for the caches that do not read poses or masses).
    /// </summary>
    public IReadOnlyList<CraftAssemblyPart> Repose(
        IReadOnlyList<CraftAssemblyPart> parts,
        ServoCatalogue catalogue,
        IReadOnlyDictionary<string, double> from,
        IReadOnlyDictionary<string, double> to,
        bool ignoreTolerance = false)
    {
        PartBlockList.Builder? work = null;
        foreach (var link in _links)
        {
            if (link.Locked || link.ServoIndex >= parts.Count || !from.TryGetValue(link.ServoId, out var was) || !to.TryGetValue(link.ServoId, out var now))
                continue;
            if (!catalogue.TryGet(parts[link.ServoIndex].PartName, out var servoPart))
                continue;
            if (System.Math.Abs(now - was) <= (ignoreTolerance ? 1e-12 : ServoMotion.PoseTolerance(servoPart.Spec)))
                continue;
            // Plan 476: a list in blocks shares the blocks no servo touches, so the list this makes copies the blocks of the parts that moved and not the 170 KiB of the craft.
            work ??= new PartBlockList.Builder(parts);
            var delta = ServoPose.Delta(servoPart.Spec, was, now);
            var (pivot, axis) = ServoPose.JointInFrame(work[link.ServoIndex].LocalPose, servoPart.Geometry);
            foreach (var m in link.Moving)
            {
                var p = work[m];
                work[m] = p with { LocalPose = ServoPose.Carry(p.LocalPose, pivot, axis, servoPart.Spec.IsLinear, delta) };
            }
        }
        if (work is null)
            return parts;
        var made = work.Build();
        PartListLineage.DerivedByMass(made, parts);
        return made;
    }

    /// <summary>The coordinates the poses of <paramref name="parts"/> stand at, by servo part id, for every servo of the rig: the one the caller gives, else the authored coordinate.</summary>
    public IReadOnlyDictionary<string, double> CoordinatesOr(IReadOnlyDictionary<string, double>? known, ServoCatalogue catalogue, IReadOnlyList<CraftAssemblyPart> parts)
    {
        var map = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var link in _links)
        {
            if (known is not null && known.TryGetValue(link.ServoId, out var c))
                map[link.ServoId] = c;
            else if (link.ServoIndex < parts.Count && catalogue.TryGet(parts[link.ServoIndex].PartName, out var servoPart))
                map[link.ServoId] = servoPart.Spec.AuthoredCoordinate;
        }
        return map;
    }

    private static List<int>[] BuildAdjacency(IReadOnlyList<CraftAssemblyPart> parts, Dictionary<string, int> index)
    {
        var adjacency = new List<int>[parts.Count];
        for (var i = 0; i < parts.Count; i++)
            adjacency[i] = new List<int>();
        void Edge(int a, int b)
        {
            if (a == b || adjacency[a].Contains(b))
                return;
            adjacency[a].Add(b);
            adjacency[b].Add(a);
        }
        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            if (p.ParentInstanceId is { } parent && index.TryGetValue(parent, out var pj))
                Edge(i, pj);
            if (p.AttachLinks is { } attach)
            {
                foreach (var link in attach)
                {
                    if (index.TryGetValue(link.OtherInstanceId, out var j))
                        Edge(i, j);
                }
            }
            // A strut is a rigid brace between its two ends; a fuel line is a hose and carries no load.
            if (p.StrutTargetInstanceId is { } strut && index.TryGetValue(strut, out var sj))
                Edge(i, sj);
        }
        return adjacency;
    }

    private static ServoLink LinkOf(IReadOnlyList<CraftAssemblyPart> parts, int s, List<int>[] adjacency, ServoCatalogue catalogue, ServoPart servoPart, double coordinate)
    {
        var servo = parts[s];
        var spec = servoPart.Spec;
        var servoPose = servo.LocalPose;
        var (pivotWorld, axisWorld) = ServoPose.JointInFrame(servoPose, servoPart.Geometry);
        var deltaNow = ServoPose.Delta(spec, spec.AuthoredCoordinate, coordinate);
        var movingKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in spec.ServoAttachNodes)
            movingKeys.Add("node_stack_" + name);
        var servoNodes = servoPart.Definition.GetAttachmentNodes().Where(n => AttachmentNodeIsStack(n.Key)).ToList();

        var component = new int[parts.Count];
        Array.Fill(component, -1);
        var nextComponent = 0;
        var moving = new HashSet<int>();
        var fixedSide = new HashSet<int>();
        foreach (var n in adjacency[s])
        {
            if (component[n] < 0)
            {
                var id = nextComponent++;
                var queue = new Queue<int>();
                queue.Enqueue(n);
                component[n] = id;
                while (queue.Count > 0)
                {
                    var at = queue.Dequeue();
                    foreach (var next in adjacency[at])
                    {
                        if (next == s || component[next] >= 0)
                            continue;
                        component[next] = id;
                        queue.Enqueue(next);
                    }
                }
            }
            var movingSide = IsMovingSide(parts[n], servoPose, servoPart, servoNodes, movingKeys, pivotWorld, axisWorld, deltaNow, catalogue);
            (movingSide ? moving : fixedSide).Add(component[n]);
        }

        var loop = moving.Overlaps(fixedSide);
        var carried = new List<int>();
        if (!loop)
        {
            for (var i = 0; i < parts.Count; i++)
            {
                if (i != s && component[i] >= 0 && moving.Contains(component[i]))
                    carried.Add(i);
            }
        }
        return new ServoLink(servo.PartInstanceId, s, carried, loop);
    }

    private static bool AttachmentNodeIsStack(string key) => key.StartsWith("node_stack_", StringComparison.Ordinal);

    private static bool IsMovingSide(
        CraftAssemblyPart neighbour,
        Pose servoPose,
        ServoPart servoPart,
        List<Periapsis.Data.Parts.AttachmentNode> servoNodes,
        HashSet<string> movingKeys,
        Vec3 pivotWorld,
        Vec3 axisWorld,
        double deltaNow,
        ServoCatalogue catalogue)
    {
        var spec = servoPart.Spec;
        // 1. A stack part: the servo node it is mated at says which side it is on. Moving nodes stand where the joint carried them.
        if (catalogue.Definitions.TryGetValue(neighbour.PartName, out var neighbourDefinition))
        {
            var bestDistance = double.MaxValue;
            var bestMoving = false;
            foreach (var a in servoNodes)
            {
                var onServo = servoPose.TransformPoint(new Vec3(a.PosX, a.PosY, a.PosZ));
                var isMoving = movingKeys.Contains(a.Key);
                if (isMoving)
                    onServo = ServoPose.Carry(new Pose(onServo, Quat.Identity), pivotWorld, axisWorld, spec.IsLinear, deltaNow).Position;
                foreach (var b in neighbourDefinition.GetAttachmentNodes())
                {
                    if (!AttachmentNodeIsStack(b.Key))
                        continue;
                    var onNeighbour = neighbour.LocalPose.TransformPoint(new Vec3(b.PosX, b.PosY, b.PosZ));
                    var d = (onServo - onNeighbour).Magnitude;
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        bestMoving = isMoving;
                    }
                }
            }
            if (bestDistance < NodeMatchMetres)
                return bestMoving;
        }

        // 2a. A rotor has no fixed meshes to measure against (its model has no base transform, plan 458): a surface part or a part that matches no node is on the moving side when it stands above the pivot along the axis
        // (a blade is surface-mounted on the rotor's mesh above its base; what hangs below is the base).
        if (spec.Kind == RoboticKind.Rotor)
            return Vec3.Dot(neighbour.LocalPose.Position - pivotWorld, axisWorld) > 0.0;

        // 2. A surface part (or one that matches no node): nearer the moving meshes, as they stand now, than the fixed ones.
        var local = servoPose.Inverse.TransformPoint(neighbour.LocalPose.Position);
        var geometry = servoPart.Geometry;
        var localPivot = new Vec3(geometry.Pivot.X, geometry.Pivot.Y, geometry.Pivot.Z);
        var localAxis = new Vec3(geometry.Axis.X, geometry.Axis.Y, geometry.Axis.Z).Normalized;
        // The moving meshes are modelled at the authored coordinate; take the neighbour back there to measure.
        var atAuthored = ServoPose.Carry(new Pose(local, Quat.Identity), localPivot, localAxis, spec.IsLinear, -deltaNow).Position;
        var movingDistance = geometry.Distances(new RoboticVector(atAuthored.X, atAuthored.Y, atAuthored.Z)).Moving;
        var fixedDistance = geometry.Distances(new RoboticVector(local.X, local.Y, local.Z)).Fixed;
        return movingDistance < fixedDistance;
    }
}
