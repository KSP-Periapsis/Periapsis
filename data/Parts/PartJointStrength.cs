// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Parts;

/// <summary>
/// Plan 1618: the base strength of the joint between a part and its parent, in the units of the configs' <c>breakingForce</c> (kN) and <c>breakingTorque</c> (kN m)
/// (<see cref="PartJointLimits"/>, <c>[H]</c> units). A part with the keys uses them; one without them (two thirds of the stock parts, and most wings) takes a default from
/// the size of its largest attachment node and a floor from its mass. All the numbers are <c>[H]</c>, chosen so the stress pass's tuning rows hold (plan 1618 Outcome);
/// the sim multiplies them by its own scale.
/// </summary>
public static class PartJointStrength
{
    /// <summary>The default base (kN, and kN m for the moment) by node size 0 to 4 <c>[H]</c>; larger sizes take the last.</summary>
    public static readonly double[] DefaultBySize = { 30.0, 80.0, 200.0, 400.0, 700.0 };

    /// <summary>A part's size when it has no sized node: 1 (the 1.25 m class) <c>[H]</c>.</summary>
    public const int DefaultSize = 1;

    /// <summary>The least base per tonne of the part's own mass <c>[H]</c> (the per-tonne default plan 729 uses for impacts).</summary>
    public const double FloorPerTonne = 40.0;

    /// <summary>The largest node size the part declares (stack or surface), or <see cref="DefaultSize"/> when none declares one.</summary>
    public static int NodeSize(PartDefinition? definition)
    {
        if (definition is null)
            return DefaultSize;
        var size = -1;
        foreach (var node in definition.GetAttachmentNodes())
        {
            if (node.SizeClass is { } s && s > size)
                size = s;
        }
        return size < 0 ? DefaultSize : size;
    }

    /// <summary>The default base for a node size.</summary>
    public static double DefaultForSize(int size) => DefaultBySize[System.Math.Clamp(size, 0, DefaultBySize.Length - 1)];

    /// <summary>
    /// The base force (kN) and moment (kN m) of the joint of <paramref name="child"/> to <paramref name="parent"/>: the child's own keys when it has them; else the default of the
    /// smaller of the two parts' node sizes, not under <see cref="FloorPerTonne"/> per tonne the joint holds on (<paramref name="heldTonnes"/>: the child and everything beyond it,
    /// so a radial mount carrying a heavy booster is as strong as what it carries needs <c>[H]</c>).
    /// </summary>
    /// <remarks>A part with the keys is not under the floor of its own mass (<paramref name="childTonnes"/>), as plan 729's impact limits.</remarks>
    public static (double ForceKn, double MomentKnm) Base(PartDefinition? child, PartDefinition? parent, double heldTonnes, double childTonnes)
    {
        var floor = FloorPerTonne * System.Math.Max(0.0, heldTonnes);
        var ownFloor = FloorPerTonne * System.Math.Max(0.0, childTonnes);
        var size = System.Math.Min(NodeSize(child), parent is null ? NodeSize(child) : NodeSize(parent));
        var fallback = System.Math.Max(DefaultForSize(size), floor);
        var force = child is null ? null : PartJointLimits.ReadForce(child);
        var torque = child is null ? null : PartJointLimits.ReadTorque(child);
        return (System.Math.Max(force ?? fallback, ownFloor), System.Math.Max(torque ?? force ?? fallback, ownFloor));
    }
}
