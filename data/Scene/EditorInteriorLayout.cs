// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Periapsis.Data.Model;

namespace Periapsis.Data.Scene;

/// <summary>A light the editor keeps from the interior's authored ones: its node, whether it is the one per-pixel light (the others are vertex lights in a head that has the distinction), its position in the room frame and the way it points (a spot's axis).</summary>
public sealed record EditorKeptLight(ObjectNode Node, bool PerPixel, double WorldX, double WorldY, double WorldZ, double ForwardX, double ForwardY, double ForwardZ);

/// <summary>
/// How the editor's camera frames a room (plan 276): the starting pitch, the distance and orbit-height limits of the facility, the distance and orbit centre derived from the room's size, and the
/// vertical range the orbit centre may move through.
/// </summary>
public sealed record EditorCameraFrame(
    double PitchDegrees, double MinDistance, double MaxDistance, double Distance, double OrbitCentreY, double MinOrbitY, double MaxOrbitY);

/// <summary>
/// Where the interior of a building goes around the build volume (plan 276), worked out once from the extracted object tree, so the Unity and Godot editors lay a room out the same way. Everything is
/// in the interior's own numbers (Unity-authored metres, Y up): the <b>interior frame</b> is the node tree's own, the <b>room frame</b> is the interior frame shifted by <see cref="OffsetX"/>,
/// <see cref="OffsetY"/>, <see cref="OffsetZ"/>, which puts the room's middle on the vertical axis through the assembly origin and the floor at height 0.
/// </summary>
/// <remarks>
/// The rules, each of them the Unity editor's:
/// <list type="bullet">
/// <item>The <b>room</b> is every renderer's bounds except the backdrop pieces (<see cref="IsBackdrop"/>: names with "ground" or "ShadowPlane"), because the ground plane spans 440 m against a hangar of about 54 m.</item>
/// <item>The <b>floor surface</b> is the highest upward-facing triangle under the interior frame's origin (a ray straight down, one-sided as a mesh collider is, backdrop ignored): the surface one stands on, not the foundation
/// 0.8 m below it. With none, the room's lowest point.</item>
/// <item>The <b>assembly origin</b> stands at the build volume's centre height (<see cref="AnchorY"/>); the volume's centre is as high as its half-height in 6 of 6 interiors, so half the authored build height is left below the origin
/// to build into. With no volume the craft stays on the floor plane (0).</item>
/// <item>The <b>key lights</b>: of the lights authored on the interior, those whose range reaches the build centre (a spot only when aimed at it) are candidates; the first kept is the strongest there, each next one maximises
/// strength times how far its direction from the centre is from those already kept, so the set spreads around the craft. The kept lights are scaled up so their summed strength matches all the candidates' (at most 4 times).</item>
/// </list>
/// </remarks>
public sealed class EditorInteriorPlan
{
    /// <summary>How many lights are kept.</summary>
    public const int KeyLightCount = 4;

    /// <summary>The cap on the brightening of the kept lights.</summary>
    public const double MaxKeyLightCompensation = 4.0;

    /// <summary>Whether the interior has any renderer outside the backdrop (false: nothing below is meaningful).</summary>
    public bool HasRoom { get; init; }

    /// <summary>The room's bounds in the interior frame.</summary>
    public (double X, double Y, double Z) RoomMin { get; init; }

    /// <summary>The room's bounds in the interior frame.</summary>
    public (double X, double Y, double Z) RoomMax { get; init; }

    /// <summary>The room's size.</summary>
    public (double X, double Y, double Z) RoomSize => (RoomMax.X - RoomMin.X, RoomMax.Y - RoomMin.Y, RoomMax.Z - RoomMin.Z);

    /// <summary>True when the floor came from a surface under the origin (false: the room's lowest point).</summary>
    public bool FloorFromSurface { get; init; }

    /// <summary>The floor's height in the interior frame; the interior is shifted down by it so the floor is at 0.</summary>
    public double FloorHeight { get; init; }

    /// <summary>The shift that takes the interior frame to the room frame.</summary>
    public double OffsetX { get; init; }

    /// <summary>The shift that takes the interior frame to the room frame.</summary>
    public double OffsetY { get; init; }

    /// <summary>The shift that takes the interior frame to the room frame.</summary>
    public double OffsetZ { get; init; }

    /// <summary>The height of the assembly origin above the floor (the build volume's centre height), 0 with no volume.</summary>
    public double AnchorY { get; init; }

    /// <summary>The build volume as declared (interior frame), or null.</summary>
    public BuildVolume? Volume { get; init; }

    /// <summary>The kept lights, strongest first (empty when none reaches the build centre: the head keeps all of them).</summary>
    public IReadOnlyList<EditorKeptLight> KeptLights { get; init; } = Array.Empty<EditorKeptLight>();

    /// <summary>Every enabled positional light (point, spot, area) with a positive intensity, in the room frame, in the walk's order (plan 318: the Godot head lights the hall with them by <see cref="EditorLightRules"/>).</summary>
    public IReadOnlyList<EditorKeptLight> AllLights { get; init; } = Array.Empty<EditorKeptLight>();

    /// <summary>How many lights are enabled on the interior at all.</summary>
    public int LightCount { get; init; }

    /// <summary>The factor the kept lights' intensity is multiplied by.</summary>
    public double IntensityScale { get; init; } = 1.0;

    /// <summary>The camera's framing of the room, for the building.</summary>
    public EditorCameraFrame? Camera { get; init; }
}

/// <summary>The layout rules (plan 276); see <see cref="EditorInteriorPlan"/>.</summary>
public static class EditorInteriorLayout
{
    /// <summary>A name that is a backdrop piece, left out of the room's bounds and of the floor search.</summary>
    public static bool IsBackdrop(string? name) =>
        !string.IsNullOrEmpty(name)
        && (name.Contains("ground", StringComparison.OrdinalIgnoreCase) || name.Contains("ShadowPlane", StringComparison.OrdinalIgnoreCase));

    /// <summary>A decal: a flat overlay lying just above a surface (plan 306), never the surface itself, so the floor search skips it.</summary>
    public static bool IsDecal(string? name) =>
        !string.IsNullOrEmpty(name) && name.Contains("decal", StringComparison.OrdinalIgnoreCase);

    /// <summary>The camera's start pitch, distance limits and the framing of a room of a given size, with the assembly origin <paramref name="anchorY"/> up.</summary>
    public static EditorCameraFrame FrameCamera(EditorFacility facility, (double X, double Y, double Z) roomSize, double anchorY)
    {
        var sph = facility == EditorFacility.SPH;
        var pitch = sph ? 8.0 : 15.0; // the hangar builds along the floor, the assembly building upright
        var minDistance = sph ? 1.0 : 2.0;
        var maxDistance = sph ? 400.0 : 600.0;
        var shortSpan = System.Math.Min(roomSize.X, roomSize.Z);
        var distance = shortSpan <= 0.01 ? 10.0 : System.Math.Clamp(shortSpan * 0.45, minDistance, maxDistance);
        var centreY = anchorY > 0.01 ? anchorY : System.Math.Clamp(roomSize.Y * 0.25, 2.0, 30.0);
        return new EditorCameraFrame(pitch, minDistance, maxDistance, distance, centreY, 0.0, System.Math.Max(roomSize.Y * 0.9, 10.0));
    }

    /// <summary>
    /// Lays the interior out. <paramref name="result"/> is the extraction (<see cref="EditorInteriorCatalogue.ExtractInterior"/>); a result with no root gives an empty plan (no room).
    /// </summary>
    public static EditorInteriorPlan Plan(FacilityModelResult result, EditorFacility facility)
    {
        if (result.RootNode is null)
            return new EditorInteriorPlan();

        var walk = new List<Placed>();
        Collect(result.RootNode, Affine.Identity, true, walk);

        // The room: every renderer outside the backdrop (the bounds of its mesh, its eight corners moved to the interior frame).
        var any = false;
        double minX = 0, minY = 0, minZ = 0, maxX = 0, maxY = 0, maxZ = 0;
        foreach (var p in walk)
        {
            if (!p.HasMesh || IsBackdrop(p.NodeName))
                continue;
            foreach (var corner in p.WorldCorners())
            {
                if (!any)
                {
                    (minX, minY, minZ) = (maxX, maxY, maxZ) = corner;
                    any = true;
                    continue;
                }
                minX = System.Math.Min(minX, corner.X); minY = System.Math.Min(minY, corner.Y); minZ = System.Math.Min(minZ, corner.Z);
                maxX = System.Math.Max(maxX, corner.X); maxY = System.Math.Max(maxY, corner.Y); maxZ = System.Math.Max(maxZ, corner.Z);
            }
        }
        if (!any)
            return new EditorInteriorPlan { Volume = result.BuildVolume };

        var centreX = (minX + maxX) * 0.5;
        var centreZ = (minZ + maxZ) * 0.5;

        // The floor: the highest upward-facing triangle straight under the interior frame's origin.
        // Plan 555: with a build volume, only a surface below its centre can be the floor. The level-3 assembly building has a platform 86 m above its floor under the origin, which the
        // "highest surface" rule took for the floor: the room's top came out 4 m above it and a craft at the anchor was outside the hall.
        var surface = FloorSurface(walk, 0.0, 0.0, result.BuildVolume?.CentreY ?? double.PositiveInfinity, out var surfaceY);
        var floor = surface ? surfaceY : minY;
        // Plan 556: the assembly origin stands over the build volume's centre, so that is the room's middle on the vertical axis. The bounds' middle is only the fallback with no volume: at level 3 of the
        // assembly building the outbuildings and a tank 80 m away stretched the bounds, and centring on them put the building 55 m off the build axis (the craft and the camera outside its walls).
        var offsetX = result.BuildVolume is { } bv ? -(double)bv.CentreX : -centreX;
        var offsetY = -floor;
        var offsetZ = result.BuildVolume is { } bz ? -(double)bz.CentreZ : -centreZ;

        var volume = result.BuildVolume;
        var anchorY = volume?.CentreY ?? 0.0;
        var size = (maxX - minX, maxY - minY, maxZ - minZ);

        var (kept, total, scale, all) = KeyLights(walk, (offsetX, offsetY, offsetZ), (0.0, anchorY, 0.0));
        return new EditorInteriorPlan
        {
            HasRoom = true,
            RoomMin = (minX, minY, minZ),
            RoomMax = (maxX, maxY, maxZ),
            FloorFromSurface = surface,
            FloorHeight = floor,
            OffsetX = offsetX,
            OffsetY = offsetY,
            OffsetZ = offsetZ,
            AnchorY = anchorY,
            Volume = volume,
            KeptLights = kept,
            AllLights = all,
            LightCount = total,
            IntensityScale = scale,
            Camera = FrameCamera(facility, size, anchorY),
        };
    }

    // ---- the node walk --------------------------------------------------------------------------------------------------------

    /// <summary>A node's world placement in the interior frame: a 3 x 3 matrix (rows), the translation and the rotation alone (lights aim by it).</summary>
    private readonly record struct Affine(double[] M, double Tx, double Ty, double Tz, double Qx, double Qy, double Qz, double Qw)
    {
        public static Affine Identity => new(new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, 0, 0, 0, 0, 0, 0, 1);

        public (double X, double Y, double Z) Point(double x, double y, double z) =>
            (M[0] * x + M[1] * y + M[2] * z + Tx, M[3] * x + M[4] * y + M[5] * z + Ty, M[6] * x + M[7] * y + M[8] * z + Tz);

        /// <summary>This transform followed by a child's local translation, rotation (xyzw) and scale.</summary>
        public Affine Child(float[] position, float[] rotation, float[] scale)
        {
            var (qx, qy, qz, qw) = Normalise(rotation.Length >= 4 ? rotation[0] : 0, rotation.Length >= 4 ? rotation[1] : 0, rotation.Length >= 4 ? rotation[2] : 0, rotation.Length >= 4 ? rotation[3] : 1);
            var r = RotationMatrix(qx, qy, qz, qw);
            var sx = scale.Length >= 3 ? scale[0] : 1.0;
            var sy = scale.Length >= 3 ? scale[1] : 1.0;
            var sz = scale.Length >= 3 ? scale[2] : 1.0;
            // local = R * S
            var local = new[] { r[0] * sx, r[1] * sy, r[2] * sz, r[3] * sx, r[4] * sy, r[5] * sz, r[6] * sx, r[7] * sy, r[8] * sz };
            var px = position.Length >= 3 ? position[0] : 0.0;
            var py = position.Length >= 3 ? position[1] : 0.0;
            var pz = position.Length >= 3 ? position[2] : 0.0;
            var m = new double[9];
            for (var row = 0; row < 3; row++)
            {
                for (var col = 0; col < 3; col++)
                    m[row * 3 + col] = M[row * 3] * local[col] + M[row * 3 + 1] * local[3 + col] + M[row * 3 + 2] * local[6 + col];
            }
            var (tx, ty, tz) = Point(px, py, pz);
            // The rotation alone: parent rotation times the local one.
            var q = Multiply(Qx, Qy, Qz, Qw, qx, qy, qz, qw);
            return new Affine(m, tx, ty, tz, q.X, q.Y, q.Z, q.W);
        }

        public (double X, double Y, double Z) Forward()
        {
            // Rotate (0, 0, 1) by the rotation alone.
            var r = RotationMatrix(Qx, Qy, Qz, Qw);
            return (r[2], r[5], r[8]);
        }

        private static (double X, double Y, double Z, double W) Normalise(double x, double y, double z, double w)
        {
            var n = System.Math.Sqrt(x * x + y * y + z * z + w * w);
            return n < 1e-12 ? (0, 0, 0, 1) : (x / n, y / n, z / n, w / n);
        }

        private static (double X, double Y, double Z, double W) Multiply(double ax, double ay, double az, double aw, double bx, double by, double bz, double bw) =>
            (aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx, aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz);

        private static double[] RotationMatrix(double x, double y, double z, double w) => new[]
        {
            1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w),
            2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w),
            2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y),
        };
    }

    /// <summary>One active node with the placement of its game object.</summary>
    private sealed class Placed
    {
        public required ObjectNode Node;
        public required Affine World;

        public string NodeName => string.IsNullOrEmpty(Node.Name) ? "object" : Node.Name;

        public bool HasMesh => Node.Meshes.Count > 0 && Node.Meshes.Any(m => m.Positions.Length >= 3);

        /// <summary>The eight corners of the node's mesh bounds, in the interior frame (what a renderer's world bounds are made of).</summary>
        public IEnumerable<(double X, double Y, double Z)> WorldCorners()
        {
            var first = true;
            double lx = 0, ly = 0, lz = 0, hx = 0, hy = 0, hz = 0;
            foreach (var mesh in Node.Meshes)
            {
                var p = mesh.Positions;
                for (var i = 0; i + 2 < p.Length; i += 3)
                {
                    if (first)
                    {
                        (lx, ly, lz) = (hx, hy, hz) = (p[i], p[i + 1], p[i + 2]);
                        first = false;
                        continue;
                    }
                    lx = System.Math.Min(lx, p[i]); ly = System.Math.Min(ly, p[i + 1]); lz = System.Math.Min(lz, p[i + 2]);
                    hx = System.Math.Max(hx, p[i]); hy = System.Math.Max(hy, p[i + 1]); hz = System.Math.Max(hz, p[i + 2]);
                }
            }
            if (first)
                yield break;
            foreach (var x in new[] { lx, hx })
            {
                foreach (var y in new[] { ly, hy })
                {
                    foreach (var z in new[] { lz, hz })
                        yield return World.Point(x, y, z);
                }
            }
        }
    }

    /// <summary>
    /// Every active node with its world placement. An inactive node hides its whole subtree. A statically batched node's vertices are already in the interior frame, so its own placement is the identity
    /// (and its children hang from that).
    /// </summary>
    private static void Collect(ObjectNode node, Affine parent, bool isRoot, List<Placed> into)
    {
        if (!isRoot && !node.IsActive)
            return;
        // The root of the extraction takes its own transform too, as the Unity loader builds it, under an interior root that is the identity.
        var world = node.StaticBatchWindow is not null ? Affine.Identity : parent.Child(node.Position, node.Rotation, node.Scale);
        // A true husk (no mesh, no light, no children) is not built at all.
        if (node.Meshes.Count == 0 && node.Children.Count == 0 && node.Light is null)
            return;
        into.Add(new Placed { Node = node, World = world });
        foreach (var child in node.Children)
            Collect(child, world, false, into);
    }

    // ---- the floor ----------------------------------------------------------------------------------------------------------------

    /// <summary>The highest upward-facing triangle of the non-backdrop meshes hit by a ray straight down at (x, z) in the interior frame.</summary>
    private static bool FloorSurface(List<Placed> walk, double x, double z, double ceilingY, out double surfaceY)
    {
        surfaceY = 0;
        var found = false;
        foreach (var p in walk)
        {
            if (!p.HasMesh || IsBackdrop(p.NodeName) || IsDecal(p.NodeName))
                continue;
            // The node's bounds reject most nodes before a vertex is moved.
            var inside = false;
            double bx0 = 0, bz0 = 0, bx1 = 0, bz1 = 0;
            var first = true;
            foreach (var c in p.WorldCorners())
            {
                if (first)
                {
                    (bx0, bz0, bx1, bz1) = (c.X, c.Z, c.X, c.Z);
                    first = false;
                }
                else
                {
                    bx0 = System.Math.Min(bx0, c.X); bz0 = System.Math.Min(bz0, c.Z);
                    bx1 = System.Math.Max(bx1, c.X); bz1 = System.Math.Max(bz1, c.Z);
                }
            }
            inside = !first && x >= bx0 && x <= bx1 && z >= bz0 && z <= bz1;
            if (!inside)
                continue;
            foreach (var mesh in p.Node.Meshes)
            {
                var pos = mesh.Positions;
                var world = new (double X, double Y, double Z)[pos.Length / 3];
                for (var i = 0; i < world.Length; i++)
                    world[i] = p.World.Point(pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2]);
                foreach (var sub in mesh.Submeshes)
                {
                    var idx = sub.Indices;
                    for (var t = 0; t + 2 < idx.Length; t += 3)
                    {
                        if (TriangleHeight(world[idx[t]], world[idx[t + 1]], world[idx[t + 2]], x, z) is { } y && y <= ceilingY && (!found || y > surfaceY))
                        {
                            surfaceY = y;
                            found = true;
                        }
                    }
                }
            }
        }
        return found;
    }

    /// <summary>The height at which a vertical ray at (x, z) meets an upward-facing triangle (Unity's winding: the normal is the cross product of its first two edges), or null.</summary>
    private static double? TriangleHeight((double X, double Y, double Z) a, (double X, double Y, double Z) b, (double X, double Y, double Z) c, double x, double z)
    {
        var ux = b.X - a.X; var uy = b.Y - a.Y; var uz = b.Z - a.Z;
        var vx = c.X - a.X; var vy = c.Y - a.Y; var vz = c.Z - a.Z;
        var ny = uz * vx - ux * vz;
        if (ny <= 1e-12)
            return null; // facing down or edge-on: a mesh collider is one-sided
        // Barycentric in the XZ plane.
        var d = ux * vz - uz * vx;
        if (System.Math.Abs(d) < 1e-15)
            return null;
        var px = x - a.X; var pz = z - a.Z;
        var s = (px * vz - pz * vx) / d;
        var t = (ux * pz - uz * px) / d;
        if (s < 0 || t < 0 || s + t > 1)
            return null;
        return a.Y + s * uy + t * vy;
    }

    // ---- the key lights -------------------------------------------------------------------------------------------------------

    private sealed record Candidate(Placed Placed, (double X, double Y, double Z) Dir, double Strength, (double X, double Y, double Z) World, (double X, double Y, double Z) Forward);

    private static (IReadOnlyList<EditorKeptLight> Kept, int Total, double Scale, IReadOnlyList<EditorKeptLight> All) KeyLights(
        List<Placed> walk, (double X, double Y, double Z) offset, (double X, double Y, double Z) buildCentre)
    {
        var total = 0;
        var candidates = new List<Candidate>();
        var all = new List<EditorKeptLight>();
        foreach (var p in walk)
        {
            if (p.Node.Light is not { Enabled: true } light)
                continue;
            total++;
            if (light.Type == 1 || light.Intensity <= 0f)
                continue; // directional lights have no position
            var at = p.World.Point(0, 0, 0);
            var world = (X: at.X + offset.X, Y: at.Y + offset.Y, Z: at.Z + offset.Z);
            var aim = p.World.Forward();
            all.Add(new EditorKeptLight(p.Node, false, world.X, world.Y, world.Z, aim.X, aim.Y, aim.Z));
            var tx = buildCentre.X - world.X; var ty = buildCentre.Y - world.Y; var tz = buildCentre.Z - world.Z;
            var d = System.Math.Sqrt(tx * tx + ty * ty + tz * tz);
            var range = light.Range > 0f ? light.Range : 10.0; // the engine's default range
            if (d < 1e-3 || d >= range)
                continue;
            var isSpot = light.Type != 2 && light.Type != 3;
            if (isSpot)
            {
                var f = p.World.Forward();
                var cos = (f.X * tx + f.Y * ty + f.Z * tz) / d;
                var angle = System.Math.Acos(System.Math.Clamp(cos, -1.0, 1.0)) * 180.0 / System.Math.PI;
                var spot = light.SpotAngle > 0f ? light.SpotAngle : 30.0;
                if (angle > spot * 0.5)
                    continue;
            }
            var falloff = 1.0 - d / range;
            candidates.Add(new Candidate(p, (-tx / d, -ty / d, -tz / d), light.Intensity * falloff * falloff, world, p.World.Forward()));
        }

        var kept = new List<Candidate>();
        while (kept.Count < EditorInteriorPlan.KeyLightCount && candidates.Count > 0)
        {
            var best = -1;
            var bestScore = -1.0;
            for (var i = 0; i < candidates.Count; i++)
            {
                var spread = 1.0;
                foreach (var k in kept)
                {
                    var dot = candidates[i].Dir.X * k.Dir.X + candidates[i].Dir.Y * k.Dir.Y + candidates[i].Dir.Z * k.Dir.Z;
                    spread = System.Math.Min(spread, 0.5 * (1.0 - dot));
                }
                var score = candidates[i].Strength * (kept.Count == 0 ? 1.0 : spread);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = i;
                }
            }
            kept.Add(candidates[best]);
            candidates.RemoveAt(best);
        }
        if (kept.Count == 0)
            return (Array.Empty<EditorKeptLight>(), total, 1.0, all);

        double totalStrength = 0, keptStrength = 0;
        foreach (var c in candidates)
            totalStrength += c.Strength;
        foreach (var k in kept)
        {
            totalStrength += k.Strength;
            keptStrength += k.Strength;
        }
        var compensation = keptStrength > 0 ? System.Math.Clamp(totalStrength / keptStrength, 1.0, EditorInteriorPlan.MaxKeyLightCompensation) : 1.0;
        var result = new List<EditorKeptLight>();
        for (var i = 0; i < kept.Count; i++)
            result.Add(new EditorKeptLight(kept[i].Placed.Node, i == 0, kept[i].World.X, kept[i].World.Y, kept[i].World.Z, kept[i].Forward.X, kept[i].Forward.Y, kept[i].Forward.Z));
        return (result, total, compensation, all);
    }
}
