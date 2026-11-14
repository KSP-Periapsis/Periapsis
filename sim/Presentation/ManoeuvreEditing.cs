// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Presentation;

/// <summary>Where a ray comes closest to a sampled path (plan 270): the time on the path, the point, and how far the ray misses it.</summary>
/// <param name="Ut">Universal time at the closest point (interpolated between the two samples).</param>
/// <param name="Position">The closest point on the path, in the frame the points were mapped to.</param>
/// <param name="Miss">Distance from that point to the ray, in the frame's unit.</param>
/// <param name="Range">Distance along the ray to the point nearest the path.</param>
/// <param name="Segment">Index of the path edge (the edge between sample <c>Segment</c> and the next).</param>
/// <param name="T">Fraction along that edge, 0 to 1.</param>
public readonly record struct PathHit(double Ut, Vec3 Position, double Miss, double Range, int Segment, double T)
{
    /// <summary>The miss as an angle's tangent, as seen from the ray origin: what the screen distance is in proportion to, whatever the zoom.</summary>
    public double Angle => Range > 0.0 ? Miss / Range : double.MaxValue;
}

/// <summary>
/// The manoeuvre-node editing rules both heads call (plan 270; were in the Unity <c>ManoeuvreNodeInteraction</c> and <c>ManoeuvreDeltaVPanel</c>): the closest
/// time on a sampled path to a ray (placing a node on the orbit line and retiming it along its own path), the clamp of a retime, the law that turns the pull on a
/// Δv handle into a rate, the click steps, and the walk between nodes. Pure geometry and arithmetic; screen-space thresholds, mouse handling and drawing stay in the heads.
/// </summary>
public static class ManoeuvreEditing
{
    /// <summary>Pixels of pull at which the rate is <see cref="DragRateAtReference"/> (plan 413).</summary>
    public const double DragReferencePixels = 150.0;

    /// <summary>Δv rate, m/s per second, of a handle pulled <see cref="DragReferencePixels"/> (the old law gave the same 600 there; plan 413).</summary>
    public const double DragRateAtReference = 600.0;

    /// <summary>Exponent of the pull in the drag law: 3 (cubic), so a small pull changes the Δv very little and a long one a great deal (plan 413).</summary>
    public const double DragExponent = 3.0;

    /// <summary>Δv applied by one wheel notch on a handle or a value, m/s (plan 413).</summary>
    public const double ScrollStep = 0.1;

    /// <summary>Multiplier of a wheel step with Alt held (Shift and Ctrl are throttle up and down in flight, so not used).</summary>
    public const double ScrollCoarseMultiplier = 10.0;

    /// <summary>Δv applied by one click on a handle, m/s.</summary>
    public const double ClickStep = 5.0;

    /// <summary>Multiplier of a click step with Shift held.</summary>
    public const double CoarseMultiplier = 20.0;

    /// <summary>Multiplier of a click step with Ctrl held.</summary>
    public const double FineMultiplier = 0.1;

    /// <summary>Axis names by component: 0 prograde, 1 normal, 2 radial.</summary>
    public static readonly string[] AxisNames = { "prograde", "normal", "radial" };

    /// <summary>The axis name the player reads, in the active language (<see cref="AxisNames"/> stay the English ids).</summary>
    public static string AxisLabel(int axis) => Periapsis.Data.Localization.OwnText.Get(axis switch { 0 => "#PERI_man_axis_prograde", 1 => "#PERI_man_axis_normal", _ => "#PERI_man_axis_radial" });

    /// <summary>Length of a node's Δv vector, m/s.</summary>
    public static double DeltaVMagnitude(in ManoeuvreNode node) =>
        System.Math.Sqrt(
            node.DeltaVPrograde * node.DeltaVPrograde
            + node.DeltaVNormal * node.DeltaVNormal
            + node.DeltaVRadial * node.DeltaVRadial);

    /// <summary>The Δv component <paramref name="component"/> (0 prograde, 1 normal, 2 radial) of a node.</summary>
    public static double Component(in ManoeuvreNode node, int component) =>
        component == 0 ? node.DeltaVPrograde : component == 1 ? node.DeltaVNormal : node.DeltaVRadial;

    /// <summary>
    /// The Δv rate, m/s per second, of a handle pulled <paramref name="pullPixels"/> along its own direction (plan 413): <c>600 * (|pull| / 150)^3</c>, signed. Cubic, so a few
    /// pixels of pull is nearly nothing (15 px: 0.6 m/s per second, 30 px: 4.8) and the far end of the gesture winds on fast (75 px: 75, 150 px: 600). Negative for a pull the
    /// other way (it drives the axis back through zero, which is a valid manoeuvre).
    /// </summary>
    public static double DragRate(double pullPixels)
    {
        var ratio = System.Math.Abs(pullPixels) / DragReferencePixels;
        return System.Math.Sign(pullPixels) * DragRateAtReference * System.Math.Pow(ratio, DragExponent);
    }

    /// <summary>
    /// One frame of a held handle: the accumulated Δv after <paramref name="dtSeconds"/> more at the current pull. <paramref name="sign"/> is +1 for the
    /// handle that adds on its axis, -1 for the one that takes away (drag and click both multiply by it, so the two paths cannot disagree on sign).
    /// </summary>
    public static double DragAdvance(double accumulated, double pullPixels, int sign, double dtSeconds) =>
        accumulated + DragRate(pullPixels) * dtSeconds * sign;

    /// <summary>The Δv a click on a handle adds: 5 m/s, times 20 with Shift (coarse), times 0.1 with Ctrl (fine), times the handle's sign.</summary>
    public static double ClickDelta(int sign, bool shift, bool ctrl)
    {
        var step = ClickStep;
        if (shift)
            step *= CoarseMultiplier;
        else if (ctrl)
            step *= FineMultiplier;
        return step * sign;
    }

    /// <summary>The Δv one wheel notch adds (plan 413): 0.1 m/s, times 10 with Alt (Shift and Ctrl are the throttle keys; finer values are typed); <paramref name="notches"/> is +1 for wheel up (more), -1 for wheel down.</summary>
    public static double ScrollDelta(int notches, bool alt)
    {
        var step = ScrollStep;
        if (alt)
            step *= ScrollCoarseMultiplier;
        return step * notches;
    }

    /// <summary>Parses a Δv typed into an axis field: invariant culture, a comma accepted as the decimal mark, a trailing "m/s" and a leading "+" tolerated; false for anything else (and for non-finite values).</summary>
    public static bool TryParseValue(string? text, out double value)
    {
        value = 0.0;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var t = text.Trim();
        if (t.EndsWith("m/s", StringComparison.OrdinalIgnoreCase))
            t = t.Substring(0, t.Length - 3).Trim();
        t = t.Replace(',', '.');
        if (!double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
            || double.IsNaN(parsed) || double.IsInfinity(parsed))
            return false;
        value = parsed;
        return true;
    }

    /// <summary>
    /// Plan 1583: the time a drag adds to the point it finds on a looping path so the node stays on the revolution it was on: whole periods, the number of revolutions
    /// <paramref name="nodeUt"/> lies after <paramref name="pathStartUt"/> (a sampled loop covers one revolution from its start). Zero for a node in the first revolution or a bad period.
    /// </summary>
    public static double RevolutionShift(double nodeUt, double pathStartUt, double periodSeconds)
    {
        if (!double.IsFinite(periodSeconds) || periodSeconds <= 0.0 || !double.IsFinite(nodeUt) || !double.IsFinite(pathStartUt))
            return 0.0;
        var revolutions = System.Math.Floor((nodeUt - pathStartUt) / periodSeconds + 1e-9);
        return revolutions > 0.0 ? revolutions * periodSeconds : 0.0;
    }

    /// <summary>A retimed node's time: never before the present.</summary>
    public static double ClampRetimeUt(double ut, double nowUt) => System.Math.Max(ut, nowUt);

    /// <summary>
    /// Plan 791: where a node goes when it is moved one orbit later (<paramref name="direction"/> above 0) or earlier (below 0): its time plus or minus the orbital
    /// period at the node. Null (the step is disabled) when there is no period (an escape path, a bad period) or when the earlier time would be before <paramref name="nowUt"/>.
    /// </summary>
    public static double? OrbitStepUt(double nodeUt, double periodSeconds, int direction, double nowUt)
    {
        if (direction == 0 || !double.IsFinite(periodSeconds) || periodSeconds <= 0.0)
            return null;
        var ut = direction > 0 ? nodeUt + periodSeconds : nodeUt - periodSeconds;
        return ut < nowUt ? null : ut;
    }

    /// <summary>The node selected after a step of <paramref name="direction"/> (+1 next, -1 previous) from <paramref name="index"/>, wrapping; -1 for an empty plan.</summary>
    public static int StepSelection(int index, int count, int direction)
    {
        if (count <= 0)
            return -1;
        var start = index < 0 ? (direction >= 0 ? -1 : 0) : index;
        return ((start + direction) % count + count) % count;
    }

    /// <summary>The panel's title: "Node 2/3", or "Nodes" with no node selected (plan 1654: the empty panel showed the counter's raw placeholders, two strings sharing one key).</summary>
    public static string TitleText(int selectedIndex, int count) =>
        selectedIndex < 0 || count <= 0
            ? Periapsis.Data.Localization.OwnText.Get("#PERI_man_title")
            : Periapsis.Data.Localization.OwnText.Get("#PERI_man_title_node", (selectedIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), count.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>One axis readout value with its sign: "+12.50", "-3.00", "0.00" (two decimals since plan 413, so a fine step shows).</summary>
    public static string ValueText(double metresPerSecond) =>
        metresPerSecond.ToString("+0.00;-0.00;0.00", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The total line: "total  12.5 m/s".</summary>
    public static string TotalText(double metresPerSecond) =>
        Periapsis.Data.Localization.OwnText.Get("#PERI_man_total", metresPerSecond.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>
    /// The point of a sampled path closest to a ray, by the angle it subtends at the ray's origin (so the nearest in screen space on a pinhole camera): the time there
    /// by interpolation between the two samples either side, the point, and the miss. Edges that change attractor are skipped, and so are those wholly behind the origin.
    /// </summary>
    /// <param name="points">The path's samples (attractor-relative, with their UTs).</param>
    /// <param name="centre">The attractor's position in the same frame as the points before mapping (inertial metres from the display origin).</param>
    /// <param name="toFrame">Maps a point (<c>centre + Relative</c>, metres) to the frame the ray is in (a head's display or world space). Must be linear per edge.</param>
    /// <param name="rayOrigin">Ray origin in that frame.</param>
    /// <param name="rayDirection">Ray direction in that frame (need not be a unit vector).</param>
    /// <param name="hit">The closest point, or default.</param>
    /// <returns>False when the path has fewer than two points or every edge is behind the ray.</returns>
    public static bool TryClosestOnPath(
        IReadOnlyList<ForwardOrbitPath.Point> points, Vec3 centre, Func<Vec3, Vec3> toFrame, Vec3 rayOrigin, Vec3 rayDirection, out PathHit hit)
    {
        hit = default;
        if (points is null || points.Count < 2)
            return false;
        var dLength = rayDirection.Magnitude;
        if (dLength <= 0.0)
            return false;
        var d = rayDirection / dLength;

        var found = false;
        var best = double.MaxValue;
        var a = toFrame(centre + points[0].Relative);
        for (var i = 0; i < points.Count - 1; i++)
        {
            var b = toFrame(centre + points[i + 1].Relative);
            var sameAttractor = points[i].AttractorId == points[i + 1].AttractorId;
            if (sameAttractor && TryEdge(a, b, rayOrigin, d, out var t, out var point, out var miss, out var range))
            {
                var angle = miss / range;
                if (angle < best)
                {
                    best = angle;
                    var p0 = points[i];
                    var p1 = points[i + 1];
                    hit = new PathHit(p0.Ut + (p1.Ut - p0.Ut) * t, point, miss, range, i, t);
                    found = true;
                }
            }
            a = b;
        }
        return found;
    }

    /// <summary>Closest point between the segment a-b and the ray (origin o, unit direction d); false when it lies behind the origin.</summary>
    private static bool TryEdge(Vec3 a, Vec3 b, Vec3 o, Vec3 d, out double t, out Vec3 point, out double miss, out double range)
    {
        var u = b - a;
        var w0 = a - o;
        var uu = Vec3.Dot(u, u);
        var ud = Vec3.Dot(u, d);
        var uw = Vec3.Dot(u, w0);
        var dw = Vec3.Dot(d, w0);
        var denom = uu - ud * ud; // |d| = 1
        t = denom > 1e-12 * System.Math.Max(uu, 1e-300) ? (ud * dw - uw) / denom : 0.0;
        t = System.Math.Clamp(t, 0.0, 1.0);
        point = a + u * t;
        range = Vec3.Dot(point - o, d);
        var onRay = o + d * System.Math.Max(range, 0.0);
        miss = (point - onRay).Magnitude;
        return range > 0.0;
    }
}
