// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using System.Numerics;
using Periapsis.Data.Craft;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 420, the measurements behind two constants of <see cref="EvaLadder"/>, over the whole install (return early without one): where the rungs and hull of every ladder lie against the box
/// the model gives it (<see cref="EvaLadder.HoldOutMetres"/>, <see cref="EvaLadder.OutwardFace"/>) and how near a part's hatch is to its ladder (<see cref="EvaLadder.HatchLadderReachMetres"/>).
/// The boxes are placed correctly (the earlier reading of "a missing rescale factor" was wrong): what put a person half a metre off the ladder was holding them the box's half width plus their
/// radius out of its axis, when the collider is a grab zone standing 0.06 to 0.23 m in front of the rungs.
/// </summary>
[Trait("Tier", "Install")]
public class LadderHold420Tests
{
    private static string? Root => Periapsis.Data.Tests.KspCorpus.InstallRoot;

    private static string? ModelPath(PartDefinition part, string root)
    {
        string? model = null;
        var values = part.SourceNode.GetValues("model");
        if (values.Count > 0)
            model = values[0].Trim();
        if (string.IsNullOrEmpty(model))
        {
            foreach (var child in part.SourceNode.Nodes)
            {
                if (child.Name == "MODEL" && child.GetValues("model") is { Count: > 0 } inner)
                {
                    model = inner[0].Trim();
                    break;
                }
            }
        }
        if (!string.IsNullOrEmpty(model))
            return Path.Combine(root, "GameData", model + ".mu");
        var mesh = part.SourceNode.GetValues("mesh");
        if (mesh.Count > 0 && !string.IsNullOrEmpty(part.ConfigDirectory))
        {
            var name = mesh[0].Trim();
            return Path.Combine(part.ConfigDirectory, name.EndsWith(".mu", StringComparison.OrdinalIgnoreCase) ? name : name + ".mu");
        }
        return null;
    }

    /// <summary>Every mesh point of the model in the model frame (the chain of position, rotation and scale; the root's position dropped), as the ladder reader carries the boxes.</summary>
    private static void CollectPoints(ObjectNode node, Matrix4x4 parent, bool isRoot, List<Vector3> points)
    {
        var scale = Matrix4x4.CreateScale(node.Scale.Length >= 3 ? new Vector3(node.Scale[0], node.Scale[1], node.Scale[2]) : Vector3.One);
        var rotation = Matrix4x4.CreateFromQuaternion(node.Rotation.Length >= 4 ? Quaternion.Normalize(new Quaternion(node.Rotation[0], node.Rotation[1], node.Rotation[2], node.Rotation[3])) : Quaternion.Identity);
        var translation = isRoot ? Matrix4x4.Identity : Matrix4x4.CreateTranslation(node.Position[0], node.Position[1], node.Position[2]);
        var world = scale * rotation * translation * parent;
        foreach (var mesh in node.Meshes)
        {
            if (mesh.IsCollision)
                continue;
            for (var i = 0; i + 2 < mesh.Positions.Length; i += 3)
                points.Add(Vector3.Transform(new Vector3(mesh.Positions[i], mesh.Positions[i + 1], mesh.Positions[i + 2]), world));
        }
        foreach (var child in node.Children)
            CollectPoints(child, world, false, points);
    }

    [InstallFact]
    public void The_rungs_lie_behind_the_collider_axis_on_the_outward_face_in_every_stock_ladder()
    {
        if (Root is not { } root)
            return;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        var behind = new List<double>();
        var boxes = 0;
        foreach (var part in catalogue.Parts)
        {
            if (ModelPath(part, root) is not { } path || !File.Exists(path))
                continue;
            var extract = MuMeshExtractor.ExtractFile(path);
            var ladders = LadderData.FromModel(extract, part.ModelScale);
            if (ladders.Count == 0 || extract.RootObject is null)
                continue;
            var points = new List<Vector3>();
            CollectPoints(extract.RootObject, Matrix4x4.Identity, true, points);
            foreach (var box in ladders)
            {
                boxes++;
                var centre = new Vector3((float)box.Centre.X, (float)box.Centre.Y, (float)box.Centre.Z);
                var climb = new Vector3((float)box.Climb.X, (float)box.Climb.Y, (float)box.Climb.Z);
                var sideA = new Vector3((float)box.SideA.X, (float)box.SideA.Y, (float)box.SideA.Z);
                var sideB = new Vector3((float)box.SideB.X, (float)box.SideB.Y, (float)box.SideB.Z);
                // The nearest geometry on the outward (-SideB) side, within the box's footprint along its axis and across it: how far behind the axis the rungs and hull begin.
                var nearest = double.PositiveInfinity;
                foreach (var model in points)
                {
                    var p = new Vector3(-model.X, -model.Z, model.Y) * (float)part.ModelScale;
                    var d = p - centre;
                    if (System.Math.Abs(Vector3.Dot(d, climb)) > box.HalfLength || System.Math.Abs(Vector3.Dot(d, sideA)) > box.HalfWidthA + 0.05)
                        continue;
                    nearest = System.Math.Min(nearest, Vector3.Dot(d, sideB));
                }
                if (!double.IsInfinity(nearest))
                    behind.Add(nearest);
            }
        }
        // 38 ladder boxes in the install; two have nothing in their footprint or stand off the hull (the thin cabin ladder, a one-step sphere): the rest are 0.06 to 0.28 m in front of the geometry.
        Assert.True(boxes >= 36, $"boxes found: {boxes}");
        var inRange = behind.Count(v => v is >= 0.05 and <= 0.30);
        Assert.True(inRange >= boxes - 4, $"{inRange} of {boxes} boxes have their rungs 0.05 to 0.30 m behind the axis (read {string.Join(", ", behind.Select(v => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)))})");
        // The hold offset puts the person's centre a chest's depth (about 0.2 m) in front of the rungs, never behind them and never half a metre off.
        Assert.InRange(EvaLadder.HoldOutMetres, 0.0, 0.10);
        var median = behind.OrderBy(v => v).ElementAt(behind.Count / 2);
        Assert.InRange(median - EvaLadder.HoldOutMetres, 0.05, 0.25);
    }

    [InstallFact]
    public void A_part_with_a_hatch_and_a_ladder_has_them_within_the_hatch_reach()
    {
        if (Root is not { } root)
            return;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        var ladders = LadderData.BuildByPartName(catalogue.Parts, root);
        var airlocks = AirlockData.BuildByPartName(catalogue.Parts, root);
        var both = 0;
        foreach (var (name, partLadders) in ladders)
        {
            if (!airlocks.TryGetValue(name, out var airlock))
                continue;
            both++;
            var hatch = new Vec3Local(airlock.Position.X, airlock.Position.Y, airlock.Position.Z);
            var nearest = partLadders.Boxes.Min(box =>
            {
                var d = new Vec3Local(hatch.X - box.Centre.X, hatch.Y - box.Centre.Y, hatch.Z - box.Centre.Z);
                static double Over(double along, double half) => System.Math.Max(0.0, System.Math.Abs(along) - half);
                var x = Over(d.X * box.Climb.X + d.Y * box.Climb.Y + d.Z * box.Climb.Z, box.HalfLength);
                var y = Over(d.X * box.SideA.X + d.Y * box.SideA.Y + d.Z * box.SideA.Z, box.HalfWidthA);
                var z = Over(d.X * box.SideB.X + d.Y * box.SideB.Y + d.Z * box.SideB.Z, box.HalfWidthB);
                return System.Math.Sqrt(x * x + y * y + z * z);
            });
            Assert.True(nearest <= EvaLadder.HatchLadderReachMetres, $"{name}: the hatch is {nearest:0.00} m from the nearest ladder");
        }
        // 23 stock parts have both; a part without a ladder near its hatch would be exempt from the rule, and the install has none.
        Assert.True(both >= 20, $"parts with a hatch and a ladder: {both}");
    }

    private readonly record struct Vec3Local(double X, double Y, double Z);
}
