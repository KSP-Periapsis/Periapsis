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

    /// <summary>Stock chute cube labels (byte-matched data literals from <c>PartDatabase.cfg</c>).</summary>
    public const string PackedLabel = "PACKED", SemiDeployedLabel = "SEMIDEPLOYED", DeployedLabel = "DEPLOYED";

    /// <summary>
    /// The cube a chute flies with in <paramref name="state"/> (plan 050): packed while stowed, armed
    /// or cut; semi-deployed and deployed when settled; a linear blend across each opening
    /// transition (<c>[H]</c>: the data gives the end states, not the path). Null when the part
    /// lacks a needed label, so the caller falls back to the ordinary label choice.
    /// </summary>
    public static DragCube? ForParachuteState(ParachuteState state, PartDragCubes cubes)
    {
        Guard.ThrowIfNull(cubes);
        DragCube? Get(string label) => cubes.ByLabel.TryGetValue(label, out var c) ? c : null;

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
                    ? Blend(from, to, state.DeployFraction)
                    : null;
            case ParachutePhase.Deployed:
                return Get(DeployedLabel);
            default:
                return Get(PackedLabel);
        }
    }
}
