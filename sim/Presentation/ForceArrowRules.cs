// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>One arrow of the force-vector overlay (plan 025 in Unity, shared since plan 286).</summary>
/// <param name="Key">"thrust", "drag", "lift", "gravity", "reactionwheel", "gimbal" or "rcs".</param>
/// <param name="IsTorque">True for a torque (a body-frame axis drawn through the centre of mass, both ways); false for a force.</param>
/// <param name="Vector">A force: world-frame newtons (the snapshot's own frame, camera-local axes). A torque: body-frame newton-metres.</param>
/// <param name="PointBody">Where a force acts, body frame relative to the centre of mass (zero for a torque and for gravity).</param>
/// <param name="Magnitude">The vector's length (N or N·m).</param>
/// <param name="Colour">The arrow's colour.</param>
/// <param name="LengthMetres">The log-scaled length drawn.</param>
/// <param name="Label">The magnitude as text ("1.2 kN").</param>
public readonly record struct ForceArrow(string Key, bool IsTorque, Vec3 Vector, Vec3 PointBody, double Magnitude, FigureColour Colour, double LengthMetres, string Label);

/// <summary>Which arrows the overlay draws for a force snapshot, and how long and what colour each is (plan 286: moved out of the Unity overlay).</summary>
public static class ForceArrowRules
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>An arrow whose vector is shorter than this is not drawn (N or N·m).</summary>
    public const double HiddenBelow = 1e-6;

    /// <summary>The length of an arrow at or under <see cref="FloorNewtons"/>, m.</summary>
    public const double MinLengthMetres = 0.1;

    /// <summary>The length of an arrow at or over <see cref="CeilingNewtons"/>, m.</summary>
    public const double MaxLengthMetres = 10.0;

    /// <summary>Magnitude drawn at the minimum length, N.</summary>
    public const double FloorNewtons = 0.1;

    /// <summary>Magnitude drawn at the maximum length, N.</summary>
    public const double CeilingNewtons = 1e5;

    /// <summary>Arrow length for a magnitude: linear in the log of the magnitude between the floor and the ceiling, so drag (about 1 N on the pad) and thrust (1e5 N) are both visible.</summary>
    public static double LogScaledLength(double magnitude)
    {
        if (magnitude <= FloorNewtons)
            return MinLengthMetres;
        if (magnitude >= CeilingNewtons)
            return MaxLengthMetres;
        var t = (System.Math.Log10(magnitude) - System.Math.Log10(FloorNewtons)) / (System.Math.Log10(CeilingNewtons) - System.Math.Log10(FloorNewtons));
        return MinLengthMetres + t * (MaxLengthMetres - MinLengthMetres);
    }

    /// <summary>A magnitude as text: "2 MN", "12 kN", "5.0 N" or, under one, "1.50E-001 N" (torques in N·m).</summary>
    public static string Label(double magnitude, bool isTorque)
    {
        var unit = isTorque ? "N·m" : "N";
        if (magnitude >= 1e6)
            return string.Format(Inv, "{0:F0} M{1}", magnitude / 1e6, unit);
        if (magnitude >= 1e3)
            return string.Format(Inv, "{0:F0} k{1}", magnitude / 1e3, unit);
        if (magnitude >= 1)
            return string.Format(Inv, "{0:F1} {1}", magnitude, unit);
        return string.Format(Inv, "{0:E2} {1}", magnitude, unit);
    }

    /// <summary>The arrows to draw for a snapshot, in the overlay's order; the vectors under <see cref="HiddenBelow"/> are left out.</summary>
    public static IReadOnlyList<ForceArrow> Build(in VesselForceSnapshot snapshot)
    {
        var arrows = new List<ForceArrow>(7);
        AddForce(arrows, "thrust", snapshot.ThrustAcceleration, snapshot.ThrustApplicationPointBodyFrame, snapshot.ThrustMagnitudeNewtons, new FigureColour(1.0, 0.5, 0.0));
        AddForce(arrows, "drag", snapshot.DragForce, snapshot.DragApplicationPointBodyFrame, snapshot.DragMagnitudeNewtons, new FigureColour(0.0, 1.0, 1.0));
        AddForce(arrows, "lift", snapshot.LiftForce, snapshot.LiftApplicationPointBodyFrame, snapshot.LiftMagnitudeNewtons, new FigureColour(0.0, 1.0, 0.0));
        AddForce(arrows, "gravity", snapshot.GravityForce, Vec3.Zero, snapshot.GravityForce.Magnitude, new FigureColour(1.0, 1.0, 1.0));
        AddTorque(arrows, "reactionwheel", snapshot.ReactionWheelTorque, new FigureColour(0.0, 0.0, 1.0));
        AddTorque(arrows, "gimbal", snapshot.GimbalTorque, new FigureColour(1.0, 1.0, 0.0));
        AddTorque(arrows, "rcs", snapshot.RcsTorque, new FigureColour(1.0, 0.0, 1.0));
        return arrows;
    }

    private static void AddForce(List<ForceArrow> arrows, string key, Vec3 world, Vec3 point, double magnitude, FigureColour colour)
    {
        if (magnitude < HiddenBelow)
            return;
        arrows.Add(new ForceArrow(key, false, world, point, magnitude, colour, LogScaledLength(magnitude), Label(magnitude, false)));
    }

    private static void AddTorque(List<ForceArrow> arrows, string key, Vec3 body, FigureColour colour)
    {
        var magnitude = body.Magnitude;
        if (magnitude < HiddenBelow)
            return;
        arrows.Add(new ForceArrow(key, true, body, Vec3.Zero, magnitude, colour, LogScaledLength(magnitude), Label(magnitude, true)));
    }
}
