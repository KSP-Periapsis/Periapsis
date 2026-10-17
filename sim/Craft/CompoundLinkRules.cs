// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Craft;

/// <summary>
/// Which compound parts (fuel lines and struts) stay on a vessel when it is cut into pieces (plan 336). A compound part is mounted on one part (its parent) and
/// reaches another (its target); when the two end up on different pieces, or the target is gone, the line is gone with them. A strut across a decoupler is
/// therefore lost when the decoupler fires, as in the original game. The craft is one rigid body in the sim, so a strut needs no joint stiffening: it is the
/// connectivity (it must not survive a cut between its ends) that matters.
/// </summary>
public static class CompoundLinkRules
{
    /// <summary>
    /// Removes from <paramref name="component"/> (indices into <paramref name="parts"/>) every compound part whose target is not in the same component.
    /// Returns the number removed. A compound part with no target at all is left alone (it was inert already).
    /// </summary>
    public static int PruneComponent(IReadOnlyList<CraftAssemblyPart> parts, List<int> component)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var index in component)
            ids.Add(parts[index].PartInstanceId);
        return component.RemoveAll(index => parts[index].LinkTargetInstanceId is { } target && !ids.Contains(target));
    }

    /// <summary>
    /// Adds to <paramref name="removed"/> every compound part whose target is in the set, until nothing more is added: destroying a part destroys the lines
    /// that reach it.
    /// </summary>
    public static void ExtendRemoval(IReadOnlyList<CraftAssemblyPart> parts, HashSet<string> removed)
    {
        bool grew;
        do
        {
            grew = false;
            foreach (var part in parts)
            {
                if (part.LinkTargetInstanceId is { } target && removed.Contains(target) && removed.Add(part.PartInstanceId))
                    grew = true;
            }
        }
        while (grew);
    }
}
