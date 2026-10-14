// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Geometry;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Aero;

/// <summary>
/// One payload fairing of a vessel (plan 131): the part, the drag cube it flies while its shell is closed, and the parts
/// inside the shell. Built once per part list by <see cref="DragOcclusion.Compute"/>; <see cref="FairingAero.Apply"/>
/// turns it into the per-step shielding.
/// </summary>
/// <param name="FairingInstanceId">The fairing part's instance id.</param>
/// <param name="ShellCube">The synthesized drag cube of the closed shell (<see cref="FairingAero.BuildShellCube"/>).</param>
/// <param name="EnclosedPartIds">Instance ids of the parts whose drag-cube boxes lie inside the shell.</param>
public sealed record FairingEnclosure(string FairingInstanceId, DragCube ShellCube, IReadOnlyList<string> EnclosedPartIds);

/// <summary>
/// Payload fairings in the drag model (plan 131). A closed fairing shields every part inside its shell from the flow and
/// flies the drag of its own smooth shell instead of the drag of its base plate; a deployed fairing (its stage fired, or
/// its action) does neither and the payload meets the air.
/// </summary>
/// <remarks>
/// <para><b>The rules below are <c>[H]</c></b>: the shipped data names the shell's profile, not how the original reads
/// it for drag.</para>
/// <para><b>Enclosure.</b> A part is inside when all 8 corners of its drag-cube box lie within the body of revolution:
/// in the fairing's own frame (origin at the part, +Y the axis) each corner's height is in
/// <c>[-margin, MaxHeight + margin]</c> and its radial distance is at most <c>r(h) + margin</c>, with <c>r</c>
/// interpolated and held at the end radii inside the margin. A part with no cube counts as a point at its origin. The
/// fairing itself, and any other fairing, is never enclosed. The margin is <see cref="EnclosureMarginMetres"/>.</para>
/// <para><b>Shell cube.</b> Faces in the part's axes, +Y the shell axis:
/// the top face (+Y) has the frontal area <c>pi * r_max^2</c> and a coefficient that follows the taper,
/// <c>0.1 + 0.9 * (r_top / r_max)^2</c>: a shell that closes to a point (<c>r_top</c> near zero) is 0.1, a flat-topped
/// one (<c>r_top = r_max</c>) is 1.0. The bottom face (-Y) is the part's own bottom face, area and coefficient, so the
/// occlusion by what is below is unchanged. The four side faces each have the profile's silhouette area
/// (<see cref="FairingShell.SideProjectedArea"/>), with the part's own mean side coefficient. The cube's centre is on
/// the axis at the silhouette's centroid height, so side drag acts where the shell's area is.</para>
/// <para><b>Deploy.</b> A fairing part is deployed when its instance id is in the vessel's activated set. The panels
/// are not debris: the shell just stops being applied.</para>
/// </remarks>
public static class FairingAero
{
    /// <summary>
    /// Label of the synthetic shell cube. Every cube is shaped by its coefficients again (plan 174), so the shell's taper
    /// coefficient applies as plan 131 designed. Plan 173's <c>GDLV3</c> comparison (4,887 N with the taper credit against 26,327 N
    /// reference) used flattened reference cubes (<c>OBS-2026-10-11</c> section 4.8) and is not a reference.
    /// </summary>
    public const string ShellCubeLabel = "Shell";

    /// <summary>How far outside the profile a box corner may sit and still count as inside, m [H].</summary>
    public const double EnclosureMarginMetres = 0.1;

    /// <summary>The coefficient of the shell's top face for a taper ratio <c>r_top / r_max</c> (see the type remarks).</summary>
    public static double TopCoefficient(double topRadius, double maxRadius)
    {
        if (maxRadius <= 0)
            return 1.0;
        var ratio = System.Math.Clamp(topRadius / maxRadius, 0.0, 1.0);
        return 0.1 + 0.9 * ratio * ratio;
    }

    /// <summary>The drag cube of the closed shell (see the type remarks), built from the profile and the part's own cube.</summary>
    public static DragCube BuildShellCube(FairingShell shell, DragCube own)
    {
        Guard.ThrowIfNull(shell);
        Guard.ThrowIfNull(own);

        var frontal = System.Math.PI * shell.MaxRadius * shell.MaxRadius;
        var side = shell.SideProjectedArea();
        // The part's own side faces (X and Z pairs) say how rough a side of this part is.
        var sideCoefficient = 0.0;
        var sideCount = 0;
        foreach (var i in new[] { 0, 1, 4, 5 })
        {
            if (own.Faces[i].Area > 0)
            {
                sideCoefficient += own.Faces[i].Coefficient;
                sideCount++;
            }
        }
        sideCoefficient = sideCount > 0 ? sideCoefficient / sideCount : 0.7;

        var sideFace = new DragCubeFace(side, sideCoefficient, own.Faces[0].Length);
        var top = new DragCubeFace(frontal, TopCoefficient(shell.TopRadius, shell.MaxRadius), own.Faces[2].Length);
        var faces = new[] { sideFace, sideFace, top, own.Faces[3], sideFace, sideFace };

        var height = SilhouetteCentroidHeight(shell);
        var span = shell.MaxHeight - shell.Profile[0].Height;
        return new DragCube(ShellCubeLabel, faces, new Vec3d(0, height, 0),
            new Vec3d(2 * shell.MaxRadius, span, 2 * shell.MaxRadius));
    }

    /// <summary>Height above the base of the centroid of the profile's silhouette, m.</summary>
    private static double SilhouetteCentroidHeight(FairingShell shell)
    {
        double moment = 0, area = 0;
        for (var i = 1; i < shell.Profile.Count; i++)
        {
            var a = shell.Profile[i - 1];
            var b = shell.Profile[i];
            var dh = b.Height - a.Height;
            var strip = (a.Radius + b.Radius) * dh;
            area += strip;
            moment += strip * 0.5 * (a.Height + b.Height);
        }
        return area > 1e-9 ? moment / area : 0.5 * (shell.Profile[0].Height + shell.MaxHeight);
    }

    /// <summary>
    /// True when a point in the fairing's frame (origin at the part, +Y the axis) is inside the shell's body of revolution,
    /// within <see cref="EnclosureMarginMetres"/>.
    /// </summary>
    public static bool Contains(FairingShell shell, Vec3 pointInFairingFrame)
    {
        Guard.ThrowIfNull(shell);
        var h = pointInFairingFrame.Y;
        var first = shell.Profile[0].Height;
        if (h < first - EnclosureMarginMetres || h > shell.MaxHeight + EnclosureMarginMetres)
            return false;
        var r = shell.RadiusAt(System.Math.Clamp(h, first, shell.MaxHeight)) ?? 0.0;
        var radial = System.Math.Sqrt(pointInFairingFrame.X * pointInFairingFrame.X
            + pointInFairingFrame.Z * pointInFairingFrame.Z);
        return radial <= r + EnclosureMarginMetres;
    }

    /// <summary>
    /// Every fairing of the vessel with its shell cube and the parts inside it. Assembly frame throughout. Empty when no
    /// part carries a shell. A fairing with no cube of its own is skipped (nothing to take the bottom face from).
    /// </summary>
    /// <param name="parts">The vessel's parts, assembly frame.</param>
    /// <param name="cubes">The drag cube each part flies (index-matched to <paramref name="parts"/>; null for none).</param>
    public static IReadOnlyList<FairingEnclosure> FindEnclosures(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyList<DragCube?> cubes)
    {
        Guard.ThrowIfNull(parts);
        Guard.ThrowIfNull(cubes);
        List<FairingEnclosure>? result = null;
        for (var f = 0; f < parts.Count; f++)
        {
            var fairing = parts[f];
            if (fairing.Fairing is not { } shell || cubes[f] is not { } own)
                continue;

            var toFairing = fairing.LocalPose.Rotation.Inverse;
            var enclosed = new List<string>();
            for (var i = 0; i < parts.Count; i++)
            {
                if (i == f || parts[i].Fairing is not null)
                    continue;
                if (BoxCornersInside(parts[i], cubes[i], fairing, toFairing, shell))
                    enclosed.Add(parts[i].PartInstanceId);
            }
            (result ??= new List<FairingEnclosure>()).Add(
                new FairingEnclosure(fairing.PartInstanceId, BuildShellCube(shell, own), enclosed));
        }
        return result is null ? Array.Empty<FairingEnclosure>() : result;
    }

    private static bool BoxCornersInside(CraftAssemblyPart part, DragCube? cube, CraftAssemblyPart fairing, Quat toFairing,
        FairingShell shell)
    {
        var rot = part.LocalPose.Rotation;
        if (cube is null)
            return Contains(shell, toFairing.Rotate(part.LocalPose.Position - fairing.LocalPose.Position));

        var centre = new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z);
        var half = new Vec3(cube.Extent.X * 0.5, cube.Extent.Y * 0.5, cube.Extent.Z * 0.5);
        for (var sx = -1; sx <= 1; sx += 2)
            for (var sy = -1; sy <= 1; sy += 2)
                for (var sz = -1; sz <= 1; sz += 2)
                {
                    var local = centre + new Vec3(sx * half.X, sy * half.Y, sz * half.Z);
                    var corner = part.LocalPose.Position + rot.Rotate(local);
                    if (!Contains(shell, toFairing.Rotate(corner - fairing.LocalPose.Position)))
                        return false;
                }
        return true;
    }

    /// <summary>
    /// The occlusion for the current fairing state: every fairing not in <paramref name="deployedFairingIds"/> is closed, its
    /// enclosed parts are shielded (<see cref="VesselDragOcclusion.ShieldedParts"/>) and it flies its shell cube
    /// (<see cref="VesselDragOcclusion.ShellCubes"/>). With no fairings, or every one deployed, the inputs are returned
    /// unchanged apart from clearing a stale state. Nothing is allocated for a vessel without fairings.
    /// </summary>
    public static VesselDragOcclusion Apply(VesselDragOcclusion occlusion, IReadOnlyCollection<string>? deployedFairingIds)
    {
        Guard.ThrowIfNull(occlusion);
        if (occlusion.Fairings is not { Count: > 0 } fairings)
            return occlusion;

        HashSet<string>? shielded = null;
        Dictionary<string, DragCube>? shells = null;
        foreach (var fairing in fairings)
        {
            if (deployedFairingIds is not null && deployedFairingIds.Contains(fairing.FairingInstanceId))
                continue;
            (shells ??= new Dictionary<string, DragCube>(StringComparer.Ordinal))[fairing.FairingInstanceId] = fairing.ShellCube;
            foreach (var id in fairing.EnclosedPartIds)
                (shielded ??= new HashSet<string>(StringComparer.Ordinal)).Add(id);
        }
        return occlusion with { ShieldedParts = shielded, ShellCubes = shells };
    }
}
