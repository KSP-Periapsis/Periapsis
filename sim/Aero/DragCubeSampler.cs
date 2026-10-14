// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Aero;

/// <summary>Result of one <see cref="DragCubeSampler"/> evaluation, in the part frame.</summary>
public readonly struct DragCubeSample
{
    public DragCubeSample(Vec3 force, Vec3 torque, double dragArea, double dynamicPressure)
    {
        Force = force;
        Torque = torque;
        DragArea = dragArea;
        DynamicPressure = dynamicPressure;
    }

    /// <summary>Aerodynamic force in newtons, part frame. Always antiparallel to the velocity direction.</summary>
    public Vec3 Force { get; }

    /// <summary>Torque about the part origin in N·m, part frame (see the type's polarity/lever notes).</summary>
    public Vec3 Torque { get; }

    /// <summary>Summed <c>Σ A·Cd·facing</c> over the six faces, m² — the direction-dependent factor.</summary>
    public double DragArea { get; }

    /// <summary>Dynamic pressure <c>½ρv²</c>, Pa.</summary>
    public double DynamicPressure { get; }
}

/// <summary>
/// Evaluates the drag force and torque of a single <see cref="DragCube"/> against an airflow direction
/// — docs/09-simulation-core.md §1.5's abstract
/// <c>sample_drag_cube(cube, v_dir_part_frame, mach, density) → {F_drag, τ_drag}</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>The composition below is <c>[H]</c> — a hypothesis, not a decoded rule.</b> docs/09 §1.5 states
/// plainly that only the <i>inputs and dimensional roles</i> are fixed by data and that the exact
/// composition with the §1.4 global multipliers "is a formula to pin by observation once". Nothing
/// here is claimed to reproduce the original's numbers, and no byte-exact or stock-exact fidelity is
/// asserted. It is a physically reasonable arrangement in which every curve plays the role its own
/// shipped comment in <c>Physics.cfg</c> gives it, chosen so that a future correction has one obvious
/// place to land.
/// </para>
/// <para>
/// The arrangement, per face <c>i</c> with outward normal <c>n̂ᵢ</c> and airflow direction <c>v̂</c>:
/// </para>
/// <code>
/// cos      = n̂ᵢ · v̂
/// facingᵢ  = max(cos,0)·TIP(mach) + max(−cos,0)·TAIL(mach) + (1−|cos|)·SURFACE(mach)
/// Cdᵢ      = CD(coefficientᵢ) ^ CD_POWER(mach)
/// dragArea = Σᵢ areaᵢ · Cdᵢ · facingᵢ
/// F        = −v̂ · dragArea · ½ρ|v|² · MULTIPLIER(mach) · PSEUDOREYNOLDS(ρ|v|)
///                     · dragMultiplier · dragCubeMultiplier
/// </code>
/// <para><b>Per-curve reasoning</b> (quoted roles are the shipped comments recorded in docs/09 §1.4.2):</para>
/// <list type="bullet">
///   <item><description><c>DRAG_TIP</c> — "when the face points towards the velocity vector". Applied
///   with weight <c>max(n̂·v̂, 0)</c>, which is both the facing test and the geometric projection
///   cosine of that face.</description></item>
///   <item><description><c>DRAG_TAIL</c> — "when the face points away". Applied with weight
///   <c>max(−n̂·v̂, 0)</c>, the same cosine on the leeward side.</description></item>
///   <item><description><c>DRAG_SURFACE</c> — "orthogonal to the velocity vector". Applied with weight
///   <c>1 − |n̂·v̂|</c>, which peaks at grazing flow and vanishes head-on, so the three weights form a
///   partition of unity per face.</description></item>
///   <item><description><c>DRAG_CD</c> — "the final Cd of a given facing is the drag cube Cd evaluated
///   on this curve". Applied per face to that face's stored coefficient (a normalised value in
///   <c>(0,1]</c>, docs/09 §1.5.1), i.e. as a Cd shaping function, not a mach lookup.</description></item>
///   <item><description><c>DRAG_CD_POWER</c> — "then raised to this power, indexed by mach". Applied
///   as the exponent of the shaped Cd, with mach as its abscissa.</description></item>
///   <item><description><c>DRAG_MULTIPLIER</c> — "overall multiplier to drag based on mach". One
///   scalar on the summed result.</description></item>
///   <item><description><c>DRAG_PSEUDOREYNOLDS</c> — "converts a pseudo-Reynolds number (density *
///   velocity) into a multiplier to drag coefficient". Evaluated at <c>ρ·|v|</c> exactly as the
///   comment describes and applied as one further scalar.</description></item>
///   <item><description><c>dragMultiplier</c> and <c>dragCubeMultiplier</c> (§1.4.1) — the two global
///   scalars, both applied once at the end since this is a drag-cube force.</description></item>
/// </list>
/// <para>
/// <b>Interim face-polarity convention (docs/09 §1.5.1 open question Q5a — unresolved).</b> The stored
/// payload pairs faces by axis but nothing in it carries a sign, and the centroid-skew probe was
/// inconclusive (63 of 98). This sampler adopts the convention that <b>the first stored member of each
/// pair is the <c>+</c> face</b>: face indices 0..5 are given outward normals +X, −X, +Y, −Y, +Z, −Z.
/// This is a convention, not a finding. Its practical consequence is bounded: it only matters for a
/// part whose two faces on an axis differ, and swapping it is equivalent to reflecting the airflow
/// direction on that axis. When Q5a closes, this paragraph and <see cref="FaceNormals"/> are the only
/// things that change.
/// </para>
/// <para>
/// <b>Speed is an extra parameter beyond the abstract signature, deliberately.</b> §1.5's signature
/// lists mach and density but a force needs dynamic pressure <c>½ρ|v|²</c>, and mach alone cannot give
/// <c>|v|</c> without a speed of sound this function has no way to know (it depends on the local
/// atmosphere, not on the part). <c>DRAG_PSEUDOREYNOLDS</c> needs <c>ρ·|v|</c> for the same reason.
/// The speed is therefore passed in explicitly rather than reconstructed from a guessed <c>c</c>.
/// </para>
/// <para>
/// <b>Torque</b> is taken as <c>r × F</c> with the lever arm <c>r</c> being the cube's stored bounds
/// centre — i.e. the force is treated as acting at the geometric centre of the part's bounding box,
/// about the part frame's origin. That is also <c>[H]</c>: the true centre of pressure moves with
/// airflow direction and is not something the 24-number payload records.
/// </para>
/// </remarks>
public static class DragCubeSampler
{
    /// <summary>
    /// Outward unit normals assigned to face indices 0..5 under this type's interim polarity
    /// convention (see the remarks — Q5a is open, this ordering is a convention).
    /// </summary>
    public static readonly IReadOnlyList<Vec3> FaceNormals = new[]
    {
        new Vec3(1, 0, 0),
        new Vec3(-1, 0, 0),
        new Vec3(0, 1, 0),
        new Vec3(0, -1, 0),
        new Vec3(0, 0, 1),
        new Vec3(0, 0, -1),
    };

    /// <summary>
    /// Evaluate the cube against an airflow. <paramref name="velocityDirectionPartFrame"/> is the
    /// part's velocity relative to the air, expressed as a direction in the part frame (normalised
    /// internally); the returned force is antiparallel to it.
    /// </summary>
    /// <param name="cube">The decoded cube variant.</param>
    /// <param name="velocityDirectionPartFrame">Velocity direction in the part frame; need not be unit.</param>
    /// <param name="speed">Airspeed magnitude, m/s (see remarks for why this is separate from mach).</param>
    /// <param name="mach">Mach number (abscissa of the mach-indexed curves).</param>
    /// <param name="density">Air density, kg/m³.</param>
    /// <param name="physics">Global scalars and curves from <c>Physics.cfg</c>.</param>
    /// <param name="faceAreaReductions">
    /// Optional per-face area reductions (plan 048 occlusion). When non-null and of length 6, each
    /// face's effective area becomes <c>max(face.Area − reductions[i], 0)</c>. A face fully covered
    /// by an attached part has its area reduced to zero. When null, behaviour is identical to before.
    /// </param>
    public static DragCubeSample Sample(
        DragCube cube,
        Vec3 velocityDirectionPartFrame,
        double speed,
        double mach,
        double density,
        PhysicsConfig physics,
        IReadOnlyList<double>? faceAreaReductions = null)
    {
        Guard.ThrowIfNull(cube);
        Guard.ThrowIfNull(physics);
        if (speed < 0)
            throw new ArgumentOutOfRangeException(nameof(speed));
        if (density < 0)
            throw new ArgumentOutOfRangeException(nameof(density));
        if (mach < 0)
            throw new ArgumentOutOfRangeException(nameof(mach));

        var vHat = velocityDirectionPartFrame.Normalized;
        if (vHat.SqrMagnitude == 0 || speed == 0 || density == 0)
            return new DragCubeSample(Vec3.Zero, Vec3.Zero, 0, 0);

        var curves = DragCurves.For(physics);
        var tip = curves.Tip.Evaluate(mach);
        var surface = curves.Surface.Evaluate(mach);
        var tail = curves.Tail.Evaluate(mach);
        var cdCurve = curves.Cd;
        var cdPower = curves.CdPower.Evaluate(mach);
        var machMultiplier = curves.Multiplier.Evaluate(mach);
        var pseudoReynolds = curves.PseudoReynolds.Evaluate(density * speed);

        var dragArea = 0.0;
        for (var i = 0; i < 6; i++)
        {
            var face = cube.Faces[i];
            var (area, coefficient) = OccludedFace(face, faceAreaReductions, i);

            if (area <= 0)
                continue; // Single-sided surfaces (flags) store an exact 0 on one member of a pair.

            var cos = Vec3.Dot(FaceNormals[i], vHat);
            var windward = cos > 0 ? cos : 0;
            var leeward = cos < 0 ? -cos : 0;
            var grazing = 1 - System.Math.Abs(cos);

            var facing = windward * tip + leeward * tail + grazing * surface;
            if (facing <= 0)
                continue;

            // DRAG_CD extrapolation (plan 054): the curve's last key is (1, 1) with tangent 1, so
            // extrapolating past it makes the curve read as identity for coefficients above 1.
            // Deployed chute faces have Cd 6.5–8.6; without extrapolation they all clamp to 1,
            // losing ~7.5x of drag. Other curves keep the clamp (no evidence for a change).
            var cd = FaceCd(coefficient, cdCurve, cdPower);
            if (double.IsNaN(cd) || double.IsInfinity(cd))
                continue;

            dragArea += area * cd * facing;
        }

        var dynamicPressure = 0.5 * density * speed * speed;
        var magnitude = dragArea
                        * dynamicPressure
                        * machMultiplier
                        * pseudoReynolds
                        * physics.DragMultiplier
                        * physics.DragCubeMultiplier;

        if (magnitude < 0)
            magnitude = 0; // Drag never propels; a negative curve product would be a data problem.

        var force = vHat * -magnitude;
        var centre = new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z);
        var torque = Vec3.Cross(centre, force);
        return new DragCubeSample(force, torque, dragArea, dynamicPressure);
    }

    /// <summary>
    /// A face after occlusion (plan 048 area, plan 206 coefficient) <c>[P]</c>: the covered area leaves at coefficient 1, so
    /// <c>A'·c' = A·c − covered</c> with <c>A' = A − covered</c>, clamped at zero. Reference, mounted <c>MK1Fuselage</c> −Y face
    /// (<c>OBS-2026-10-12-round3-reconstruction</c> 5a): 1.213 m² at 0.9716 with 1.095 m² covered reads 0.118 m² at 0.7081, which
    /// this gives to four digits; its fully covered +Y face reads area 0, coefficient 0. Without a reduction the face is as stored.
    /// </summary>
    private static (double Area, double Coefficient) OccludedFace(DragCubeFace face, IReadOnlyList<double>? reductions, int index)
    {
        if (reductions is null || index >= reductions.Count || reductions[index] <= 0)
            return (face.Area, face.Coefficient);
        var covered = System.Math.Min(reductions[index], face.Area);
        var area = face.Area - covered;
        if (area <= 0)
            return (0, 0);
        var coefficient = (face.Area * face.Coefficient - covered) / area;
        return (area, coefficient > 0 ? coefficient : 0);
    }

    /// <summary>
    /// Per-face Cd factor <c>[P]</c>: every face's Cd is the <c>DRAG_CD</c> curve evaluated at the stored coefficient, raised to
    /// <c>DRAG_CD_POWER</c>. Lone parts, 160 m/s, 500 m air, nose-on, reference lone-part drag (<c>OBS-2026-10-11</c> section 4.9,
    /// "reference" rows, computed from the shipped cube): <c>MK1Fuselage</c> 11,567 N, <c>fuelTank</c> 10,739 N,
    /// <c>pointyNoseConeB</c> 6,191 N, <c>solidBooster1-1</c> 9,583 N. Above 1 (deployed canopies, plan 054) the curve's
    /// extrapolation is kept.
    /// <para><b>Correction (plan 174).</b> Plan 172 made a stored coefficient of 1 or less fly at Cd exactly 1. That rule fitted
    /// readings from a reconstruction whose cubes had been flattened to 1.0 for 402 of 471 parts (section 4.8): with every
    /// face at 1.0 the shaping is moot, so the "Cd 1" fit described the defect, not the shipped game. The rule is withdrawn.</para>
    /// </summary>
    private static double FaceCd(double coefficient, Curves.HermiteCurve cdCurve, double cdPower)
    {
        var shapedCd = cdCurve.Evaluate(coefficient, extrapolate: true);
        if (shapedCd < 0)
            shapedCd = 0;
        return cdPower == 1 ? shapedCd : System.Math.Pow(shapedCd, cdPower);
    }

    /// <summary>
    /// Diagnostic (plan 127): which face carries the most of <see cref="Sample"/>'s drag area for this flow. Repeats
    /// <see cref="Sample"/>'s per-face terms (same occlusion, same curves) and changes nothing it computes.
    /// </summary>
    /// <returns>
    /// The face index 0..5 with the largest <c>area·Cd·facing</c> term (-1 when none contributes), that face's area
    /// after occlusion, its raw area, its share of the summed drag area, the summed drag area itself, and the
    /// projected windward area <c>Σ area·max(cos, 0)</c> (after occlusion).
    /// </returns>
    public static (int Face, double Area, double RawArea, double Share, double DragArea, double ProjectedArea) DominantFace(
        DragCube cube,
        Vec3 velocityDirectionPartFrame,
        double speed,
        double mach,
        double density,
        PhysicsConfig physics,
        IReadOnlyList<double>? faceAreaReductions = null)
    {
        Guard.ThrowIfNull(cube);
        Guard.ThrowIfNull(physics);

        var vHat = velocityDirectionPartFrame.Normalized;
        if (vHat.SqrMagnitude == 0 || speed == 0 || density == 0)
            return (-1, 0, 0, 0, 0, 0);

        var curves = DragCurves.For(physics);
        var tip = curves.Tip.Evaluate(mach);
        var surface = curves.Surface.Evaluate(mach);
        var tail = curves.Tail.Evaluate(mach);
        var cdPower = curves.CdPower.Evaluate(mach);

        var best = -1;
        var bestTerm = 0.0;
        var bestArea = 0.0;
        var total = 0.0;
        var projected = 0.0;
        for (var i = 0; i < 6; i++)
        {
            var (area, coefficient) = OccludedFace(cube.Faces[i], faceAreaReductions, i);
            if (area <= 0)
                continue;

            var cos = Vec3.Dot(FaceNormals[i], vHat);
            var windward = cos > 0 ? cos : 0;
            var leeward = cos < 0 ? -cos : 0;
            var grazing = 1 - System.Math.Abs(cos);
            projected += area * windward;

            var facing = windward * tip + leeward * tail + grazing * surface;
            if (facing <= 0)
                continue;

            var cd = FaceCd(coefficient, curves.Cd, cdPower);
            if (double.IsNaN(cd) || double.IsInfinity(cd))
                continue;

            var term = area * cd * facing;
            total += term;
            if (term > bestTerm)
            {
                bestTerm = term;
                best = i;
                bestArea = area;
            }
        }

        var raw = best >= 0 ? cube.Faces[best].Area : 0;
        return (best, bestArea, raw, total > 0 ? bestTerm / total : 0, total, projected);
    }
}
