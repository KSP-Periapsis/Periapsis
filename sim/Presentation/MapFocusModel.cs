// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// A point of an orbit line the map is focused on (plan 1698): the attractor it is drawn about and the point's offset from that attractor's centre. The point rides with its
/// attractor, so a moon's orbit point moves with the moon, and it stays on its line (the line is drawn in the attractor's frame).
/// </summary>
public readonly record struct MapFocusPoint(int AttractorId, Vec3 OffsetMetres, double Ut);

/// <summary>
/// The map's focus on a manoeuvre node or on a point of an orbit line (plan 1698), engine-free. A node focus is the selected manoeuvre node: the plan keeps the selection on
/// the node an edit moves (a retime re-sorts the list), so the focus follows the node through edits; it ends when no node is selected. A point focus is fixed to its attractor.
/// </summary>
public static class MapFocusModel
{
    /// <summary>The offset from an attractor's centre of an inertial point (the point is kept about the attractor, not about the origin of the moment).</summary>
    public static Vec3 OffsetFromAttractor(Vec3 absolute, Vec3 attractorCentre) => absolute - attractorCentre;

    /// <summary>Where a point focus is now: the attractor's centre plus the point's offset (the origin the map is built about).</summary>
    public static Vec3 PointOrigin(in MapFocusPoint point, Vec3 attractorCentre) => attractorCentre + point.OffsetMetres;

    /// <summary>An inertial position of a point given relative to a line set's origin.</summary>
    public static Vec3 Absolute(Vec3 setOrigin, Vec3 relative) => setOrigin + relative;

    /// <summary>True while a node focus still has its node: a selected index inside the plan.</summary>
    public static bool NodeFocusHolds(int selectedIndex, int nodeCount) => selectedIndex >= 0 && selectedIndex < nodeCount;

    /// <summary>
    /// True when the node count went down while a node was focused: the node was removed (the selection then lands on a neighbour, which the focus must not take).
    /// </summary>
    public static bool FocusLostToRemoval(int previousCount, int currentCount) => currentCount < previousCount;

    /// <summary>
    /// The origin of a node focus: the planned node's marker in the line set, relative to the set's origin, made inertial. False when the set has no marker for the node
    /// (the caller keeps the last origin).
    /// </summary>
    public static bool TryNodeOrigin(IReadOnlyList<ManoeuvreNodeMarker> markers, int nodeIndex, Vec3 setOrigin, out Vec3 origin)
    {
        foreach (var marker in markers)
        {
            if (marker.Index != nodeIndex)
                continue;
            origin = Absolute(setOrigin, marker.Position);
            return true;
        }
        origin = Vec3.Zero;
        return false;
    }
}
