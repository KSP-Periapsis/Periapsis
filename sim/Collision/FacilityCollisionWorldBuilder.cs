// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Data.Scene;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Collision;

/// <summary>What one facility added to the world: colliders by kind, and what could not be represented.</summary>
public sealed record FacilityCollisionCounts(int Meshes, int Boxes, int GroundShapes, int Spheres, int Capsules, int DisabledBoxes, int Triangles)
{
    /// <summary>Colliders the Unity builder counts as "authored" for the same facility (meshes + boxes + spheres + capsules).</summary>
    public int Authored => Meshes + Boxes + DisabledBoxes + Spheres + Capsules;
}

/// <summary>
/// Builds the facility collision world from the extracted facility object trees and the site frame (plan 263). The collider set and
/// the ground tags come from <see cref="FacilityCollisionClassification"/>, the same call the Unity builder makes; the geometry
/// follows that builder's chain: each node's world matrix is its parent's times its local TRS (the facility root takes the
/// facility's own placement and ignores the root object's transform), and a collider is posed at that matrix's position, with the
/// rotation <c>LookRotation(column 2, column 1)</c> gives and the column lengths as scale. Everything is built in site-local
/// (Unity-authored) numbers and then taken to body-fixed through <see cref="SpaceCentreSiteFrame"/>, a reflection, so a mesh's
/// clockwise front face stays its front face (<see cref="TriangleWinding.Clockwise"/>).
/// </summary>
/// <remarks>
/// Capsules are tessellated (<see cref="FacilityCollisionWorld.AddCapsule"/>), an approximation the shadow run measures. A sphere
/// primitive is counted but not built; the install has none (plan 263's census).
/// </remarks>
public sealed class FacilityCollisionWorldBuilder
{
    private readonly FacilityCollisionWorld _world;
    private readonly SpaceCentreSiteFrame _frame;
    private readonly bool _skipInactive;

    /// <param name="world">The world to add to.</param>
    /// <param name="frame">The frame taking the authored numbers to body-fixed.</param>
    /// <param name="skipInactive">
    /// Plan 346: leave out an inactive object and everything under it (a disabled collider is not a surface). The space centre keeps every one, as the Unity
    /// builder does; the placed surface objects carry inactive collider groups (a mobile pad's pontoons) that are not there in play.
    /// </param>
    public FacilityCollisionWorldBuilder(FacilityCollisionWorld world, SpaceCentreSiteFrame frame, bool skipInactive = false)
    {
        _world = world;
        _frame = frame;
        _skipInactive = skipInactive;
    }

    /// <summary>The world being built.</summary>
    public FacilityCollisionWorld World => _world;

    /// <summary>
    /// Adds the extracted tree of one roster node, placed as the heads place it: a tiered facility at its own local transform and
    /// named; a paved connector at its site placement, unscaled, and naming no facility.
    /// </summary>
    /// <param name="node">The roster node.</param>
    /// <param name="rosterIndex">Build-order index of the node (the order a head builds the roster in).</param>
    /// <param name="root">The node's extracted object tree.</param>
    public FacilityCollisionCounts AddRosterNode(FacilityNode node, int rosterIndex, ObjectNode root) =>
        node.Tiers is not null
            ? AddFacility(node.Name, rosterIndex, root, node.LocalPosition, node.LocalRotation, node.LocalScale)
            : AddFacility(null, rosterIndex, root, node.SitePosition, node.SiteRotation, (1f, 1f, 1f));

    /// <summary>
    /// Adds one facility (or connector piece) tree.
    /// </summary>
    /// <param name="facilityName">Roster name of a tiered facility; null for a connector piece (it names no facility).</param>
    /// <param name="rosterIndex">Build-order index (ties between touched facilities are broken by it); ignored when the name is null.</param>
    /// <param name="root">The facility's object tree.</param>
    /// <param name="position">The facility's site-local position.</param>
    /// <param name="rotation">The facility's site-local rotation.</param>
    /// <param name="scale">The facility's local scale.</param>
    public FacilityCollisionCounts AddFacility(
        string? facilityName, int rosterIndex, ObjectNode root,
        (float X, float Y, float Z) position, SceneQuaternion rotation, (float X, float Y, float Z) scale)
    {
        var counts = new Tally();
        var rootMatrix = Mat.Trs(position, rotation, scale);
        var rootUp = rootMatrix.Rotation.Apply(new V(0, 1, 0)); // the facility's up in site-local numbers
        var index = string.IsNullOrEmpty(facilityName) ? -1 : rosterIndex;
        var name = string.IsNullOrEmpty(facilityName) ? null : facilityName;
        var before = _world.TriangleCount;
        Walk(root, rootMatrix, true, rootUp, index, name, null, counts);
        counts.Triangles = _world.TriangleCount - before;
        return new FacilityCollisionCounts(counts.Meshes, counts.Boxes, counts.Ground, counts.Spheres, counts.Capsules, counts.DisabledBoxes + counts.DisabledCapsules, counts.Triangles);
    }

    private sealed class Tally
    {
        public int Meshes, Boxes, Ground, Spheres, Capsules, DisabledBoxes, DisabledCapsules, Triangles;
    }

    private void Walk(ObjectNode node, Mat parent, bool isRoot, V rootUp, int facilityIndex, string? facilityName, string? structure, Tally tally)
    {
        if (_skipInactive && !isRoot && !node.IsActive)
            return;
        var world = isRoot
            ? parent
            : parent * Mat.Trs(
                (node.Position[0], node.Position[1], node.Position[2]),
                node.Rotation.Length >= 4 ? new SceneQuaternion(node.Rotation[0], node.Rotation[1], node.Rotation[2], node.Rotation[3]) : SceneQuaternion.Identity,
                (node.Scale[0], node.Scale[1], node.Scale[2]));

        var collision = FacilityCollisionClassification.Classify(node, facilityName);
        if (collision.ColliderCount > 0)
        {
            var pose = world.Pose();

            if (collision.Meshes.Count > 0)
            {
                var vertices = new List<Vec3>();
                var indices = new List<int>();
                var offset = 0;
                foreach (var md in collision.Meshes)
                {
                    for (var i = 0; i + 2 < md.Positions.Length; i += 3)
                        vertices.Add(ToBodyFixed(pose.Position + pose.Rotation.Apply(new V(
                            md.Positions[i] * pose.Scale.X, md.Positions[i + 1] * pose.Scale.Y, md.Positions[i + 2] * pose.Scale.Z))));
                    foreach (var sub in md.Submeshes)
                    {
                        foreach (var idx in sub.Indices)
                            indices.Add(idx + offset);
                    }
                    offset += md.VertexCount;
                }
                var ground = collision.GroundByName;
                var shape = vertices.Count > 0
                    ? _world.AddMesh($"col_{node.Name}", ground, facilityIndex, facilityName, vertices, indices, TriangleWinding.Clockwise, structure)
                    : null;
                if (shape is not null)
                {
                    tally.Meshes++;
                    if (ground)
                        tally.Ground++;
                }
                else
                    tally.Meshes++; // the Unity builder counts the collider even when its mesh has no triangles
            }

            if (collision.Box is { } box)
            {
                var size = new V(System.Math.Abs(box.SizeX), System.Math.Abs(box.SizeY), System.Math.Abs(box.SizeZ));
                var scaled = ((float)(size.X * pose.Scale.X), (float)(size.Y * pose.Scale.Y), (float)(size.Z * pose.Scale.Z));
                var ground = collision.GroundByName || FacilityCollisionClassification.IsGroundSlabBox(pose.RotationQuaternion, scaled, ((float)rootUp.X, (float)rootUp.Y, (float)rootUp.Z));
                // A trigger volume (the pad's PadFXReceiver) is not a surface: Unity's physics lets a craft through it, so it is
                // counted as authored but gives no shape (plan 294: it had been a solid plane 2.4 cm under the pad marker).
                if (!box.Common.Enabled || box.Common.IsTrigger)
                    tally.DisabledBoxes++;
                else
                {
                    var centre = pose.Position + pose.Rotation.Apply(new V(box.CenterX * pose.Scale.X, box.CenterY * pose.Scale.Y, box.CenterZ * pose.Scale.Z));
                    var ax = pose.Rotation.Apply(new V(1, 0, 0));
                    var ay = pose.Rotation.Apply(new V(0, 1, 0));
                    var az = pose.Rotation.Apply(new V(0, 0, 1));
                    _world.AddBox($"col_box_{node.Name}", ground, facilityIndex, facilityName,
                        ToBodyFixed(centre), ToBodyFixedDirection(ax), ToBodyFixedDirection(ay), ToBodyFixedDirection(az),
                        new Vec3(size.X * pose.Scale.X * 0.5, size.Y * pose.Scale.Y * 0.5, size.Z * pose.Scale.Z * 0.5), structure);
                    tally.Boxes++;
                    if (ground)
                        tally.Ground++;
                }
            }

            if (collision.Sphere is not null)
                tally.Spheres++;
            if (collision.Capsule is { } capsule)
            {
                // Unity: the radius takes the larger scale of the two axes across the capsule, the height the scale along it.
                var dir = capsule.Direction is >= 0 and <= 2 ? capsule.Direction : 1;
                double[] sc = { pose.Scale.X, pose.Scale.Y, pose.Scale.Z };
                var across = System.Math.Max(sc[(dir + 1) % 3], sc[(dir + 2) % 3]);
                var along = sc[dir];
                var axisLocal = pose.Rotation.Apply(new V(dir == 0 ? 1 : 0, dir == 1 ? 1 : 0, dir == 2 ? 1 : 0));
                var centre = pose.Position + pose.Rotation.Apply(new V(capsule.CenterX * pose.Scale.X, capsule.CenterY * pose.Scale.Y, capsule.CenterZ * pose.Scale.Z));
                var radius = System.Math.Abs(capsule.Radius) * across;
                var height = System.Math.Max(System.Math.Abs(capsule.Height) * along, radius * 2);
                if (!capsule.Common.Enabled || capsule.Common.IsTrigger)
                    tally.DisabledCapsules++;
                else
                {
                    _world.AddCapsule($"col_capsule_{node.Name}", collision.GroundByName, facilityIndex, facilityName,
                        ToBodyFixed(centre), ToBodyFixedDirection(axisLocal), radius, height, structure);
                    tally.Capsules++;
                    if (collision.GroundByName)
                        tally.Ground++;
                }
            }
        }

        foreach (var child in node.Children)
            Walk(child, world, false, rootUp, facilityIndex, facilityName,
                isRoot ? Bodies.FacilityStructures.StructureOf(facilityName, child.Name) : structure, tally);
    }

    private Vec3 ToBodyFixed(V siteLocal)
    {
        var p = _frame.LocalToBodyFixed((siteLocal.X, siteLocal.Y, siteLocal.Z));
        return new Vec3(p.X, p.Y, p.Z);
    }

    private Vec3 ToBodyFixedDirection(V siteLocal)
    {
        var p = _frame.LocalDirectionToBodyFixed((siteLocal.X, siteLocal.Y, siteLocal.Z));
        return new Vec3(p.X, p.Y, p.Z);
    }

    // ---- Small matrix type: 3x3 plus translation, columns are the images of the unit axes -------------------

    private readonly record struct V(double X, double Y, double Z)
    {
        public static V operator +(V a, V b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public double Length => System.Math.Sqrt(X * X + Y * Y + Z * Z);
        public V Normalized => Length is var l && l > 0 ? new V(X / l, Y / l, Z / l) : this;
        public static double Dot(V a, V b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        public static V Cross(V a, V b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    }

    private readonly record struct Rot(V C0, V C1, V C2)
    {
        public V Apply(V v) => new(
            C0.X * v.X + C1.X * v.Y + C2.X * v.Z,
            C0.Y * v.X + C1.Y * v.Y + C2.Y * v.Z,
            C0.Z * v.X + C1.Z * v.Y + C2.Z * v.Z);
    }

    private readonly record struct Poser(V Position, Rot Rotation, SceneQuaternion RotationQuaternion, V Scale);

    private readonly record struct Mat(V C0, V C1, V C2, V T)
    {
        public Rot Rotation => new(C0, C1, C2);

        public static Mat Trs((float X, float Y, float Z) p, SceneQuaternion q, (float X, float Y, float Z) s)
        {
            double x = q.X, y = q.Y, z = q.Z, w = q.W;
            var n = System.Math.Sqrt(x * x + y * y + z * z + w * w);
            if (n > 0)
            {
                x /= n; y /= n; z /= n; w /= n;
            }
            var r0 = new V(1 - 2 * (y * y + z * z), 2 * (x * y + z * w), 2 * (x * z - y * w));
            var r1 = new V(2 * (x * y - z * w), 1 - 2 * (x * x + z * z), 2 * (y * z + x * w));
            var r2 = new V(2 * (x * z + y * w), 2 * (y * z - x * w), 1 - 2 * (x * x + y * y));
            return new Mat(Scale(r0, s.X), Scale(r1, s.Y), Scale(r2, s.Z), new V(p.X, p.Y, p.Z));
        }

        private static V Scale(V v, double k) => new(v.X * k, v.Y * k, v.Z * k);

        public static Mat operator *(Mat a, Mat b)
        {
            V Apply(V v) => new(
                a.C0.X * v.X + a.C1.X * v.Y + a.C2.X * v.Z,
                a.C0.Y * v.X + a.C1.Y * v.Y + a.C2.Y * v.Z,
                a.C0.Z * v.X + a.C1.Z * v.Y + a.C2.Z * v.Z);
            return new Mat(Apply(b.C0), Apply(b.C1), Apply(b.C2), Apply(b.T) + a.T);
        }

        /// <summary>The pose Unity's builder reads off the matrix: position, <c>LookRotation(column 2, column 1)</c>, column lengths.</summary>
        public Poser Pose()
        {
            var scale = new V(C0.Length, C1.Length, C2.Length);
            var forward = C2.Normalized;
            var right = V.Cross(C1.Normalized, forward).Normalized;
            var up = V.Cross(forward, right);
            var rot = new Rot(right, up, forward);
            return new Poser(T, rot, ToQuaternion(rot), scale);
        }

        private static SceneQuaternion ToQuaternion(Rot m)
        {
            double m00 = m.C0.X, m10 = m.C0.Y, m20 = m.C0.Z;
            double m01 = m.C1.X, m11 = m.C1.Y, m21 = m.C1.Z;
            double m02 = m.C2.X, m12 = m.C2.Y, m22 = m.C2.Z;
            var trace = m00 + m11 + m22;
            double x, y, z, w;
            if (trace > 0)
            {
                var s = System.Math.Sqrt(trace + 1.0) * 2;
                w = 0.25 * s; x = (m21 - m12) / s; y = (m02 - m20) / s; z = (m10 - m01) / s;
            }
            else if (m00 > m11 && m00 > m22)
            {
                var s = System.Math.Sqrt(1.0 + m00 - m11 - m22) * 2;
                w = (m21 - m12) / s; x = 0.25 * s; y = (m01 + m10) / s; z = (m02 + m20) / s;
            }
            else if (m11 > m22)
            {
                var s = System.Math.Sqrt(1.0 + m11 - m00 - m22) * 2;
                w = (m02 - m20) / s; x = (m01 + m10) / s; y = 0.25 * s; z = (m12 + m21) / s;
            }
            else
            {
                var s = System.Math.Sqrt(1.0 + m22 - m00 - m11) * 2;
                w = (m10 - m01) / s; x = (m02 + m20) / s; y = (m12 + m21) / s; z = 0.25 * s;
            }
            return new SceneQuaternion((float)x, (float)y, (float)z, (float)w);
        }
    }
}
