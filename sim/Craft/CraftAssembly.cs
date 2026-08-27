using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>One part instance in a rigid craft assembly snapshot (editor/assembly space).</summary>
public readonly record struct CraftAssemblyPart(
    string PartInstanceId,
    string PartName,
    Pose LocalPose,
    double? Mass);

/// <summary>
/// Rigid bookkeeping snapshot of a craft: per-part poses from craft <c>pos</c>/<c>rot</c>
/// and mass-weighted centre of mass. No joint solver.
/// </summary>
public sealed class CraftAssembly
{
    public CraftAssembly(
        int rootIndex,
        IReadOnlyList<CraftAssemblyPart> parts,
        Vec3 centreOfMass,
        IReadOnlyList<string> unresolvedLinks)
    {
        RootIndex = rootIndex;
        Parts = parts ?? throw new ArgumentNullException(nameof(parts));
        CentreOfMass = centreOfMass;
        UnresolvedLinks = unresolvedLinks ?? Array.Empty<string>();
    }

    /// <summary>Index of the first PART (document order); treated as root for bookkeeping.</summary>
    public int RootIndex { get; }

    public IReadOnlyList<CraftAssemblyPart> Parts { get; }

    /// <summary>
    /// Mass-weighted CoM over parts with known positive catalogue mass.
    /// If no positive masses: average of part positions; if no parts: origin.
    /// </summary>
    public Vec3 CentreOfMass { get; }

    /// <summary>Link tokens that did not match any part instance id (warnings only).</summary>
    public IReadOnlyList<string> UnresolvedLinks { get; }

    /// <summary>
    /// Build assembly from craft file poses. Catalogue optional (masses null when absent).
    /// Missing pos → origin; missing/invalid rot → identity (0,0,0,1).
    /// </summary>
    public static CraftAssembly Build(
        CraftDocument craft,
        IReadOnlyDictionary<string, PartDefinition>? catalogue = null)
    {
        Guard.ThrowIfNull(craft);
        if (craft.Parts.Count == 0)
            return new CraftAssembly(0, Array.Empty<CraftAssemblyPart>(), Vec3.Zero, Array.Empty<string>());

        var idSet = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in craft.Parts)
            idSet.Add(p.PartValue);

        var parts = new List<CraftAssemblyPart>(craft.Parts.Count);
        var unresolved = new List<string>();
        var unresolvedSet = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < craft.Parts.Count; i++)
        {
            var cp = craft.Parts[i];
            var pose = ReadPose(cp);
            double? mass = null;
            if (catalogue is not null
                && catalogue.TryGetValue(cp.GetPartName(), out var def)
                && def.Mass is double m
                && m > 0)
                mass = m;

            parts.Add(new CraftAssemblyPart(cp.PartValue, cp.GetPartName(), pose, mass));

            foreach (var link in cp.Links)
            {
                if (!idSet.Contains(link) && unresolvedSet.Add(link))
                    unresolved.Add(link);
            }
        }

        var com = ComputeCom(parts);
        return new CraftAssembly(rootIndex: 0, parts, com, unresolved);
    }

    public static CraftAssembly Build(CraftDocument craft, PartCatalogue catalogue) =>
        Build(craft, catalogue.ByName);

    private static Pose ReadPose(CraftPart part)
    {
        var posArr = part.Position;
        var pos = posArr is { Length: 3 }
            ? new Vec3(posArr[0], posArr[1], posArr[2])
            : Vec3.Zero;

        var rotArr = part.Rotation;
        Quat rot;
        if (rotArr is { Length: 4 })
            rot = new Quat(rotArr[0], rotArr[1], rotArr[2], rotArr[3]);
        else
            rot = Quat.Identity;

        return new Pose(pos, rot);
    }

    // --- Assembly frame → vessel body frame mapping ---
    // Assembly +Y (stack/nose) → body +Z (forward/nose).
    // B is the fixed quaternion for this change of basis: 90° about +X.
    // Positions: p' = B.Rotate(p).  Orientations: q' = B * q * B.Inverse (conjugation).
    // See docs/09-simulation-core.md §1.1.1.

    /// <summary>
    /// Change-of-basis quaternion: assembly +Y → body +Z.
    /// 90° about +X. Only assembly +Y is pinned by corpus evidence; the other
    /// two axes follow from this single constraint (assembly +Z → body −Y, +X → +X).
    /// </summary>
    public static Quat AssemblyToBodyBasis { get; } =
        Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI / 2.0);

    /// <summary>Map an assembly-frame position to vessel-body frame.</summary>
    public static Vec3 AssemblyToBodyPosition(Vec3 assemblyPos) =>
        AssemblyToBodyBasis.Rotate(assemblyPos);

    /// <summary>
    /// Map an assembly-frame orientation to vessel-body frame via conjugation
    /// (<c>q' = B * q * B.Inverse</c>), not composition. Identity in → identity out.
    /// </summary>
    public static Quat AssemblyToBodyOrientation(Quat assemblyRot) =>
        (AssemblyToBodyBasis * assemblyRot * AssemblyToBodyBasis.Inverse).Normalized;

    /// <summary>Map a full assembly-frame pose to vessel-body frame.</summary>
    public static Pose AssemblyToBodyPose(Pose assemblyPose) =>
        new(AssemblyToBodyPosition(assemblyPose.Position),
            AssemblyToBodyOrientation(assemblyPose.Rotation));

    /// <summary>
    /// Inverse of <see cref="AssemblyToBodyPosition"/>: vessel-body frame back to assembly frame.
    /// </summary>
    public static Vec3 BodyToAssemblyPosition(Vec3 bodyPos) =>
        AssemblyToBodyBasis.Inverse.Rotate(bodyPos);

    /// <summary>
    /// Inverse of <see cref="AssemblyToBodyOrientation"/> (<c>q = B.Inverse * q' * B</c>).
    /// Needed because attach-node mating done directly against a placed part's *rendered* (body)
    /// transform — using each node's raw, un-B-converted local vectors — does not survive a
    /// forward re-conversion of the resulting pose back through <c>AssemblyToBodyPose</c> for a
    /// second part related to it by geometry rather than by an authored <c>.craft</c> value: a
    /// node's local position/direction are not themselves reinterpreted through <c>B</c>, so
    /// <c>AssemblyToBodyOrientation</c>'s conjugation only preserves a node-to-node "touching"
    /// relationship when both sides are already expressed in the same frame it was computed in.
    /// Computing the attach pose directly in body space (matching the parent's actual rendered
    /// transform) and converting *that* back to assembly space with this method — rather than
    /// mating in assembly space and converting forward — keeps the two frames from disagreeing
    /// about where the node ends up.
    /// </summary>
    public static Quat BodyToAssemblyOrientation(Quat bodyRot) =>
        (AssemblyToBodyBasis.Inverse * bodyRot * AssemblyToBodyBasis).Normalized;

    /// <summary>Map a full vessel-body-frame pose back to assembly frame.</summary>
    public static Pose BodyToAssemblyPose(Pose bodyPose) =>
        new(BodyToAssemblyPosition(bodyPose.Position),
            BodyToAssemblyOrientation(bodyPose.Rotation));

    /// <summary>
    /// Mass-weighted CoM rule shared with <c>EditorAssemblyDraft.Snapshot</c>
    /// (docs/plans/017-editor-catalogue-and-attach.md Block 2) — <c>internal</c>, not
    /// <c>private</c>, purely so that in-assembly reuse does not need a second copy of this
    /// formula. Not part of the public surface.
    /// </summary>
    internal static Vec3 ComputeCom(IReadOnlyList<CraftAssemblyPart> parts)
    {
        if (parts.Count == 0)
            return Vec3.Zero;

        double massSum = 0;
        var weighted = Vec3.Zero;
        foreach (var p in parts)
        {
            if (p.Mass is double m && m > 0)
            {
                massSum += m;
                weighted += p.LocalPose.Position * m;
            }
        }

        if (massSum > 0)
            return weighted / massSum;

        // No known positive mass: average of positions
        var sum = Vec3.Zero;
        foreach (var p in parts)
            sum += p.LocalPose.Position;
        return sum / parts.Count;
    }
}
