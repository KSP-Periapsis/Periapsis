// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    /// <summary>The config key of a stack node whose id a mod gives (the original names <c>node_stack_top</c> as <c>top</c>); an id that already is a key stays as it is.</summary>
    private static string StackNodeKeyOf(string id) => id.StartsWith("node_stack_", StringComparison.Ordinal) || AttachmentNode.IsSurfaceKey(id) ? id : "node_stack_" + id;

    /// <summary>
    /// Plan 2119 (slice 5): joins a part to a craft where a mod put it (<see cref="ExternalPartAttached"/>). The mod decided where the part goes and which nodes meet, as KIS
    /// does in the original; the sim refuses only what cannot be a link: a target that is not another craft, a node the target or the part does not have, a node of the target
    /// that already holds a part, a part the sim does not know. The part's pose is the mod's (<see cref="ExternalPartAttached.Offset"/> from the target part, turned by
    /// <see cref="ExternalPartAttached.TurnInTargetPart"/>), the stack link and the mass follow from the list change of the person's own construction (plan 1460,
    /// <see cref="JoinPart"/>). A part that lay free carries its own contents and settings; its vessel goes. <paramref name="key"/> is the vessel the part is on now.
    /// </summary>
    private string? AttachExternalPart(ExternalPartAttached attached, out string? key)
    {
        key = null;
        var target = VesselIndexOfKey(attached.TargetVesselKey);
        if (target < 0)
            return "the craft the part was put on is gone";
        if (PartGraphTargetRefusal(target) is { } bad)
            return bad;
        // A mod names a part as the running game does: a '.' where the config has a '_' (the config's KAS_JS1 is KAS.JS1 in the scene). The craft and the catalogue know the
        // config's name.
        var partName = attached.PartName.Replace('.', '_');
        if (PartDefinitionByName(partName) is not { } held)
            return "no part named " + attached.PartName;
        if (!TryFindPart(World.Vessels[target], attached.TargetPartId, out var parent) || PartDefinitionByName(parent.PartName) is not { } parentBase)
            return "no such part on the craft";
        var parentDef = parent.BoundDefinition(parentBase);
        var heldNodes = held.GetAttachmentNodes();
        string parentNodeKey;
        string childNodeKey;
        if (attached.Surface)
        {
            parentNodeKey = "node_attach";
            childNodeKey = heldNodes.Any(n => AttachmentNode.IsSurfaceKey(n.Key)) ? "node_attach" : attached.PartNodeKey;
        }
        else
        {
            parentNodeKey = StackNodeKeyOf(attached.TargetNodeKey);
            childNodeKey = StackNodeKeyOf(attached.PartNodeKey);
            if (!parentDef.GetAttachmentNodes().Any(n => string.Equals(n.Key, parentNodeKey, StringComparison.Ordinal)))
                return "the part " + parent.PartName + " has no node " + attached.TargetNodeKey;
            if (!heldNodes.Any(n => string.Equals(n.Key, childNodeKey, StringComparison.Ordinal)))
                return "the part " + attached.PartName + " has no node " + attached.PartNodeKey;
            if (parent.AttachLinks is { } links && links.Any(l => !l.IsSurface && string.Equals(l.NodeKey, parentNodeKey, StringComparison.Ordinal)))
                return "the node " + attached.TargetNodeKey + " of " + parent.PartName + " already holds a part";
        }
        var turn = new Quat(attached.TurnInTargetPart.X, attached.TurnInTargetPart.Y, attached.TurnInTargetPart.Z, attached.TurnInTargetPart.W).Normalized;
        var pose = new Pose(parent.LocalPose.Position + new Vec3(attached.Offset.X, attached.Offset.Y, attached.Offset.Z), (parent.LocalPose.Rotation * turn).Normalized);

        CraftAssemblyPart? carried = null;
        IReadOnlyList<ResourceTank>? tanks = null;
        var free = -1;
        if (attached.FreeVesselKey is { } freeKey)
        {
            free = VesselIndexOfKey(freeKey);
            if (free < 0)
                return "the part's own vessel is gone";
            if (free == target || free == PrimaryVesselIndex)
                return "the part is not a free one";
            var entry = World.Vessels[free];
            if (entry.AssemblyParts is not { Count: 1 } parts || !string.Equals(parts[0].PartName.Replace('.', '_'), partName, StringComparison.Ordinal))
                return "only a single free part is joined to a craft by a mod";
            carried = parts[0];
            tanks = entry.Inventory?.Tanks.Where(t => string.Equals(t.OwnerPartInstanceId, parts[0].PartInstanceId, StringComparison.Ordinal)).ToList();
        }

        var refusal = JoinPart(target, held, partName, pose, attached.TargetPartId, parentNodeKey, childNodeKey, attached.Surface, out var newId, carried, tanks);
        if (refusal is not null)
            return refusal;
        if (free >= 0)
        {
            var gone = free;
            if (gone >= 0)
                RemoveVessel(gone, VesselRemoval.Terminate);
        }
        var index = VesselIndexOfPart(newId);
        if (index < 0)
            return "the part joined was not found";
        key = ExternalVesselKey(index);
        return null;
    }
}
