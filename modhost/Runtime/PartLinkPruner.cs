// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1880: a stand-in part that leaves its vessel (a removed part, a bare part dropped by a link change) was still the target of its neighbours'
/// <c>attachNodes[].attachedPart</c>, <c>srfAttachNode</c>, <c>parent</c>, <c>children</c> and <c>fuelLookupTargets</c>. A mod's fuel-flow simulation
/// (MechJeb's <c>SimVesselBuilder.UpdateLinks</c>) maps each link's far part through a dictionary built from the vessel's own parts and threw
/// <c>KeyNotFoundException</c> on every such link, every GUI pass. A destroyed part also compares unequal to itself (<c>Object.Equals</c>), so a lookup
/// by it fails even when it is the same object. This keeps every link on the vessel's own, live parts: a link to anything else is cleared.
/// </summary>
public static class PartLinkPruner
{
    /// <summary>
    /// Clears every link of <paramref name="vesselParts"/>' parts that names a part not in that list, or a destroyed part. Returns how many links were
    /// cleared (a node, a parent, a child or a lookup target each count once).
    /// </summary>
    public static int Prune(IEnumerable<Part> vesselParts)
    {
        // Reference identity, not Object.Equals: a destroyed object is unequal to itself, and it is never live (below).
        var live = new HashSet<Part>(vesselParts.Where(p => p != null), ReferenceEqualityComparer.Instance);
        var cleared = 0;
        foreach (var part in live.ToList())
        {
            foreach (var node in part.attachNodes)
                if (Dangling(node.attachedPart, live))
                {
                    node.attachedPart = null;
                    cleared++;
                }
            if (part.srfAttachNode is { } surface && Dangling(surface.attachedPart, live))
            {
                surface.attachedPart = null;
                cleared++;
            }
            if (Dangling(part.parent, live))
            {
                part.parent = null;
                cleared++;
            }
            cleared += part.children.RemoveAll(c => Dangling(c, live));
            cleared += part.fuelLookupTargets.RemoveAll(c => Dangling(c, live));
        }
        return cleared;
    }

    /// <summary>A link that names a part (a destroyed one included, which is never in <paramref name="live"/>) outside the vessel.</summary>
    private static bool Dangling(Part? target, HashSet<Part> live) => target is not null && !live.Contains(target);
}
