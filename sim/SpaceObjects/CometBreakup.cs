// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>
/// Plan 1091 (docs/41 section 11): a comet that a craft holds in air breaks up. The numbers are the <c>COMET_MANAGER</c> keys of the install ([C]); how they combine is ours [H]:
/// the comet breaks after the dynamic pressure has stayed at or above <see cref="PressureKPa"/> for a safe time drawn from its seed between <see cref="SafeTimeMin"/> and <see cref="SafeTimeMax"/>
/// seconds, into <see cref="MinFragments"/> to <see cref="MaxFragments"/> pieces, each <see cref="StepMin"/> to <see cref="StepMax"/> classes smaller (a piece below the comet classes is a rock of that class),
/// placed <see cref="InstanceOffset"/> radii from the parent and leaving it within <see cref="AngleVariationDegrees"/> degrees of the radial direction.
/// </summary>
public static class CometBreakup
{
    /// <summary><c>fragmentdynamicPressurekPa</c> [C].</summary>
    public const double PressureKPa = 10.0;

    /// <summary><c>minFragments</c> [C].</summary>
    public const int MinFragments = 3;

    /// <summary><c>maxFragments</c> [C].</summary>
    public const int MaxFragments = 5;

    /// <summary><c>minFragmentClassStep</c> [C].</summary>
    public const int StepMin = 1;

    /// <summary><c>maxFragmentClassStep</c> [C].</summary>
    public const int StepMax = 2;

    /// <summary><c>fragmentInstanceOffset</c>, in parent radii [C] (the unit is [H]).</summary>
    public const double InstanceOffset = 2.0;

    /// <summary><c>fragmentAngleVariation</c> in degrees [C].</summary>
    public const double AngleVariationDegrees = 22.5;

    /// <summary><c>fragmentMinSafeTime</c> in seconds [C].</summary>
    public const double SafeTimeMin = 3.0;

    /// <summary><c>fragmentMaxSafeTime</c> in seconds [C].</summary>
    public const double SafeTimeMax = 20.0;

    /// <summary>The speed in m/s a piece leaves the parent at [H].</summary>
    public const double SeparationSpeed = 0.5;

    /// <summary>How long the comet of this seed survives the pressure, seconds.</summary>
    public static double SafeTimeSeconds(int seed)
    {
        var s = new AsteroidGenerator.Stream(seed, 1);
        return s.Between(SafeTimeMin, SafeTimeMax);
    }

    /// <summary>The pieces a comet breaks into at <paramref name="position"/> and <paramref name="velocity"/> about a body of gravitational parameter <paramref name="mu"/>, each on its own orbit about body <paramref name="bodyId"/>.</summary>
    public static IReadOnlyList<AsteroidState> Fragments(AsteroidState parent, Vec3 position, Vec3 velocity, double mu, int bodyId, double universalTime, int gameSeed)
    {
        var s = new AsteroidGenerator.Stream(parent.ShapeSeed ^ 0x1F2A3B, 2);
        var count = MinFragments + (int)(s.Next() * (MaxFragments - MinFragments + 1));
        count = System.Math.Min(count, MaxFragments);
        var radial = position.SqrMagnitude > 0.0 ? position.Normalized : Vec3.UnitX;
        var ref1 = System.Math.Abs(radial.X) < 0.9 ? Vec3.UnitX : Vec3.UnitY;
        var e1 = Vec3.Cross(radial, ref1).Normalized;
        var e2 = Vec3.Cross(radial, e1).Normalized;
        var list = new List<AsteroidState>(count);
        for (var i = 0; i < count; i++)
        {
            var step = StepMin + (int)(s.Next() * (StepMax - StepMin + 1));
            step = System.Math.Min(step, StepMax);
            var cls = parent.SizeClass - step;
            var tilt = s.Between(0.0, AngleVariationDegrees) * System.Math.PI / 180.0;
            var around = s.Between(0.0, 2.0 * System.Math.PI);
            var dir = (radial * System.Math.Cos(tilt) + (e1 * System.Math.Cos(around) + e2 * System.Math.Sin(around)) * System.Math.Sin(tilt)).Normalized;
            // Spread the pieces around the radial axis so they do not start on top of each other.
            var side = (e1 * System.Math.Cos(around) + e2 * System.Math.Sin(around));
            var p = position + side * (InstanceOffset * parent.RadiusMetres);
            var v = velocity + dir * SeparationSpeed;
            var elements = TwoBody.ElementsFromState(mu, new StateVector(p, v), universalTime, bodyId);
            list.Add(cls >= 4 && parent.Comet is { } c
                ? CometGenerator.GenerateAt(gameSeed, parent.ShapeSeed % 100000 + i, universalTime, elements, c.Type, cls)
                : AsteroidGenerator.GenerateAt(gameSeed, parent.ShapeSeed % 100000 + i, universalTime, elements, System.Math.Max(0, cls)));
        }
        return list;
    }
}
