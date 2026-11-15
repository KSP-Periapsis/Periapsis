// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Craft;

/// <summary>What a left click on a part in the editor does when the hand is empty (plan 1717).</summary>
public enum EditorClickPick
{
    /// <summary>The Move or Rotate tool selects the part for the offset gizmo.</summary>
    Select,
    /// <summary>Shift with the Place tool: a copy of the part and what hangs beneath it; the original stays.</summary>
    Copy,
    /// <summary>The part with everything attached beneath it comes off the craft into the hand.</summary>
    Branch,
    /// <summary>The whole craft comes into the hand and moves by its root, as a pick of the root does.</summary>
    WholeCraft,
}

/// <summary>
/// The click rule of the editor's picking (plan 1717): a pick of any part connected to the root takes the whole craft when Alt is held, as a pick of the root does, so the same
/// snapping, symmetry and placement rules apply. Shift stays the copy, a parked (loose) part is picked as its loose assembly, and the Move and Rotate tools select as before.
/// </summary>
public static class EditorPickRule
{
    /// <param name="placeTool">True when the Place tool is chosen (the Move and Rotate tools select the part for the gizmo instead of picking it up).</param>
    /// <param name="hasGizmo">True when the head has an offset gizmo to select the part with.</param>
    /// <param name="connectedToRoot">True when the part is connected to the root (a parked part is not).</param>
    /// <param name="isRoot">True when the part is the root itself.</param>
    /// <param name="shift">True when Shift is held (the copy with the Place tool).</param>
    /// <param name="alt">True when Alt is held (the whole craft of a connected part).</param>
    public static EditorClickPick ClickPick(bool placeTool, bool hasGizmo, bool connectedToRoot, bool isRoot, bool shift, bool alt)
    {
        if (shift && placeTool)
            return EditorClickPick.Copy;
        if (placeTool || !connectedToRoot || !hasGizmo)
            return connectedToRoot && (isRoot || alt) ? EditorClickPick.WholeCraft : EditorClickPick.Branch;
        return EditorClickPick.Select;
    }
}
