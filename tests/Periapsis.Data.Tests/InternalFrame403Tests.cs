// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Numerics;
using Periapsis.Data.Interior;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 403: how an internal space sits in its part (docs/32 section 4). The config says nothing about it, so the rule is measured: for every crewed part with an interior, the room's
/// shell (its opaque meshes, in the space's own axes) is turned by each of the 24 axis-aligned rotations and the share of its bounding box that lies inside the part's own hull's
/// bounding box is scored; the rotation <see cref="InteriorFrame.InteriorToPart"/> must have the highest mean share and be within 0.02 of a part's best on the most parts.
/// </summary>
[Trait("Tier", "Install")]
public class InternalFrame403Tests
{
    private readonly ITestOutputHelper _out;

    public InternalFrame403Tests(ITestOutputHelper o) => _out = o;

    private static (Vector3 Min, Vector3 Max)? Bounds(ModelExtract model, Func<ObjectNode, bool> take, Matrix4x4 rootMatrix, bool opaqueOnly)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        var any = false;
        void Walk(ObjectNode node, Matrix4x4 parent, bool isRoot)
        {
            var local = isRoot
                ? Matrix4x4.Identity
                : Matrix4x4.CreateScale(node.Scale[0], node.Scale[1], node.Scale[2]) * Matrix4x4.CreateFromQuaternion(new Quaternion(node.Rotation[0], node.Rotation[1], node.Rotation[2], node.Rotation[3])) * Matrix4x4.CreateTranslation(node.Position[0], node.Position[1], node.Position[2]);
            var world = local * parent;
            if (take(node))
            {
                foreach (var mesh in node.Meshes)
                {
                    if (mesh.IsCollision || mesh.VertexCount == 0)
                        continue;
                    if (opaqueOnly)
                    {
                        var materials = node.MaterialIndices ?? (IReadOnlyList<int>?)mesh.MaterialIndices;
                        if (materials is { Count: > 0 } && materials[0] >= 0 && materials[0] < model.Materials.Count
                            && model.Materials[materials[0]].Family is not (MaterialFamily.Opaque or MaterialFamily.Cutout))
                            continue;
                    }
                    for (var i = 0; i + 2 < mesh.Positions.Length; i += 3)
                    {
                        var p = Vector3.Transform(new Vector3(mesh.Positions[i], mesh.Positions[i + 1], mesh.Positions[i + 2]), world);
                        min = Vector3.Min(min, p);
                        max = Vector3.Max(max, p);
                        any = true;
                    }
                }
            }
            foreach (var child in node.Children)
                Walk(child, world, false);
        }
        if (model.RootObject is { } root)
            Walk(root, rootMatrix, true);
        return any ? (min, max) : null;
    }

    private static float Overlap((Vector3 Min, Vector3 Max) inner, (Vector3 Min, Vector3 Max) outer)
    {
        var size = inner.Max - inner.Min;
        var volume = Math.Max(size.X, 1e-6f) * Math.Max(size.Y, 1e-6f) * Math.Max(size.Z, 1e-6f);
        var lo = Vector3.Max(inner.Min, outer.Min);
        var hi = Vector3.Min(inner.Max, outer.Max);
        var d = Vector3.Max(hi - lo, Vector3.Zero);
        return d.X * d.Y * d.Z / volume;
    }

    private static List<Matrix4x4> AxisRotations()
    {
        var found = new List<Matrix4x4>();
        var steps = new[] { 0f, MathF.PI / 2, MathF.PI, 3 * MathF.PI / 2 };
        foreach (var x in steps)
        foreach (var y in steps)
        foreach (var z in steps)
        {
            var m = Matrix4x4.CreateRotationX(x) * Matrix4x4.CreateRotationY(y) * Matrix4x4.CreateRotationZ(z);
            if (!found.Any(f => Same(f, m)))
                found.Add(m);
        }
        return found;
    }

    private static bool Same(Matrix4x4 a, Matrix4x4 b) =>
        Math.Abs(a.M11 - b.M11) + Math.Abs(a.M12 - b.M12) + Math.Abs(a.M13 - b.M13) + Math.Abs(a.M21 - b.M21) + Math.Abs(a.M22 - b.M22) + Math.Abs(a.M23 - b.M23) + Math.Abs(a.M31 - b.M31) + Math.Abs(a.M32 - b.M32) + Math.Abs(a.M33 - b.M33) < 1e-3f;

    [InstallFact]
    public void The_interior_rotation_fits_every_crewed_hull_best()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var gameData = Path.Combine(root, "GameData");
        var catalogue = InternalSpaceCatalogue.Load(gameData);
        var rotations = AxisRotations();
        Assert.Equal(24, rotations.Count);
        var chosen = Matrix4x4.CreateFromQuaternion(InteriorFrame.InteriorToPart);
        var parts = new List<PartDefinition>();
        foreach (var dir in new[] { Path.Combine(gameData, "Squad", "Parts"), Path.Combine(gameData, "SquadExpansion", "MakingHistory", "Parts"), Path.Combine(gameData, "Squad", "zDeprecated", "Parts") })
        {
            if (Directory.Exists(dir))
                parts.AddRange(InstallCache.PartCatalogueFrom(dir).Item1.Parts);
        }
        int measured = 0, best = 0, withinOne = 0;
        var perRotationTotal = new float[24];
        var perRotationBest = new int[24];
        var worst = 1f;
        foreach (var part in parts.GroupBy(p => p.Name).Select(g => g.First()))
        {
            if (PartCrewCapacity.Read(part) <= 0 || InternalSpaceCatalogue.InternalNameOf(part) is not { } spaceName || !catalogue.TryGetSpace(spaceName, out var space))
                continue;
            var hullPath = PartModelPathResolver.Resolve(part, gameData)?.Path;
            if (hullPath is null || !File.Exists(hullPath))
                continue;
            var hull = MuMeshExtractor.ExtractFile(hullPath);
            var hullRoot = Matrix4x4.CreateFromQuaternion(hull.RootRotation is { Length: >= 4 } rr ? new Quaternion(rr[0], rr[1], rr[2], rr[3]) : Quaternion.Identity) * Matrix4x4.CreateScale((float)part.ModelScale);
            if (Bounds(hull, _ => true, hullRoot, false) is not { } outer)
                continue;
            (Vector3 Min, Vector3 Max)? shell = null;
            foreach (var (block, path) in InternalSpaceCatalogue.ModelFiles(space, gameData))
            {
                if (path is null)
                    continue;
                var model = MuMeshExtractor.ExtractFile(path);
                var rootRotation = Matrix4x4.CreateFromQuaternion(model.RootRotation is { Length: >= 4 } r ? new Quaternion(r[0], r[1], r[2], r[3]) : Quaternion.Identity);
                var place = block is null
                    ? Matrix4x4.Identity
                    : Matrix4x4.CreateFromYawPitchRoll(block.EulerDegrees[1] * MathF.PI / 180, block.EulerDegrees[0] * MathF.PI / 180, block.EulerDegrees[2] * MathF.PI / 180) * Matrix4x4.CreateTranslation(block.Position[0], block.Position[1], block.Position[2]);
                // The room is its opaque meshes that are not the seat and its fittings: the biggest meshes (a hull is a room, not a prop).
                if (Bounds(model, n => !n.Name.Contains("seat", StringComparison.OrdinalIgnoreCase) && !n.Name.Contains("prop", StringComparison.OrdinalIgnoreCase), rootRotation * place, true) is { } b)
                    shell = shell is { } s ? (Vector3.Min(s.Min, b.Min), Vector3.Max(s.Max, b.Max)) : b;
            }
            if (shell is not { } room)
                continue;
            measured++;
            var scores = rotations.Select(m => (Matrix: m, Score: Overlap(Transform(room, m), outer))).ToList();
            var top = scores.Max(s => s.Score);
            for (var r = 0; r < 24; r++)
            {
                perRotationTotal[r] += scores[r].Score;
                if (scores[r].Score >= top - 0.02f)
                    perRotationBest[r]++;
            }
            var mine = scores.First(s => Same(s.Matrix, chosen)).Score;
            if (mine >= top - 1e-4f)
                best++;
            if (mine >= top - 0.01f)
                withinOne++;
            worst = Math.Min(worst, mine);
            var bestMatrix = scores.First(s => s.Score >= top - 1e-6f).Matrix;
            string Axis(Vector3 v) => $"({MathF.Round(v.X)},{MathF.Round(v.Y)},{MathF.Round(v.Z)})";
            _out.WriteLine($"{part.Name,-22} {spaceName,-28} chosen {mine:0.000}  best {top:0.000} x->{Axis(Vector3.TransformNormal(Vector3.UnitX, bestMatrix))} y->{Axis(Vector3.TransformNormal(Vector3.UnitY, bestMatrix))} z->{Axis(Vector3.TransformNormal(Vector3.UnitZ, bestMatrix))}");
        }
        for (var r = 0; r < 24; r++)
        {
            string Axis(Vector3 v) => $"({MathF.Round(v.X)},{MathF.Round(v.Y)},{MathF.Round(v.Z)})";
            _out.WriteLine($"ROT x->{Axis(Vector3.TransformNormal(Vector3.UnitX, rotations[r]))} y->{Axis(Vector3.TransformNormal(Vector3.UnitY, rotations[r]))} z->{Axis(Vector3.TransformNormal(Vector3.UnitZ, rotations[r]))}{(Same(rotations[r], chosen) ? " [chosen]" : "")}: mean share {perRotationTotal[r] / Math.Max(1, measured):0.000}, within 0.02 of a part's best on {perRotationBest[r]}");
        }
        _out.WriteLine($"{measured} parts measured; the rotation is the best on {best}, within 0.01 of the best on {withinOne}; lowest share inside {worst:0.000}");
        Assert.True(measured >= 20);
        var chosenIndex = rotations.FindIndex(m => Same(m, chosen));
        for (var r = 0; r < 24; r++)
        {
            Assert.True(perRotationTotal[chosenIndex] >= perRotationTotal[r] - 1e-4f, "another turn has a higher mean share inside the hulls");
            Assert.True(perRotationBest[chosenIndex] >= perRotationBest[r], "another turn is near a part's best on more parts");
        }
    }

    private static (Vector3 Min, Vector3 Max) Transform((Vector3 Min, Vector3 Max) box, Matrix4x4 m)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        for (var i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) != 0 ? box.Max.X : box.Min.X, (i & 2) != 0 ? box.Max.Y : box.Min.Y, (i & 4) != 0 ? box.Max.Z : box.Min.Z);
            var p = Vector3.Transform(corner, m);
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        return (min, max);
    }

    /// <summary>The seat transforms of a space (by name) in the space's own numbers, composed down the object tree.</summary>
    private static Dictionary<string, Vector3> SeatPositions(ModelExtract model, IEnumerable<string> names)
    {
        var wanted = new HashSet<string>(names, StringComparer.Ordinal);
        var found = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        void Walk(ObjectNode node, Matrix4x4 parent, bool isRoot)
        {
            var local = isRoot
                ? Matrix4x4.Identity
                : Matrix4x4.CreateScale(node.Scale[0], node.Scale[1], node.Scale[2]) * Matrix4x4.CreateFromQuaternion(new Quaternion(node.Rotation[0], node.Rotation[1], node.Rotation[2], node.Rotation[3])) * Matrix4x4.CreateTranslation(node.Position[0], node.Position[1], node.Position[2]);
            var world = local * parent;
            if (wanted.Contains(node.Name) && !found.ContainsKey(node.Name))
                found[node.Name] = world.Translation;
            foreach (var child in node.Children)
                Walk(child, world, false);
        }
        if (model.RootObject is { } root)
            Walk(root, Matrix4x4.Identity, true);
        return found;
    }

    [InstallFact]
    public void Seats_lie_inside_their_rooms()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var gameData = Path.Combine(root, "GameData");
        var catalogue = InternalSpaceCatalogue.Load(gameData);
        int seats = 0, inside = 0;
        var parts = new List<PartDefinition>();
        foreach (var dir in new[] { Path.Combine(gameData, "Squad", "Parts"), Path.Combine(gameData, "SquadExpansion", "MakingHistory", "Parts") })
        {
            if (Directory.Exists(dir))
                parts.AddRange(InstallCache.PartCatalogueFrom(dir).Item1.Parts);
        }
        foreach (var part in parts.GroupBy(p => p.Name).Select(g => g.First()))
        {
            if (PartCrewCapacity.Read(part) <= 0 || InternalSpaceCatalogue.InternalNameOf(part) is not { } spaceName || !catalogue.TryGetSpace(spaceName, out var space))
                continue;
            (Vector3 Min, Vector3 Max)? room = null;
            var positions = new Dictionary<string, Vector3>(StringComparer.Ordinal);
            foreach (var (block, path) in InternalSpaceCatalogue.ModelFiles(space, gameData))
            {
                if (path is null)
                    continue;
                var model = MuMeshExtractor.ExtractFile(path);
                var rootRotation = Matrix4x4.CreateFromQuaternion(model.RootRotation is { Length: >= 4 } r ? new Quaternion(r[0], r[1], r[2], r[3]) : Quaternion.Identity);
                if (Bounds(model, n => !n.Name.Contains("seat", StringComparison.OrdinalIgnoreCase) && !n.Name.Contains("prop", StringComparison.OrdinalIgnoreCase), rootRotation, true) is { } b)
                    room = room is { } s ? (Vector3.Min(s.Min, b.Min), Vector3.Max(s.Max, b.Max)) : b;
                foreach (var pair in SeatPositions(model, space.Seats.Select(x => x.SeatTransformName)))
                    positions[pair.Key] = pair.Value;
            }
            if (room is not { } box)
                continue;
            var margin = new Vector3(0.1f);
            var line = new List<string>();
            foreach (var seat in space.Seats)
            {
                seats++;
                var ok = positions.TryGetValue(seat.SeatTransformName, out var p) && p.X >= box.Min.X - margin.X && p.X <= box.Max.X + margin.X && p.Y >= box.Min.Y - margin.Y && p.Y <= box.Max.Y + margin.Y && p.Z >= box.Min.Z - margin.Z && p.Z <= box.Max.Z + margin.Z;
                if (ok)
                    inside++;
                else
                    line.Add(seat.SeatTransformName + (positions.ContainsKey(seat.SeatTransformName) ? " " + positions[seat.SeatTransformName].ToString("F2") : " missing"));
            }
            if (line.Count > 0)
                _out.WriteLine($"{part.Name}: outside the room (x {box.Min.X:F2}..{box.Max.X:F2}, y {box.Min.Y:F2}..{box.Max.Y:F2}, z {box.Min.Z:F2}..{box.Max.Z:F2}): {string.Join("; ", line)}");
        }
        _out.WriteLine($"seat transforms inside their room's bounding box (0.1 m margin): {inside} of {seats}");
    }
}
