// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Plan 333: buoyancy and water drag on a craft that is in the sea. Every part is its drag-cube box. The part's volume is
/// <see cref="FillFactor"/> of the box volume, the share under the surface comes from where the box's vertical extent
/// meets the water plane, and each part pushes up with the weight of the water it displaces, at the centroid of the
/// submerged slab, so a craft floats, heels and rights itself by the same rule. All vectors are in one frame (the
/// inertial frame the session uses), with +<c>up</c> away from the body; positions are relative to the centre of mass.
/// </summary>
public static class WaterBuoyancy
{
    /// <summary>Density of the water (kg/m3).</summary>
    public const double WaterDensityKgPerM3 = 1000.0;

    /// <summary>[H] Share of a part's box volume that is solid (a cylinder fills 0.785 of its bounding box, a cone less).</summary>
    public const double FillFactor = 0.75;

    /// <summary>[H] Drag coefficient of a submerged part, on the area it presents to its own motion through the water.</summary>
    public const double DragCoefficient = 1.0;

    /// <summary>[H] Viscous and wave-making damping (N s/m per m2 of presented area) so a floating craft stops bobbing in a few cycles.</summary>
    public const double LinearDragNewtonSecondsPerMetreSquared = 2000.0;

    /// <summary>The craft's net water load.</summary>
    /// <param name="Force">Buoyancy plus water drag, N.</param>
    /// <param name="Torque">About the centre of mass, N m.</param>
    /// <param name="SubmergedVolume">Displaced volume, m3.</param>
    /// <param name="BuoyancyNewtons">Buoyancy alone, N.</param>
    public readonly record struct Load(Vec3 Force, Vec3 Torque, double SubmergedVolume, double BuoyancyNewtons);

    /// <summary>Height above the water plane (m) of the box's lowest point; also the half reach along <c>up</c> through <paramref name="halfReach"/>.</summary>
    public static double HalfReach(in OrientedBox box, Vec3 up) =>
        System.Math.Abs(Vec3.Dot(box.AxisX, up)) * box.HalfExtents.X
        + System.Math.Abs(Vec3.Dot(box.AxisY, up)) * box.HalfExtents.Y
        + System.Math.Abs(Vec3.Dot(box.AxisZ, up)) * box.HalfExtents.Z;

    /// <summary>Share of the box (0 to 1) under a water plane <paramref name="comHeight"/> below the centre of mass along up.</summary>
    public static double SubmergedFraction(in OrientedBox box, Vec3 up, double comHeight)
    {
        var e = HalfReach(box, up);
        if (e < 1e-9)
            return comHeight + Vec3.Dot(box.Centre, up) <= 0 ? 1.0 : 0.0;
        var centreHeight = comHeight + Vec3.Dot(box.Centre, up);
        return System.Math.Clamp((0.0 - (centreHeight - e)) / (2.0 * e), 0.0, 1.0);
    }

    /// <summary>
    /// The water load on a craft whose centre of mass is <paramref name="comHeight"/> above the water plane.
    /// </summary>
    /// <param name="boxes">Part boxes, centres relative to the centre of mass.</param>
    /// <param name="up">Unit up.</param>
    /// <param name="comHeight">Height of the centre of mass above the water (m).</param>
    /// <param name="velocity">Centre-of-mass velocity relative to the water (m/s).</param>
    /// <param name="angularVelocity">Angular velocity of the craft, same frame as the other vectors (rad/s).</param>
    /// <param name="gravity">Surface gravity (m/s2).</param>
    /// <param name="massKg">Craft mass.</param>
    /// <param name="dt">Step, used to keep one part's drag from reversing its own motion.</param>
    public static Load Compute(
        IReadOnlyList<OrientedBox> boxes, Vec3 up, double comHeight, Vec3 velocity, Vec3 angularVelocity, double gravity,
        double massKg, double dt)
    {
        var force = Vec3.Zero;
        var torque = Vec3.Zero;
        var volume = 0.0;
        var buoyancy = 0.0;
        var share = massKg / System.Math.Max(1, boxes.Count);
        foreach (var box in boxes)
        {
            var f = SubmergedFraction(box, up, comHeight);
            if (f <= 0)
                continue;
            var e = HalfReach(box, up);
            var h = box.HalfExtents;
            var boxVolume = 8.0 * h.X * h.Y * h.Z * FillFactor;
            var submerged = boxVolume * f;
            volume += submerged;

            // Centroid of the submerged slab: from the box's lowest height to f of the way up it.
            var point = box.Centre + up * (-e * (1.0 - f));
            var up_ = WaterDensityKgPerM3 * gravity * submerged;
            buoyancy += up_;
            var partForce = up * up_;

            var vPoint = velocity + Vec3.Cross(angularVelocity, point);
            var speed = vPoint.Magnitude;
            if (speed > 1e-6)
            {
                var vHat = vPoint / speed;
                var area = System.Math.Abs(Vec3.Dot(vHat, box.AxisX)) * 4.0 * h.Y * h.Z
                    + System.Math.Abs(Vec3.Dot(vHat, box.AxisY)) * 4.0 * h.X * h.Z
                    + System.Math.Abs(Vec3.Dot(vHat, box.AxisZ)) * 4.0 * h.X * h.Y;
                var drag = 0.5 * WaterDensityKgPerM3 * DragCoefficient * area * f * speed * speed
                    + LinearDragNewtonSecondsPerMetreSquared * area * f * speed;
                // One part's drag may stop its share of the craft in a step, never reverse it.
                if (dt > 0)
                    drag = System.Math.Min(drag, 0.5 * share * speed / dt);
                partForce -= vHat * drag;
            }

            force += partForce;
            torque += Vec3.Cross(point, partForce);
        }

        return new Load(force, torque, volume, buoyancy);
    }
}
