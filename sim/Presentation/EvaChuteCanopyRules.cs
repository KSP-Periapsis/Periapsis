// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>One quad of the canopy mesh in the unit canopy's frame (+Y up, rim at y = 0): <see cref="Submesh"/> 0 orange gore, 1 white gore, 2 riser line.</summary>
public readonly record struct CanopyFace(int Submesh, Vec3 A, Vec3 B, Vec3 C, Vec3 D);

/// <summary>
/// The look of the canopy over a person outside, shared by both heads (plan 293; the numbers are plan 247's, which the Unity head had to itself): a project-authored striped
/// dome with suspension lines, nothing from the install. The unit canopy is drawn at <see cref="Radius"/> wide and <see cref="HeightScale"/> times that tall, its centre
/// <see cref="RiserMetres"/> above the person along the radial up.
/// </summary>
public static class EvaChuteCanopyRules
{
    /// <summary>Radius of the fully deployed canopy, metres.</summary>
    public const double FullRadiusMetres = 2.0;

    /// <summary>Distance from the person to the canopy's rim plane, metres.</summary>
    public const double RiserMetres = 3.0;

    /// <summary>Radius of the semi-deployed streamer as a fraction of the full one.</summary>
    public const double MinRadiusFraction = 0.35;

    /// <summary>The dome's height over its radius while narrow (semi-deployed) and while full.</summary>
    public const double NarrowHeightScale = 1.4, FullHeightScale = 0.7;

    /// <summary>Gores around and rings up the dome.</summary>
    public const int Gores = 12, Rings = 6;

    /// <summary>Half-width of a riser line on the unit canopy.</summary>
    public const double RiserHalfWidth = 0.012;

    /// <summary>Colours (RGB 0..1): orange gore, white gore, riser line.</summary>
    public static readonly (double R, double G, double B)[] SubmeshColours = { (1.0, 0.45, 0.1), (0.95, 0.95, 0.92), (0.2, 0.2, 0.2) };

    /// <summary>The canopy's scale for a deploy fraction (0..1 across both deploy phases): the radius in metres and the dome's height as a multiple of it.</summary>
    public static (double Radius, double HeightScale) Size(double deployFraction)
    {
        var f = System.Math.Clamp(deployFraction, 0.0, 1.0);
        var radius = (MinRadiusFraction + (1.0 - MinRadiusFraction) * f) * FullRadiusMetres;
        return (radius, NarrowHeightScale + (FullHeightScale - NarrowHeightScale) * f);
    }

    /// <summary>A point on the unit dome: <paramref name="azimuth"/> around, <paramref name="polar"/> 0 at the rim to pi/2 at the top.</summary>
    private static Vec3 Dome(double azimuth, double polar)
        => new(System.Math.Cos(azimuth) * System.Math.Cos(polar), System.Math.Sin(polar), System.Math.Sin(azimuth) * System.Math.Cos(polar));

    /// <summary>The unit canopy's quads: alternating gores of the dome, and four thin riser quads from the rim down to the harness.</summary>
    public static IReadOnlyList<CanopyFace> Faces()
    {
        var faces = new List<CanopyFace>();
        for (var g = 0; g < Gores; g++)
        {
            var a0 = g * System.Math.PI * 2.0 / Gores;
            var a1 = (g + 1) * System.Math.PI * 2.0 / Gores;
            for (var r = 0; r < Rings; r++)
            {
                var p0 = r * System.Math.PI * 0.5 / Rings;
                var p1 = (r + 1) * System.Math.PI * 0.5 / Rings;
                faces.Add(new CanopyFace(g % 2, Dome(a0, p0), Dome(a1, p0), Dome(a1, p1), Dome(a0, p1)));
            }
        }
        var harness = new Vec3(0, -RiserMetres / FullRadiusMetres, 0);
        for (var i = 0; i < 4; i++)
        {
            var a = i * System.Math.PI * 0.5 + System.Math.PI * 0.25;
            var rim = new Vec3(System.Math.Cos(a), 0, System.Math.Sin(a));
            var side = new Vec3(-System.Math.Sin(a), 0, System.Math.Cos(a)) * RiserHalfWidth;
            faces.Add(new CanopyFace(2, rim - side, rim + side, harness + side, harness - side));
        }
        return faces;
    }
}
