// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Short-range attractive force between facing docking ports. Synthetic acquire
/// numbers (not decoded stock <c>acquireForce</c> — those keys are absent from
/// the current part files); range is a couple of metres so the last bit of an
/// approach does not have to be flown by hand.
/// </summary>
public static class DockingMagnet
{
    public const double AcquireRangeMetres = 2.5;
    public const double CaptureRangeMetres = 1.0;
    public const double AcquireForceNewtons = 600.0;
    public const double MinForwardDot = 0.5;

    public readonly record struct Port(Vec3 BodyPosition, Vec3 BodyOut, string? PartInstanceId = null);

    /// <summary>
    /// A docking port's latch limits (plan 1422): read from its <c>ModuleDockingNode</c> keys, <c>captureRange</c>, <c>captureMinFwdDot</c> and <c>captureMaxRvel</c>.
    /// The stock port files carry none of them and no public source available here gives a default, so absent ones are <see cref="Default"/>: a latch limit of 5 degrees
    /// (<c>cos 5° = 0.9962</c>, owner's design choice 2026-11-02: "it is a game after all") and 1 m/s, with the capture range the magnet already had. The roll is not checked.
    /// </summary>
    public readonly record struct LatchSpec(double CaptureRangeMetres, double MinFacingDot, double MaxRelativeSpeed)
    {
        public static readonly LatchSpec Default = new(DockingMagnet.CaptureRangeMetres, System.Math.Cos(5.0 * System.Math.PI / 180.0), 1.0);

        /// <summary>The spec the part's <c>ModuleDockingNode</c> says, absent keys from <see cref="Default"/>; null when the part has none.</summary>
        public static LatchSpec? FromPart(Periapsis.Data.Parts.PartDefinition def)
        {
            foreach (var node in def.SourceNode.Nodes)
            {
                if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                    continue;
                var names = node.GetValues("name");
                if (names.Count == 0 || !string.Equals(names[0].Trim(), "ModuleDockingNode", StringComparison.Ordinal))
                    continue;
                return new LatchSpec(
                    Read(node, "captureRange", Default.CaptureRangeMetres),
                    Read(node, "captureMinFwdDot", Default.MinFacingDot),
                    Read(node, "captureMaxRvel", Default.MaxRelativeSpeed));
            }
            return null;
        }

        private static double Read(Periapsis.Data.Config.ConfigNode node, string key, double fallback)
        {
            var values = node.GetValues(key);
            return values.Count > 0
                && double.TryParse(values[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
                && !double.IsNaN(v) && !double.IsInfinity(v)
                ? v
                : fallback;
        }

        /// <summary>The stricter of two ports' limits (a pair latches only when both would).</summary>
        public static LatchSpec Stricter(in LatchSpec a, in LatchSpec b) => new(
            System.Math.Min(a.CaptureRangeMetres, b.CaptureRangeMetres),
            System.Math.Max(a.MinFacingDot, b.MinFacingDot),
            System.Math.Min(a.MaxRelativeSpeed, b.MaxRelativeSpeed));
    }

    /// <summary>
    /// The latch test (plan 1422): within the capture range, faces aligned (each port's axis against the other's, cosine at least <c>MinFacingDot</c>) and the relative speed under the limit.
    /// Outside that the magnet still pulls but nothing latches.
    /// </summary>
    public static bool CanLatch(in LatchSpec spec, double distance, Vec3 outA, Vec3 outB, Vec3 relativeVelocity) =>
        distance <= spec.CaptureRangeMetres
        && Vec3.Dot(outA.Normalized, outB.Normalized * -1.0) >= spec.MinFacingDot
        && relativeVelocity.Magnitude <= spec.MaxRelativeSpeed;

    /// <summary>A docking port's node in the part's own frame (plan 1410): where the mating face stands (metres from the part origin) and the unit axis it faces out along. See <c>DockingNodeData</c>.</summary>
    public readonly record struct DockNode(Vec3 Position, Vec3 Axis)
    {
        /// <summary>The node of a part that has none on record: its origin, facing along the part's +Y (the stack axis; what every port was assumed to be before plan 1410).</summary>
        public static readonly DockNode Default = new(Vec3.Zero, Vec3.UnitY);
    }

    /// <summary>
    /// The docking ports of <paramref name="parts"/>, each at its docking node (plan 1410): <paramref name="nodeOf"/> gives the node in the part's own frame by part name (null or a missing name:
    /// <see cref="DockNode.Default"/>), carried to the assembly frame with the part's flip (plan 638) and pose. Two docked ports meet node to node, not origin to origin.
    /// </summary>
    public static IReadOnlyList<Port> PortsOn(IReadOnlyList<CraftAssemblyPart>? parts, Func<string, DockNode?>? nodeOf = null)
    {
        if (parts is null || parts.Count == 0)
            return Array.Empty<Port>();

        var com = CraftAssembly.ComputeCom(parts);
        var ports = new List<Port>();
        foreach (var part in parts)
        {
            if (!IsDockingPort(part.PartName))
                continue;
            // Stock stack node_stack_top is +Y in part space; identity rot → assembly +Y → body +Z.
            var node = nodeOf?.Invoke(part.PartName) ?? DockNode.Default;
            var assemblyArm = part.LocalPose.Position - com + part.LocalPose.Rotation.Rotate(part.Flipped(node.Position));
            var bodyPos = CraftAssembly.AssemblyToBodyPosition(assemblyArm);
            var assemblyOut = part.LocalPose.Rotation.Rotate(part.Flipped(node.Axis));
            var bodyOut = CraftAssembly.AssemblyToBodyPosition(assemblyOut);
            if (bodyOut.SqrMagnitude < 1e-18)
                bodyOut = Vec3.UnitZ;
            ports.Add(new Port(bodyPos, bodyOut.Normalized, part.PartInstanceId));
        }

        return ports;
    }

    public static bool IsDockingPort(string? partName) =>
        partName is not null &&
        partName.Contains("dockingPort", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Best facing pair within <paramref name="maxRange"/> metres. Magnet callers pass
    /// <see cref="AcquireRangeMetres"/>; dock merge passes a wider cap so capture still
    /// snaps when rails lag the live physics positions.
    /// </summary>
    public static bool TryBestPair(
        IReadOnlyList<Port> portsA,
        Quat attA,
        Vec3 worldPosA,
        IReadOnlyList<Port> portsB,
        Quat attB,
        Vec3 worldPosB,
        out Vec3 fromAtoB,
        out double distance) =>
        TryBestPair(portsA, attA, worldPosA, portsB, attB, worldPosB,
            out fromAtoB, out distance, out _, out _);

    public static bool TryBestPair(
        IReadOnlyList<Port> portsA,
        Quat attA,
        Vec3 worldPosA,
        IReadOnlyList<Port> portsB,
        Quat attB,
        Vec3 worldPosB,
        out Vec3 fromAtoB,
        out double distance,
        out Port portA,
        out Port portB,
        double maxRange = AcquireRangeMetres)
    {
        fromAtoB = Vec3.Zero;
        distance = 0;
        portA = default;
        portB = default;
        if (maxRange <= 0)
            maxRange = AcquireRangeMetres;
        var best = maxRange + 1.0;
        var found = false;

        foreach (var a in portsA)
        {
            var worldA = worldPosA + attA.Rotate(a.BodyPosition);
            var outA = attA.Rotate(a.BodyOut);
            foreach (var b in portsB)
            {
                var worldB = worldPosB + attB.Rotate(b.BodyPosition);
                var outB = attB.Rotate(b.BodyOut);
                var delta = worldB - worldA;
                var dist = delta.Magnitude;
                if (dist > maxRange)
                    continue;
                var hat = dist > 1e-9 ? delta / dist : outA;
                if (Vec3.Dot(outA, hat) < MinForwardDot)
                    continue;
                if (Vec3.Dot(outB, hat * -1.0) < MinForwardDot)
                    continue;
                if (dist < best)
                {
                    best = dist;
                    fromAtoB = delta;
                    distance = dist;
                    portA = a;
                    portB = b;
                    found = true;
                }
            }
        }

        return found;
    }

    public static Vec3 AttractiveForceOnA(Vec3 fromAtoB, double distance)
    {
        if (distance <= 0 || distance >= AcquireRangeMetres)
            return Vec3.Zero;
        var scale = 1.0 - distance / AcquireRangeMetres;
        return fromAtoB.Normalized * (AcquireForceNewtons * scale);
    }

    /// <summary>
    /// Re-express <paramref name="target"/>'s assembly parts in the host's assembly frame
    /// so the two crafts keep their world geometry. A facing port pair is always
    /// snapped together on merge (the magnet's 2.5 m acquire cap is not used here —
    /// dock is allowed out to the session gate, and rails can lag live physics).
    /// </summary>
    public static IReadOnlyList<CraftAssemblyPart>? MergeTargetIntoHost(
        IReadOnlyList<CraftAssemblyPart>? host,
        Quat hostAttitude,
        Vec3 hostWorldCom,
        IReadOnlyList<CraftAssemblyPart>? target,
        Quat targetAttitude,
        Vec3 targetWorldCom) =>
        MergeTargetIntoHost(host, hostAttitude, hostWorldCom, target, targetAttitude, targetWorldCom,
            out _, out _);

    /// <summary>
    /// Same merge, also reporting the two ports it joined (plan 094): <paramref name="hostPortId"/> is the host's
    /// port part id, <paramref name="targetPortId"/> the id the target's port has in the merged list (after any
    /// <c>#dock</c> rename). Both are null when no facing pair was snapped.
    /// </summary>
    public static IReadOnlyList<CraftAssemblyPart>? MergeTargetIntoHost(
        IReadOnlyList<CraftAssemblyPart>? host,
        Quat hostAttitude,
        Vec3 hostWorldCom,
        IReadOnlyList<CraftAssemblyPart>? target,
        Quat targetAttitude,
        Vec3 targetWorldCom,
        out string? hostPortId,
        out string? targetPortId,
        string? grappleHostPartId = null,
        string? grappleTargetPartId = null,
        Func<string, DockNode?>? nodeOf = null) // plan 1410: each docking port's node in its part's frame (PortsOn); the snap joins node to node
    {
        hostPortId = null;
        targetPortId = null;
        if (host is null || host.Count == 0)
            return target;
        if (target is null || target.Count == 0)
            return host;

        // Plan 606: a grapple joins two named parts where they touch. Nothing is re-posed (the claw holds the
        // target where it is); only the tree is re-rooted, so the joint is an edge a release can cut.
        var grapple = grappleHostPartId is not null && grappleTargetPartId is not null;

        // Snap any facing pair inside the dock proximity gate (20 m), not just magnet
        // acquire range. Otherwise a successful Enter/auto-capture with stale rails
        // leaves the ships 10+ m apart, the combined CoM jumps to the midpoint, and
        // the chase camera hides the host craft behind the viewer.
        var portA = default(Port);
        var portB = default(Port);
        var snap = !grapple && TryBestPair(
            PortsOn(host, nodeOf), hostAttitude, hostWorldCom,
            PortsOn(target, nodeOf), targetAttitude, targetWorldCom,
            out _, out _, out portA, out portB,
            maxRange: 50.0);
        if (grapple)
        {
            portA = new Port(Vec3.Zero, Vec3.UnitZ, grappleHostPartId);
            portB = new Port(Vec3.Zero, Vec3.UnitZ, grappleTargetPartId);
        }

        Quat snapR;
        Vec3 pivotFrom;
        Vec3 pivotTo;
        if (snap)
        {
            var outA = hostAttitude.Rotate(portA.BodyOut);
            var outB = targetAttitude.Rotate(portB.BodyOut);
            snapR = RotationFromTo(outB, outA * -1.0);
            pivotFrom = targetWorldCom + targetAttitude.Rotate(portB.BodyPosition);
            pivotTo = hostWorldCom + hostAttitude.Rotate(portA.BodyPosition);
        }
        else
        {
            snapR = Quat.Identity;
            pivotFrom = targetWorldCom;
            pivotTo = targetWorldCom;
        }

        var hostCom = CraftAssembly.ComputeCom(host);
        var targetCom = CraftAssembly.ComputeCom(target);
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var h in host)
            usedIds.Add(h.PartInstanceId);

        var merged = new List<CraftAssemblyPart>(host.Count + target.Count);
        merged.AddRange(host);

        // Ids first, so parent links can be remapped through the "#dock" renames.
        var newIdByOld = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in target)
        {
            var id = part.PartInstanceId;
            if (!usedIds.Add(id))
            {
                id += "#dock";
                var n = 2;
                while (!usedIds.Add(id))
                {
                    id = part.PartInstanceId + "#dock" + n;
                    n++;
                }
            }
            newIdByOld[part.PartInstanceId] = id;
        }

        // Keep the target's tree, re-rooted at its captured port, and hang that port off the host
        // port (plan 072b), so the docked joint is a real edge "undock here" can cut. Without a
        // snapped pair the target's root stays parentless, as before.
        var parentByNewId = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var part in target)
        {
            var newId = newIdByOld[part.PartInstanceId];
            parentByNewId[newId] = part.ParentInstanceId is { } pid && newIdByOld.TryGetValue(pid, out var np) ? np : null;
        }
        if ((snap || grapple) && portA.PartInstanceId is { } joinedHostPort
            && portB.PartInstanceId is { } targetPortOld
            && newIdByOld.TryGetValue(targetPortOld, out var cur))
        {
            hostPortId = joinedHostPort;
            targetPortId = cur;
            string? carry = joinedHostPort;
            var guard = target.Count + 1;
            while (cur is not null && guard-- > 0)
            {
                var oldParent = parentByNewId[cur];
                parentByNewId[cur] = carry;
                carry = cur;
                cur = oldParent!;
            }
        }

        foreach (var part in target)
        {
            var bodyPos = CraftAssembly.AssemblyToBodyPosition(part.LocalPose.Position - targetCom);
            var bodyRot = CraftAssembly.AssemblyToBodyOrientation(part.LocalPose.Rotation);
            var worldPos = targetWorldCom + targetAttitude.Rotate(bodyPos);
            var worldRot = (targetAttitude * bodyRot).Normalized;
            if (snap)
            {
                worldPos = pivotTo + snapR.Rotate(worldPos - pivotFrom);
                worldRot = (snapR * worldRot).Normalized;
            }

            var hostBodyPos = hostAttitude.Inverse.Rotate(worldPos - hostWorldCom);
            var hostBodyRot = (hostAttitude.Inverse * worldRot).Normalized;
            var asmPos = CraftAssembly.BodyToAssemblyPosition(hostBodyPos) + hostCom;
            var asmRot = CraftAssembly.BodyToAssemblyOrientation(hostBodyRot);
            var id = newIdByOld[part.PartInstanceId];

            merged.Add(new CraftAssemblyPart(
                id,
                part.PartName,
                new Pose(asmPos, asmRot),
                part.MassKg,
                part.Stage,
                part.AftExtentBelowOrigin,
                ParentInstanceId: parentByNewId[id],
                // Keep a fuel line's target through the "#dock" renames (plan 084).
                FuelLineTargetInstanceId: part.FuelLineTargetInstanceId is { } ft && newIdByOld.TryGetValue(ft, out var nt)
                    ? nt
                    : null,
                Fairing: part.Fairing,
                LinkedMesh: part.LinkedMesh,
                CoMOffset: part.CoMOffset,
                MirrorAxis: part.MirrorAxis,
                SymmetryGroupId: part.SymmetryGroupId,
                StrutTargetInstanceId: part.StrutTargetInstanceId is { } st && newIdByOld.TryGetValue(st, out var nst)
                    ? nst
                    : null,
                CrewMassKg: part.CrewMassKg,
                ExternalMassKg: part.ExternalMassKg,
                CrossFeed: part.CrossFeed,
                ModelScale: part.ModelScale, // plan 2168
                KeptModules: part.KeptModules)); // plan 697: a held asteroid's module state (and any module this build keeps unread) goes with the part
        }

        return merged;
    }

    /// <summary>Shortest rotation taking <paramref name="from"/> onto <paramref name="to"/>.</summary>
    public static Quat RotationFromTo(Vec3 from, Vec3 to)
    {
        var f = from.Normalized;
        var t = to.Normalized;
        if (f.SqrMagnitude < 1e-18 || t.SqrMagnitude < 1e-18)
            return Quat.Identity;

        var dot = Vec3.Dot(f, t);
        if (dot > 0.999999)
            return Quat.Identity;
        if (dot < -0.999999)
        {
            var hint = System.Math.Abs(f.X) < 0.9 ? Vec3.UnitX : Vec3.UnitY;
            var axis = Vec3.Cross(f, hint).Normalized;
            return Quat.FromAxisAngle(axis, System.Math.PI);
        }

        var angle = System.Math.Acos(System.Math.Clamp(dot, -1.0, 1.0));
        return Quat.FromAxisAngle(Vec3.Cross(f, t).Normalized, angle);
    }
}
