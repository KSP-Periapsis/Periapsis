// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Resources;

/// <summary>
/// Which bodies a game has surveyed from orbit (plan 685, docs/25 §11.9): one <c>SURVEY</c> child node per (body, resource) under the resource scenario node, so it is saved with
/// the game and round-trips through <see cref="World.World.ResourceScenario"/> without a new save section. The key names are ours [H]: the install stores no survey state (docs/25 §11.4).
/// </summary>
public static class ResourceSurveyNodes
{
    /// <summary>The child node's name.</summary>
    public const string NodeName = "SURVEY";

    /// <summary>True when the scenario holds a survey of this resource on this body.</summary>
    public static bool IsSurveyed(ConfigNode? scenario, string bodyName, string resource)
    {
        if (scenario is null)
            return false;
        foreach (var node in scenario.Nodes)
            if (Matches(node, bodyName, resource))
                return true;
        return false;
    }

    /// <summary>Records a survey (nothing changes when it is already there). The node is edited in place.</summary>
    public static void Mark(ConfigNode scenario, string bodyName, string resource)
    {
        if (IsSurveyed(scenario, bodyName, resource))
            return;
        var node = new ConfigNode(NodeName);
        node.Add(new ConfigPair("body", bodyName));
        node.Add(new ConfigPair("resource", resource));
        scenario.Add(node);
    }

    /// <summary>Every survey the scenario holds, as (body, resource).</summary>
    public static IReadOnlyList<(string Body, string Resource)> All(ConfigNode? scenario)
    {
        var list = new List<(string, string)>();
        if (scenario is null)
            return list;
        foreach (var node in scenario.Nodes)
        {
            if (!string.Equals(node.Name, NodeName, StringComparison.Ordinal))
                continue;
            var body = node.GetValues("body");
            var resource = node.GetValues("resource");
            if (body.Count > 0 && resource.Count > 0)
                list.Add((body[0].Trim(), resource[0].Trim()));
        }
        return list;
    }

    private static bool Matches(ConfigNode node, string bodyName, string resource)
    {
        if (!string.Equals(node.Name, NodeName, StringComparison.Ordinal))
            return false;
        var body = node.GetValues("body");
        var res = node.GetValues("resource");
        return body.Count > 0 && res.Count > 0
            && string.Equals(body[0].Trim(), bodyName, StringComparison.Ordinal) && string.Equals(res[0].Trim(), resource, StringComparison.Ordinal);
    }
}

/// <summary>
/// When an orbital survey may be made. The install's text says "a stable polar orbit between &lt;&lt;1&gt;&gt; km and &lt;&lt;2&gt;&gt; km" (<c>#autoLOC_6001056</c>, docs/25 §11.4) and fills the
/// bounds at run time; the figures are ours [H]: the upper bound is the largest <c>MaxAbundanceAltitude</c> of any scanner part (500 km), the lower one the top of the atmosphere or
/// <see cref="MinimumAltitudeMetres"/>, "polar" is within <see cref="PolarToleranceDegrees"/> of 90, and "stable" is a closed orbit whose whole path lies in the band.
/// </summary>
public static class OrbitalSurveyRules
{
    /// <summary>How far from 90 degrees the inclination may be [H].</summary>
    public const double PolarToleranceDegrees = 10.0;

    /// <summary>The lowest the band starts on a body without an atmosphere, metres [H].</summary>
    public const double MinimumAltitudeMetres = 10_000.0;

    /// <summary>The band in metres above the surface: the atmosphere top (or the minimum) up to <paramref name="maxAltitude"/>.</summary>
    public static (double Min, double Max) Band(double atmosphereTopMetres, double maxAltitude) =>
        (System.Math.Max(MinimumAltitudeMetres, atmosphereTopMetres), maxAltitude);

    /// <summary>True when an orbit (closed, periapsis and apoapsis altitudes in metres, inclination in degrees) qualifies for a survey.</summary>
    public static bool Qualifies(bool closed, double inclinationDegrees, double periapsisAltitude, double apoapsisAltitude, double minAltitude, double maxAltitude) =>
        closed && System.Math.Abs(inclinationDegrees - 90.0) <= PolarToleranceDegrees
        && periapsisAltitude >= minAltitude && apoapsisAltitude <= maxAltitude;
}

/// <summary>
/// The abundance of one resource on one body as a latitude and longitude raster, for the map overlay (plan 685, docs/25 §11.9). Sized from the install's <c>Overlay.cfg</c>:
/// <c>MapResolution = 256</c> is the width, the height half of it (the map is 2:1); the raster is filtered when drawn (that is the <c>InterpolationLevel</c>), and the field is seamless over
/// the poles so the cfg's <c>CapPixels</c> extrapolation of the polar rows is not needed. Laid out like the body's colour and elevation maps (<see cref="Periapsis.Data.Geometry.EquirectMap"/>:
/// u = elevation longitude / 2 pi, row 0 is the south), so the same UV drawn on the body's sphere puts every texel on the ground it describes. Built once per body and resource.
/// </summary>
public sealed class AbundanceOverlayMap
{
    /// <summary>The install's <c>MapResolution</c> (all three overlay configurations): the raster's width.</summary>
    public const int MapResolution = 256;

    /// <summary>Opacity of a texel, 0..255 [H] (the cfg has opacity keys per style that this does not read).</summary>
    public const byte Alpha = 165;

    private readonly float[] _fractions;

    private AbundanceOverlayMap(int width, int height, float[] fractions, double lowFraction, double highFraction)
    {
        Width = width;
        Height = height;
        _fractions = fractions;
        LowFraction = lowFraction;
        HighFraction = highFraction;
    }

    /// <summary>Texels across (longitude).</summary>
    public int Width { get; }

    /// <summary>Texels up (latitude; row 0 is the south).</summary>
    public int Height { get; }

    /// <summary>The abundance (fraction of 1, difficulty multiplier applied) the cold end of the colour ramp stands for: the distribution's minimum.</summary>
    public double LowFraction { get; }

    /// <summary>The abundance the hot end stands for: the distribution's maximum.</summary>
    public double HighFraction { get; }

    /// <summary>The abundance at one texel.</summary>
    public double At(int x, int y) => _fractions[y * Width + x];

    /// <summary>The body-fixed unit direction of a texel's centre (the elevation-map longitude convention, like the vessel's direction in the session).</summary>
    public static Vec3 DirectionOfTexel(int x, int y, int width, int height)
    {
        var longitude = (x + 0.5) / width * 2.0 * System.Math.PI;
        var latitude = (y + 0.5) / height * System.Math.PI - System.Math.PI / 2.0;
        return BodyFixedFrame.FromElevationSpherical(latitude, longitude, 1.0);
    }

    /// <summary>The raster of a resource on a body; null where the distribution puts none (or the multiplier is 0).</summary>
    public static AbundanceOverlayMap? Build(int seed, string bodyName, string resource, AbundanceDistribution distribution, double multiplier, int width = MapResolution)
    {
        if (distribution.IsNone || !ResourceAbundanceField.IsPresent(seed, bodyName, resource, distribution) || multiplier <= 0.0)
            return null;
        var height = System.Math.Max(1, width / 2);
        var values = new float[width * height];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                values[y * width + x] = (float)(ResourceAbundanceField.FractionAt(seed, bodyName, resource, distribution, DirectionOfTexel(x, y, width, height)) * multiplier);
        return new AbundanceOverlayMap(width, height, values, distribution.MinAbundance / 100.0 * multiplier, distribution.MaxAbundance / 100.0 * multiplier);
    }

    /// <summary>The ramp position 0..1 of an abundance between the cold and the hot end.</summary>
    public double RampPosition(double fraction) =>
        HighFraction - LowFraction <= 1e-12 ? 0.5 : System.Math.Clamp((fraction - LowFraction) / (HighFraction - LowFraction), 0.0, 1.0);

    private static readonly (byte R, byte G, byte B)[] Stops =
    {
        (40, 70, 200),   // low: blue
        (40, 200, 220),  // cyan
        (80, 205, 80),   // green
        (245, 225, 60),  // yellow
        (235, 55, 45),   // high: red
    };

    /// <summary>The colour of a ramp position: blue through cyan, green and yellow to red, at <see cref="Alpha"/>.</summary>
    public static (byte R, byte G, byte B, byte A) Colour(double t)
    {
        var p = System.Math.Clamp(t, 0.0, 1.0) * (Stops.Length - 1);
        var i = System.Math.Min((int)p, Stops.Length - 2);
        var f = p - i;
        byte Mix(byte a, byte b) => (byte)System.Math.Round(a + (b - a) * f);
        return (Mix(Stops[i].R, Stops[i + 1].R), Mix(Stops[i].G, Stops[i + 1].G), Mix(Stops[i].B, Stops[i + 1].B), Alpha);
    }

    /// <summary>The raster as RGBA bytes, row 0 first (the south), for a texture.</summary>
    public byte[] ToRgba()
    {
        var bytes = new byte[Width * Height * 4];
        for (var i = 0; i < _fractions.Length; i++)
        {
            var (r, g, b, a) = Colour(RampPosition(_fractions[i]));
            bytes[i * 4] = r;
            bytes[i * 4 + 1] = g;
            bytes[i * 4 + 2] = b;
            bytes[i * 4 + 3] = a;
        }
        return bytes;
    }
}
