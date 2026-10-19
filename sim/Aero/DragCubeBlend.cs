// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Geometry;
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Aero;

/// <summary>
/// Linear blending between two drag cubes (plan 050). Used to smooth deployment transitions
/// where switching instantly between cube labels would create unrealistic drag jumps.
/// </summary>
public static class DragCubeBlend
{
    /// <summary>
    /// Linearly blend two drag cubes by a factor t (clamped to [0, 1]).
    /// When t=0, returns a cube equivalent to <paramref name="from"/>.
    /// When t=1, returns a cube equivalent to <paramref name="to"/>.
    /// </summary>
    /// <param name="from">Starting cube (t=0).</param>
    /// <param name="to">Ending cube (t=1).</param>
    /// <param name="t">Blend factor, clamped to [0, 1].</param>
    /// <returns>A blended drag cube.</returns>
    public static DragCube Blend(DragCube from, DragCube to, double t)
    {
        Guard.ThrowIfNull(from);
        Guard.ThrowIfNull(to);

        // Clamp t to [0, 1].
        t = System.Math.Clamp(t, 0.0, 1.0);

        // Blend the six faces linearly.
        var blendedFaces = new DragCubeFace[6];
        for (var i = 0; i < 6; i++)
        {
            var faceFrom = from.Faces[i];
            var faceTo = to.Faces[i];
            var blendedArea = faceFrom.Area + (faceTo.Area - faceFrom.Area) * t;
            var blendedCoeff = faceFrom.Coefficient + (faceTo.Coefficient - faceFrom.Coefficient) * t;
            var blendedLength = faceFrom.Length + (faceTo.Length - faceFrom.Length) * t;
            blendedFaces[i] = new DragCubeFace(blendedArea, blendedCoeff, blendedLength);
        }

        // Blend centre and extent linearly.
        var centreFrom = from.Centre;
        var centreTo = to.Centre;
        var blendedCentre = new Vec3d(
            centreFrom.X + (centreTo.X - centreFrom.X) * t,
            centreFrom.Y + (centreTo.Y - centreFrom.Y) * t,
            centreFrom.Z + (centreTo.Z - centreFrom.Z) * t);

        var extentFrom = from.Extent;
        var extentTo = to.Extent;
        var blendedExtent = new Vec3d(
            extentFrom.X + (extentTo.X - extentFrom.X) * t,
            extentFrom.Y + (extentTo.Y - extentFrom.Y) * t,
            extentFrom.Z + (extentTo.Z - extentFrom.Z) * t);

        // Label of the nearer end: the label is an opaque name, and nothing downstream parses it.
        return new DragCube(t < 0.5 ? from.Label : to.Label, blendedFaces, blendedCentre, blendedExtent);
    }

    /// <summary>
    /// A variant's cube with a jettison shroud on its fairing node (plan 396). The shipped data stores the shroud only for the
    /// default variant: its <c>Fairing</c> cube, beside a <c>Clean</c> cube that equals the default variant's own cube
    /// (<c>[C]</c> over the 11 parts with both families). For another variant the shroud's contribution is taken as the
    /// difference <c>Fairing - Clean</c>, added to the variant's cube face by face (areas, coefficients, lengths) and to its
    /// centre and extent; <c>[H]</c>: no shipped cube holds that combination. For the default variant it returns a cube equal
    /// to <paramref name="fairing"/>. Areas, coefficients, lengths and extents stay non-negative.
    /// </summary>
    public static DragCube WithShroud(DragCube variant, DragCube clean, DragCube fairing)
    {
        Guard.ThrowIfNull(variant);
        Guard.ThrowIfNull(clean);
        Guard.ThrowIfNull(fairing);
        var faces = new DragCubeFace[6];
        for (var i = 0; i < 6; i++)
        {
            var v = variant.Faces[i];
            var c = clean.Faces[i];
            var f = fairing.Faces[i];
            faces[i] = new DragCubeFace(
                System.Math.Max(0, v.Area + f.Area - c.Area),
                System.Math.Max(0, v.Coefficient + f.Coefficient - c.Coefficient),
                System.Math.Max(0, v.Length + f.Length - c.Length));
        }
        var centre = new Vec3d(variant.Centre.X + fairing.Centre.X - clean.Centre.X,
            variant.Centre.Y + fairing.Centre.Y - clean.Centre.Y, variant.Centre.Z + fairing.Centre.Z - clean.Centre.Z);
        var extent = new Vec3d(System.Math.Max(0, variant.Extent.X + fairing.Extent.X - clean.Extent.X),
            System.Math.Max(0, variant.Extent.Y + fairing.Extent.Y - clean.Extent.Y),
            System.Math.Max(0, variant.Extent.Z + fairing.Extent.Z - clean.Extent.Z));
        return new DragCube(fairing.Label, faces, centre, extent);
    }

    /// <summary>Stock chute cube labels (byte-matched data literals from <c>PartDatabase.cfg</c>).</summary>
    public const string PackedLabel = "PACKED", SemiDeployedLabel = "SEMIDEPLOYED", DeployedLabel = "DEPLOYED";

    /// <summary>
    /// Deployable cube labels (plan 111; byte-matched data literals from <c>PartDatabase.cfg</c>): gear and
    /// landing legs use <c>Retracted</c>/<c>Deployed</c>; antennas, radiators and panels use
    /// <c>RETRACTED</c>/<c>EXTENDED_A</c> (or <c>EXTENDED_B</c> when there is no A).
    /// </summary>
    public const string GearRetractedLabel = "Retracted", GearDeployedLabel = "Deployed",
        ExtendableRetractedLabel = "RETRACTED", ExtendedALabel = "EXTENDED_A", ExtendedBLabel = "EXTENDED_B";

    /// <summary>
    /// The cube a deployable part flies with when it is <paramref name="fractionTowardExtended"/> of the way
    /// to extended (plan 111): the retracted cube at 0, the extended one at 1, a linear blend between
    /// (<c>[H]</c>: the data gives the end states, not the path). The fraction is clamped to [0, 1].
    /// Null when the part's labels are neither family, so the caller keeps the ordinary label choice.
    /// </summary>
    public static DragCube? ForDeployFraction(PartDragCubes cubes, double fractionTowardExtended)
    {
        Guard.ThrowIfNull(cubes);
        var map = cubes.ByLabel;
        DragCube? retracted, extended;
        if (map.TryGetValue(GearRetractedLabel, out retracted) && map.TryGetValue(GearDeployedLabel, out extended))
        {
            // gear family
        }
        else if (map.TryGetValue(ExtendableRetractedLabel, out retracted)
                 && (map.TryGetValue(ExtendedALabel, out extended) || map.TryGetValue(ExtendedBLabel, out extended)))
        {
            // antenna / radiator / panel family
        }
        else
        {
            return null;
        }

        return Blend(retracted, extended, System.Math.Clamp(fractionTowardExtended, 0.0, 1.0));
    }

    /// <summary>
    /// The cube a generic-animation part (bay, shield, heat shield, ...) flies at animation position
    /// <paramref name="animationFraction"/> (plan 193 M3): cube <c>B</c> at position 0, cube <c>A</c> at position 1 (the closed
    /// pose for a module with <c>closedPosition = 1</c>, the open one otherwise), a linear blend between
    /// (<c>[H]</c> path, <c>[P]</c> end mapping from the M1 census). Clamped to [0, 1]. Null when the part lacks either
    /// label. Kept apart from <see cref="ForDeployFraction"/> because <c>A</c>/<c>B</c> are common labels on parts that
    /// have no animation: the caller applies this only to parts with a <c>ModuleAnimateGeneric</c> block.
    /// </summary>
    public static DragCube? ForAnimateGenericFraction(PartDragCubes cubes, double animationFraction)
    {
        Guard.ThrowIfNull(cubes);
        if (!cubes.ByLabel.TryGetValue(AnimateGenericDeploy.TimeZeroCubeLabel, out var closed)
            || !cubes.ByLabel.TryGetValue(AnimateGenericDeploy.TimeOneCubeLabel, out var open))
            return null;
        return Blend(closed, open, System.Math.Clamp(animationFraction, 0.0, 1.0));
    }

    /// <summary>
    /// The cube a surface drill flies at deploy fraction <paramref name="fractionDeployed"/> (plan 208): <c>DEPLOY_B</c> stowed
    /// at 0, <c>DEPLOY_A</c> deployed at 1, a linear blend between ([H]: the two cubes have equal total face area on both
    /// drills, so the choice changes the shape, not the area; docs/25 §3). Null when the part lacks either label.
    /// </summary>
    public static DragCube? ForAnimationGroupFraction(PartDragCubes cubes, double fractionDeployed)
    {
        Guard.ThrowIfNull(cubes);
        if (!cubes.ByLabel.TryGetValue(AnimationGroupData.RetractedCubeLabel, out var stowed)
            || !cubes.ByLabel.TryGetValue(AnimationGroupData.DeployedCubeLabel, out var deployed))
            return null;
        return Blend(stowed, deployed, System.Math.Clamp(fractionDeployed, 0.0, 1.0));
    }

    /// <summary>
    /// Control-surface cube labels (plan 125; byte-matched data literals from <c>PartDatabase.cfg</c>): all 15 control
    /// surfaces and the airbrake ship these three.
    /// </summary>
    public const string NeutralLabel = "neutral", FullDeflectionPosLabel = "fullDeflectionPos",
        FullDeflectionNegLabel = "fullDeflectionNeg";

    /// <summary>
    /// The cube a control surface flies with when deflected <paramref name="deflectionRadians"/> of a full
    /// <paramref name="rangeRadians"/> (plan 125): <c>neutral</c> at zero, blended linearly toward
    /// <c>fullDeflectionPos</c> for a positive deflection (in the lifting-surface sampler's angle-of-attack sense)
    /// and <c>fullDeflectionNeg</c> for a negative one, at fraction <c>|d| / range</c> (<c>[H]</c>: the data gives the
    /// end states, not the path). Null when the part lacks any of the three labels or the range is not positive.
    /// </summary>
    public static DragCube? ForDeflection(PartDragCubes cubes, double deflectionRadians, double rangeRadians)
    {
        Guard.ThrowIfNull(cubes);
        if (rangeRadians <= 0)
            return null;
        var map = cubes.ByLabel;
        if (!map.TryGetValue(NeutralLabel, out var neutral)
            || !map.TryGetValue(FullDeflectionPosLabel, out var pos)
            || !map.TryGetValue(FullDeflectionNegLabel, out var neg))
            return null;
        var fraction = System.Math.Clamp(System.Math.Abs(deflectionRadians) / rangeRadians, 0.0, 1.0);
        return Blend(neutral, deflectionRadians >= 0 ? pos : neg, fraction);
    }

    /// <summary>
    /// The cube a chute flies with in <paramref name="state"/> (plan 050): packed while stowed, armed
    /// or cut; semi-deployed and deployed when settled; a linear blend across each opening
    /// transition (<c>[H]</c>: the data gives the end states, not the path). Null when the part
    /// lacks a needed label, so the caller falls back to the ordinary label choice.
    /// </summary>
    /// <summary>
    /// Exponent on the opening fraction for the semi-deployed → deployed blend (plan 203). 1 is the plain linear blend.
    /// Settable so the harness can sweep it against the reference opening traces.
    /// </summary>
    public static double FullOpeningExponent { get; set; } = 1.0;

    /// <summary>
    /// In-flight drag factor on a chute's <c>DEPLOYED</c> cube (plan 204), <c>[P]</c>, a fit with no mechanism. The Mk1 pod +
    /// <c>parachuteSingle</c> descends at 5.58 m/s at ρ 1.085 in the reconstruction (5.26 m/s at sea level), which needs drag/q
    /// ≈ 546 m², while its lone deployed cube gives 336 m² there and here alike
    /// (<c>OBS-2026-10-12-single-chute-descent-reconstruction</c>, <c>OBS-2026-10-12-reference-readings-reconstruction</c> §3).
    /// It is the only stock canopy whose side faces exceed its axial faces. <c>parachuteLarge</c> already lands at the
    /// shipped game's 4.8 m/s unscaled, so the factor is per part, not shared. Every other chute is 1.
    /// </summary>
    public static double DeployedDragScale(string? partName) =>
        string.Equals(partName, SingleChutePartName, System.StringComparison.Ordinal) ? SingleChuteDeployedDragScale : 1.0;

    /// <summary>Part name the plan 204 fit applies to (a byte-matched data literal).</summary>
    public const string SingleChutePartName = "parachuteSingle";

    /// <summary>Plan 204 fit: (6.70 / 5.26)² ≈ 1.62 on the whole craft, the canopy carrying nearly all of it.</summary>
    public const double SingleChuteDeployedDragScale = 1.65;

    /// <summary><paramref name="cube"/> with every face area multiplied by <paramref name="scale"/>.</summary>
    public static DragCube ScaleArea(DragCube cube, double scale)
    {
        Guard.ThrowIfNull(cube);
        if (scale == 1.0)
            return cube;
        var faces = new DragCubeFace[6];
        for (var i = 0; i < 6; i++)
            faces[i] = new DragCubeFace(cube.Faces[i].Area * scale, cube.Faces[i].Coefficient, cube.Faces[i].Length);
        return new DragCube(cube.Label, faces, cube.Centre, cube.Extent);
    }

    public static DragCube? ForParachuteState(ParachuteState state, PartDragCubes cubes, double deployedDragScale = 1.0)
    {
        Guard.ThrowIfNull(cubes);
        DragCube? Get(string label) => cubes.ByLabel.TryGetValue(label, out var c)
            ? label == DeployedLabel ? ScaleArea(c, deployedDragScale) : c
            : null;

        switch (state.Phase)
        {
            case ParachutePhase.SemiDeploying:
                return Get(PackedLabel) is { } packed && Get(SemiDeployedLabel) is { } semi
                    ? Blend(packed, semi, state.DeployFraction)
                    : null;
            case ParachutePhase.SemiDeployed:
                return Get(SemiDeployedLabel);
            case ParachutePhase.Deploying:
                return Get(SemiDeployedLabel) is { } from && Get(DeployedLabel) is { } to
                    ? Blend(from, to, System.Math.Pow(System.Math.Clamp(state.DeployFraction, 0.0, 1.0), FullOpeningExponent))
                    : null;
            case ParachutePhase.Deployed:
                return Get(DeployedLabel);
            default:
                return Get(PackedLabel);
        }
    }
}
