// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// The one place where sim and Unity-authored data become Godot space. Read docs/23-axes-and-handedness.md §1.2 first.
/// </summary>
/// <remarks>
/// <para><b>Sim vectors.</b> Inertial and camera-local vectors (<see cref="Vec3"/>, <see cref="Float3"/>) are right-handed
/// Z-up. Godot is right-handed Y-up. The map (x, y, z) → (x, z, −y) is a rotation of −90° about X (determinant +1), so
/// directions and positions need no mirror. Rotations are conjugated by the same rotation (q' = b·q·b⁻¹).</para>
/// <para><b>Camera-local snapshot vectors are sim frame.</b> <c>CameraProjection.ProjectToCameraLocal</c> is only a
/// translation (<c>float(world − origin)</c>), and <c>SimPresentationAdapter.CameraLocalDirection</c> differences two such
/// points. Nothing in the adapter swaps axes, so the same mapping applies to <c>RenderVesselSnapshot</c> positions,
/// <c>Forward/Up</c> and <c>CameraLocalSunDirection</c>. Only the Unity host applies <c>SimDirToDisplay</c>.</para>
/// <para><b>Unity-authored meshes.</b> <c>.mu</c> geometry is authored in Unity's left-handed space, which is a mirror of
/// the sim frame (docs/23 §1.2). The import takes exactly one reflection S (negate X; <see cref="MeshPosition"/>), which
/// makes the numbers right-handed sim-assembly numbers. The triangle order is kept (both engines cull clockwise-front, plan 271), and normals and
/// tangents are reflected with the positions. <see cref="ModelBasis"/> = M·S is the complete map from <c>.mu</c> numbers into Godot local space, and
/// every node of a model hierarchy is converted by conjugation with it (<see cref="ModelNodeTransform"/>).</para>
/// <para><b>The craft as built (plan 281).</b> The craft file's numbers are those same left-handed ones; the sim maps them to its right-handed body frame once (X negated,
/// <c>CraftAssembly.AssemblyToBodyPosition</c>), so the body frame IS the craft as built (its +X axis is the pilot's left, docs/23 §1.4). A part is posed with its body-frame pose as it
/// is (<see cref="VesselPartTransform"/>) and a body-frame vector drawn on screen takes the plain sim-to-Godot map (<see cref="Position(Vec3)"/>, <see cref="Direction(Vec3)"/>).</para>
/// </remarks>
public static class GodotFrames
{
    // Rotation of -90 degrees about X: the sim → Godot basis. Maps (x, y, z) → (x, z, -y).
    private static readonly Quaternion SimToGodotBasis = new(-System.Math.Sqrt(0.5), 0, 0, System.Math.Sqrt(0.5));

    /// <summary>The sim → Godot basis M as a matrix (a proper rotation).</summary>
    public static Basis SimBasis => new(SimToGodotBasis);

    /// <summary>
    /// Model-space frame map F = M·S, from <c>.mu</c> numbers (Unity-authored) to Godot local space. Orthogonal with
    /// determinant −1, because S is the only improper factor.
    /// </summary>
    public static Basis ModelBasis => SimBasis * Basis.FromScale(new Vector3(-1, 1, 1));

    /// <summary>Sim position (Z-up) → Godot (Y-up).</summary>
    public static Vector3 Position(Vec3 v) => new(v.X, v.Z, -v.Y);

    /// <summary>Sim direction (Z-up) → Godot (Y-up). Same map as <see cref="Position"/>.</summary>
    public static Vector3 Direction(Vec3 v) => new(v.X, v.Z, -v.Y);

    /// <summary>Camera-local snapshot vector (sim frame, float32) → Godot. Float→double widening is implicit; no rounding.</summary>
    public static Vector3 Direction(Float3 v) => new(v.X, v.Z, -v.Y);

    /// <summary>Camera-local snapshot position (sim frame, float32) → Godot.</summary>
    public static Vector3 Position(Float3 v) => new(v.X, v.Z, -v.Y);

    /// <summary>
    /// Plan 300: draw positions from the snapshot's float64 camera-local fields (<c>CameraLocalPositionExact</c>) instead of the float32 ones. Needs the double-precision
    /// engine build, which this head already requires. Default false: the float32 camera-local path.
    /// </summary>
    public static bool ExactPositions { get; set; }

    /// <summary>
    /// Plan 300: where the camera-local origin sits in the Godot world, metres (double). Zero (default) is the floating origin: the controlled vessel stands at the scene origin.
    /// The head sets it each frame to the home body's negated place so the body stands still at the scene origin and the vessel is at its true place (<c>-precision *-abs</c>).
    /// </summary>
    public static Vector3 SceneOrigin { get; set; }

    /// <summary>A body's camera-local position as the scene draws it (float32 or float64 by <see cref="ExactPositions"/>), in sim axes.</summary>
    public static Vec3 LocalSim(Periapsis.Sim.Presentation.RenderBodySnapshot b) =>
        ExactPositions ? b.CameraLocalPositionExact : new Vec3(b.CameraLocalPosition.X, b.CameraLocalPosition.Y, b.CameraLocalPosition.Z);

    /// <summary>A vessel's camera-local position as the scene draws it (float32 or float64 by <see cref="ExactPositions"/>), in sim axes.</summary>
    public static Vec3 LocalSim(Periapsis.Sim.Presentation.RenderVesselSnapshot v) =>
        ExactPositions ? v.CameraLocalPositionExact : new Vec3(v.CameraLocalPosition.X, v.CameraLocalPosition.Y, v.CameraLocalPosition.Z);

    /// <summary>A camera-local sim position (already double) in the Godot world: the scene origin plus the axis map.</summary>
    public static Vector3 WorldFromLocal(Vec3 cameraLocal) => SceneOrigin + Position(cameraLocal);

    /// <summary>A body's place in the Godot world this frame (<see cref="LocalSim(Periapsis.Sim.Presentation.RenderBodySnapshot)"/> placed by <see cref="SceneOrigin"/>).</summary>
    public static Vector3 Position(Periapsis.Sim.Presentation.RenderBodySnapshot b) => WorldFromLocal(LocalSim(b));

    /// <summary>A vessel's place in the Godot world this frame.</summary>
    public static Vector3 Position(Periapsis.Sim.Presentation.RenderVesselSnapshot v) => WorldFromLocal(LocalSim(v));

    /// <summary>Sim orientation → Godot orientation: b·q·b⁻¹ with b the sim→Godot basis.</summary>
    public static Quaternion Rotation(Quat q)
    {
        var g = new Quaternion(q.X, q.Y, q.Z, q.W);
        return SimToGodotBasis * g * Conjugate(SimToGodotBasis);
    }

    /// <summary>Unity-authored mesh position or normal → right-handed sim numbers. Negates X (the one reflection).</summary>
    public static Vector3 MeshPosition(Vector3 p) => new(-p.X, p.Y, p.Z);

    /// <summary>Unity-authored mesh normal → sim numbers. Same reflection as <see cref="MeshPosition"/>.</summary>
    public static Vector3 MeshNormal(Vector3 n) => new(-n.X, n.Y, n.Z);

    /// <summary>Unity-authored tangent (xyz + bitangent sign w) → sim numbers. Negates X and flips w.</summary>
    public static Vector4 MeshTangent(Vector4 t) => new(-t.X, t.Y, t.Z, -t.W);

    /// <summary>
    /// Triangle indices after the reflection: unchanged. Unity and Godot both treat clockwise triangles (seen from the front)
    /// as front faces, and the reflection is exactly the left-handed to right-handed change, so it keeps the visual winding.
    /// Plan 271: plan 258 reversed the order here, which made every imported mesh inside-out (parts looked see-through).
    /// </summary>
    public static (int A, int B, int C) MeshTriangle(int a, int b, int c) => (a, b, c);

    /// <summary>
    /// A <c>.mu</c> vertex or position in Godot local model space: F·p = M(S·p). Use for every vertex of a model.
    /// </summary>
    public static Vector3 ModelPoint(Vector3 p) => SimMap(MeshPosition(p));

    /// <summary>A <c>.mu</c> normal in Godot local model space: F·n.</summary>
    public static Vector3 ModelNormal(Vector3 n) => SimMap(MeshNormal(n));

    /// <summary>
    /// A Unity local TRS node (position, rotation, scale) in model space → Godot local transform, F·T·F⁻¹. Position becomes
    /// F·p; rotation becomes F·R·F⁻¹ = M·(S·R·S)·M⁻¹; scale is not unchanged but permuted (diag(a,b,c) → diag(a,c,b)),
    /// because M swaps the Y and Z axes. The formula is exact for any node in the tree.
    /// </summary>
    public static Transform3D ModelNodeTransform(Vector3 position, Quaternion rotation, Vector3 scale)
    {
        var f = ModelBasis;
        var basis = f * new Basis(rotation) * Basis.FromScale(scale) * f.Inverse();
        return new Transform3D(basis, f * position);
    }

    /// <summary>
    /// A pose delta that <c>sim/Presentation/PartPoseRules</c> gives in a model's own Unity-authored local axes (<c>rest * delta</c>),
    /// as the Godot basis to compose after the imported node's rest basis (plan 264). A node's imported basis is F·R·F⁻¹ (see
    /// <see cref="ModelNodeTransform"/>), so the delta is F·D·F⁻¹: the same rotation conjugated by the reflecting import map, which
    /// reflects the axis and negates the angle, and keeps the delta a proper rotation (det F is −1 twice).
    /// </summary>
    public static Basis ModelRotationDelta(Quaternion unityDelta)
    {
        var f = ModelBasis;
        return f * new Basis(unityDelta) * f.Inverse();
    }

    /// <summary>A node's Godot local basis read back into the model's own Unity-authored axes: F⁻¹·B·F (the inverse of <see cref="ModelNodeTransform"/>'s conjugation).</summary>
    public static Basis ToModelBasis(Basis godotLocal)
    {
        var f = ModelBasis;
        return f.Inverse() * godotLocal * f;
    }

    /// <summary>A Godot local vector or point of a model node read back into the model's own axes: F⁻¹·v.</summary>
    public static Vector3 ToModelVector(Vector3 godotLocal) => ModelBasis.Inverse() * godotLocal;

    /// <summary>
    /// A node transform built by <see cref="ModelNodeTransform"/> read back as the Unity local TRS it came from (plan 265): position
    /// F⁻¹·o, rotation and scale from the model-axes basis R·S (columns are scale times the rotated axes, so the rotation is the
    /// normalised columns). Exact for any node of a model tree whose own scale is a diagonal in its authored axes.
    /// </summary>
    public static (Vector3 Position, Quaternion Rotation, Vector3 Scale) ToModelTrs(Transform3D godotLocal)
    {
        var b = ToModelBasis(godotLocal.Basis);
        var sx = b.X.Length();
        var sy = b.Y.Length();
        var sz = b.Z.Length();
        var rotation = new Basis(b.X / sx, b.Y / sy, b.Z / sz);
        if (rotation.Determinant() < 0)
        {
            // A negative scale on one axis (a mirrored child): fold the sign into X so the rotation stays proper.
            sx = -sx;
            rotation = new Basis(b.X / sx, b.Y / sy, b.Z / sz);
        }
        return (ToModelVector(godotLocal.Origin), rotation.GetRotationQuaternion().Normalized(), new Vector3(sx, sy, sz));
    }

    /// <summary>A translation delta in a model's Unity-authored local axes (a strut's travel), in the imported node's parent space: F·d.</summary>
    public static Vector3 ModelTranslationDelta(Vector3 unityDelta) => ModelBasis * unityDelta;

    /// <summary>
    /// Float-only tangent conversion for vertex buffers (Godot's tangent array is float[]). xyzw in place: F applied to xyz,
    /// and w flips once. Pure negation and permutation, so no Godot component is cast. Equals <see cref="MeshTangent"/>
    /// followed by <see cref="Direction(Vec3)"/>'s map on xyz.
    /// </summary>
    public static void ModelTangentInPlace(float[] t, int offset)
    {
        var x = t[offset];
        var y = t[offset + 1];
        var z = t[offset + 2];
        var w = t[offset + 3];
        t[offset] = -x;
        t[offset + 1] = z;
        t[offset + 2] = -y;
        t[offset + 3] = -w;
    }

    /// <summary>
    /// Vessel attitude from the snapshot's body axes (nose = body +Z, up = body +Y, both sim frame) → Godot basis. The
    /// right axis is up × forward (right-handed body frame). The sim matrix M-conjugated: M·R·M⁻¹, which is exactly
    /// <see cref="Rotation"/> of the attitude quaternion.
    /// </summary>
    public static Basis RotationFromBodyAxes(Vec3 forward, Vec3 up)
    {
        var z = forward.Normalized;
        var y = (up - z * Vec3.Dot(up, z)).Normalized;
        var x = Cross(y, z);
        var simColumns = new Basis(
            new Vector3(x.X, x.Y, x.Z),
            new Vector3(y.X, y.Y, y.Z),
            new Vector3(z.X, z.Y, z.Z));
        return SimBasis * simColumns * SimBasis.Inverse();
    }

    /// <summary>Snapshot axes (camera-local, float32) → Godot basis. See <see cref="RotationFromBodyAxes(Vec3, Vec3)"/>.</summary>
    public static Basis RotationFromBodyAxes(Float3 forward, Float3 up) =>
        RotationFromBodyAxes(new Vec3(forward.X, forward.Y, forward.Z), new Vec3(up.X, up.Y, up.Z));

    private static Vec3 Cross(Vec3 a, Vec3 b) =>
        new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    /// <summary>The sim-to-Godot map applied to an already-Godot-typed vector (same as Direction(Vec3)).</summary>
    private static Vector3 SimMap(Vector3 v) => new(v.X, v.Z, -v.Y);

    private static Quaternion Conjugate(Quaternion q) => new(-q.X, -q.Y, -q.Z, q.W);

    /// <summary>
    /// A part's holder transform under the vessel root, from the snapshot's body-frame pose (plan 281). The body frame IS the craft as built (the sim maps the
    /// craft file's left-handed numbers to its right-handed frame once, <c>CraftAssembly.AssemblyToBodyPosition</c>), so this head poses a part with the plain sim-to-Godot
    /// map: origin <c>S·P</c>, basis <c>S·Q·S⁻¹</c> with Q the model rotation <c>VesselBodyLocalRotation · B</c>. The part's mesh is already reflected by the import
    /// (<see cref="ModelBasis"/>), which is what turns the model's left-handed numbers into this frame's: a model vertex m sits at <c>S·(P + Q·(M·m))</c>.
    /// (Plans 258 and 278 posed it with the body frame's X mirrored, because the sim then held the mirror image of the craft; plan 281 moved that mirror into the sim.)
    /// </summary>
    /// <param name="bodyPosition">The snapshot's <c>VesselBodyLocalPosition</c>.</param>
    /// <param name="modelRotation">The model's rotation in the body frame, <c>VesselBodyLocalRotation · AssemblyToBodyBasis</c>.</param>
    public static Transform3D VesselPartTransform(Vec3 bodyPosition, Quat modelRotation) =>
        new(new Basis(Rotation(modelRotation)), Position(bodyPosition));

    /// <summary>
    /// Plan 638: a flipped part's holder transform (a Radial twin, a true reflection): the holder with its basis scaled by -1 along the part's own axis <paramref name="axis"/> (0 to 2, the
    /// model's numbers, the <c>.mu</c> axes the craft file's <c>mir</c> names). The meshes under the holder are in the import's frame F = M·S (<see cref="ModelBasis"/>), so a negation of the
    /// model's axis a is the scale along the holder's axis that F maps it to: model X to X, model Y to Z, model Z to Y (the sign does not matter to a scale). The basis then has determinant -1;
    /// Godot draws a mesh under such a transform with its faces culled and shaded the right way round, and takes the normals through the inverse transpose.
    /// </summary>
    public static Transform3D FlippedPartTransform(Transform3D holder, int axis) =>
        new(holder.Basis * Basis.FromScale(new Vector3(axis == 0 ? -1 : 1, axis == 2 ? -1 : 1, axis == 1 ? -1 : 1)), holder.Origin);

    /// <summary>
    /// Plan 638: a rotation <paramref name="turn"/> given in the frame of a node under a flipped holder, conjugated by the reflection D the flip makes in that frame, <c>D R D</c>.
    /// <paramref name="nodeFrame"/> is the node's frame in the world (the parent's global basis times the node's rest basis: improper under a flipped holder) and
    /// <paramref name="flipNormalWorld"/> the world normal of the plane the holder's flip reflects across. With <c>Mn = nodeFrame</c> and the world reflection <c>F</c>, <c>D = Mn⁻¹ F Mn</c>, so
    /// <c>Mn (D R D) Mn⁻¹ = F (Mn R Mn⁻¹) F</c> and, because <c>F·Mn</c> is the node's frame as it would be without the flip, the world sees exactly the rotation the unflipped part would have
    /// made (a mirror image of a left turn is a right turn: this makes both wheels of a pair turn the same way).
    /// </summary>
    public static Basis FlipConjugate(Basis turn, Basis nodeFrame, Vector3 flipNormalWorld)
    {
        var n = (nodeFrame.Inverse() * flipNormalWorld).Normalized();
        var reflection = new Basis(
            Vector3.Right - n * (2f * n.X),
            Vector3.Up - n * (2f * n.Y),
            Vector3.Back - n * (2f * n.Z));
        return reflection * turn * reflection;
    }

    /// <summary>
    /// Boot-time self-checks (<c>-harness selftest</c>). Throws <see cref="InvalidOperationException"/> on the first failure.
    /// </summary>
    /// <returns>The number of checks that passed.</returns>
    public static int SelfTest()
    {
        var passed = 0;

        // 1. Independent truth: sim up (+Z) is Godot up (+Y); sim +Y is Godot forward (-Z).
        Require(Direction(Vec3.UnitZ).IsEqualApprox(Vector3.Up), "sim +Z must map to Godot up");
        Require(Direction(Vec3.UnitY).IsEqualApprox(Vector3.Forward), "sim +Y must map to Godot forward (-Z)");
        passed += 2;

        // 2. Sim→Godot position map is a proper rotation (determinant +1).
        var ex = Direction(Vec3.UnitX);
        var ey = Direction(Vec3.UnitY);
        var ez = Direction(Vec3.UnitZ);
        Require(System.Math.Abs(ex.Dot(ey.Cross(ez)) - 1.0) < 1e-12, "sim→Godot map must have determinant +1");
        passed++;

        // 3. Mesh conversion is a reflection (determinant -1) in Unity-authored space.
        var mx = MeshPosition(new Vector3(1, 0, 0));
        var my = MeshPosition(new Vector3(0, 1, 0));
        var mz = MeshPosition(new Vector3(0, 0, 1));
        Require(System.Math.Abs(mx.Dot(my.Cross(mz)) + 1.0) < 1e-12, "mesh conversion must have determinant -1");
        passed++;

        // 4. Quaternion consistency: rotate-then-convert equals convert-then-rotate with the converted quaternion.
        var quats = new[]
        {
            Quat.FromAxisAngle(new Vec3(1, 2, 3).Normalized, 0.7),
            Quat.FromAxisAngle(Vec3.UnitZ, System.Math.PI / 2),
            Quat.FromAxisAngle(Vec3.UnitX, -1.1) * Quat.FromAxisAngle(Vec3.UnitY, 0.4),
        };
        var vectors = new[] { Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ, new Vec3(0.3, -2.0, 1.5) };
        foreach (var q in quats)
        {
            var basis = new Basis(Rotation(q));
            foreach (var v in vectors)
            {
                var expected = Direction(q.Rotate(v));
                var actual = basis * Direction(v);
                Require((expected - actual).Length() < 1e-9, "rotation mismatch for quaternion " + q);
                passed++;
            }
        }

        // 5. Composition is preserved: Rotation(q1·q2) == Rotation(q1)·Rotation(q2).
        var q1 = quats[0];
        var q2 = quats[2];
        var composed = new Basis(Rotation(q1 * q2)) * Vector3.Up;
        var product = new Basis(Rotation(q1)) * (new Basis(Rotation(q2)) * Vector3.Up);
        Require((composed - product).Length() < 1e-9, "quaternion composition not preserved");
        passed++;

        // 6. Mesh winding (plan 271). Both engines cull clockwise-front, and in both the right-handed cross (b - a) x (c - a)
        // of a front face points into the surface. The reflection negates a cross product (cross(Ra, Rb) = -R cross(a, b) for
        // a mirror R), so keeping the triangle order yields minus the reflected source cross: still the inward side. The
        // reversed order (plan 258's rule) yields plus the reflected source cross, which is the outward side: inside-out.
        var a = new Vector3(0.2, 0.1, 0.0);
        var b = new Vector3(1.0, 0.3, 0.1);
        var c = new Vector3(0.4, 1.2, -0.2);
        var sourceInward = (b - a).Cross(c - a);
        var reflectedInward = -MeshNormal(sourceInward);
        var (ia, ib, ic) = MeshTriangle(0, 1, 2);
        var tri = new[] { MeshPosition(a), MeshPosition(b), MeshPosition(c) };
        var convertedCross = (tri[ib] - tri[ia]).Cross(tri[ic] - tri[ia]);
        Require((convertedCross - reflectedInward).Length() < 1e-9, "kept winding must keep the front face's cross on the inward side");
        var reversedCross = (tri[2] - tri[0]).Cross(tri[1] - tri[0]);
        Require((reversedCross + reflectedInward).Length() < 1e-9, "reversed winding (the plan 258 rule) must put it outward: the negative control");
        passed++;

        // 7. Mesh tangent: X and bitangent sign flip with the reflection.
        var reflected = MeshTangent(new Vector4(1, 0, 0, 1));
        Require(reflected.X == -1 && reflected.W == -1, "mesh tangent must negate X and W");
        passed++;

        // 8. Model frame: F·v equals ModelPoint(v) on the basis vectors and a general vector, and a model +Y (stack axis)
        // lands on Godot (0,0,-1), which is sim +Y after the sim→Godot map.
        var f = ModelBasis;
        foreach (var v in new[] { Vector3.Right, Vector3.Up, Vector3.Back, new Vector3(0.3, -2.0, 1.5) })
        {
            Require((f * v - ModelPoint(v)).Length() < 1e-9, "ModelBasis must equal ModelPoint");
            passed++;
        }
        Require(ModelPoint(Vector3.Up).IsEqualApprox(new Vector3(0, 0, -1)), "model +Y must map to Godot (0,0,-1)");
        passed++;

        // 9. Node transform: for a Unity TRS node (rotation, non-uniform scale, translation), T·F·v equals F·(p + R·S·v).
        var rot = new Quaternion(new Vector3(1, 2, 0.5).Normalized(), 0.6);
        var scale = new Vector3(2.0, 3.0, 0.5);
        var pos = new Vector3(0.4, -1.0, 2.0);
        var node = ModelNodeTransform(pos, rot, scale);
        Require((node.Origin - ModelPoint(pos)).Length() < 1e-9, "node origin must be F·p");
        passed++;
        foreach (var v in new[] { new Vector3(0.3, -2.0, 1.5), new Vector3(1, 1, 0) })
        {
            var unity = pos + new Basis(rot) * (Basis.FromScale(scale) * v);
            Require((node * ModelPoint(v) - ModelPoint(unity)).Length() < 1e-9, "node TRS must match the Unity chain under F");
            passed++;
        }

        // 10. Float tangent path: a model +Y tangent lands on Godot (0,0,-1) with w flipped once.
        var tf = new float[] { 0f, 1f, 0f, 1f };
        ModelTangentInPlace(tf, 0);
        Require(tf[0] == 0f && tf[1] == 0f && tf[2] == -1f && tf[3] == -1f, "float tangent path must match F and flip w");
        passed++;

        // 10b. Plan 638: a rotation commanded in a node's frame under a flipped holder, conjugated by the flip's reflection (FlipConjugate), moves the world exactly as the unflipped part's
        // node does, whatever the parent's pose, the node's rest turn and the flip plane. The flipped parent's global basis is F·P (P the unflipped one, F the world reflection).
        foreach (var (parentQ, restQ, turnQ, normalDir) in new[]
        {
            (quats[0], quats[1], quats[2], new Vector3(0.3f, 1f, -0.5f)),
            (quats[2], quats[0], quats[1], new Vector3(1f, 0f, 0f)),
            (quats[1], quats[1], quats[0], new Vector3(-0.2f, 0.4f, 0.9f)),
        })
        {
            var w = normalDir.Normalized();
            var fw = new Basis(Vector3.Right - w * (2f * w.X), Vector3.Up - w * (2f * w.Y), Vector3.Back - w * (2f * w.Z));
            var parentUnflipped = new Basis(Rotation(parentQ));
            var restBasis = new Basis(Rotation(restQ));
            var commanded = new Basis(Rotation(turnQ));
            var unflippedWorld = parentUnflipped * restBasis * commanded * (parentUnflipped * restBasis).Inverse();
            var nodeFrame = fw * parentUnflipped * restBasis;
            var flipped = FlipConjugate(commanded, nodeFrame, w);
            var flippedWorld = nodeFrame * flipped * nodeFrame.Inverse();
            foreach (var probe in new[] { Vector3.Right, Vector3.Up, Vector3.Back, new Vector3(0.3, -2.0, 1.5) })
            {
                Require((flippedWorld * probe - unflippedWorld * probe).Length() < 1e-9, "a rotation under a flipped holder, conjugated, must be the unflipped part's world rotation");
                passed++;
            }
        }

        // 10c. Plan 1734: a flipped node under an animated parent (a wheel's spin axle under its steering hinge). The parent's world is Op·F·P·s (its animation Op on the left,
        // the holder's flip F, the rest chain P·s). The child's turn must give the unflipped child's world rotation under that animation, whatever Op is. The reflection is taken
        // in the rest chain (F·P·s·r), not in the animated frame (Op·F·P·s·r): a reflection taken in the animated frame moves with the steer, so the spin axle is turned about
        // the wrong axis and tilts out of the wheel's plane the further it rolls.
        foreach (var (parentQ, steerRestQ, steerAnimQ, spinRestQ, spinTurnQ, normalDir) in new[]
        {
            (quats[0], quats[1], quats[2], quats[2], quats[0], new Vector3(0.3f, 1f, -0.5f)),
            (quats[1], quats[2], quats[0], quats[0], quats[1], new Vector3(1f, 0f, 0.2f)),
        })
        {
            var w = normalDir.Normalized();
            var fw = new Basis(Vector3.Right - w * (2f * w.X), Vector3.Up - w * (2f * w.Y), Vector3.Back - w * (2f * w.Z));
            var parent = new Basis(Rotation(parentQ));
            var steerRest = new Basis(Rotation(steerRestQ));
            var steerAnim = new Basis(Rotation(steerAnimQ));
            var spinRest = new Basis(Rotation(spinRestQ));
            var spinTurn = new Basis(Rotation(spinTurnQ));
            // The unflipped child's operator: the parent's animation on the left of the child's own rest chain and turn.
            var unflippedRest = parent * steerRest * spinRest;
            var unflippedOp = steerAnim * unflippedRest * spinTurn * unflippedRest.Inverse();
            // The flipped child: its rest frame is F·P·s·r, its parent's world carries the animation on the left, Op·F·P·s.
            var restFrame = fw * parent * steerRest * spinRest;
            var childTurn = FlipConjugate(spinTurn, restFrame, w);
            var before = restFrame;
            var after = steerAnim * fw * parent * steerRest * spinRest * childTurn;
            var flippedOp = after * before.Inverse();
            foreach (var probe in new[] { Vector3.Right, Vector3.Up, Vector3.Back, new Vector3(0.3, -2.0, 1.5) })
            {
                Require((flippedOp * probe - unflippedOp * probe).Length() < 1e-9, "a flipped node under an animated parent must turn as the unflipped one, reflected in its rest chain");
                passed++;
            }
        }

        // 11. Basis(x, y, z) takes matrix columns: the column-convention every axis-built basis below relies on.
        var cols = new Basis(new Vector3(1, 2, 3), new Vector3(4, 5, 6), new Vector3(7, 8, 9));
        Require((cols * Vector3.Right - new Vector3(1, 2, 3)).Length() < 1e-12, "Basis(x,y,z) must take columns");
        passed++;

        // 12. Attitude from body axes equals the quaternion rotation of the same attitude (Rotation(q) = M·R·M⁻¹).
        foreach (var q in quats)
        {
            var fromAxes = RotationFromBodyAxes(q.Rotate(Vec3.UnitZ), q.Rotate(Vec3.UnitY));
            var expected = new Basis(Rotation(q));
            for (var k = 0; k < 3; k++)
            {
                var probe = k == 0 ? Vector3.Right : k == 1 ? Vector3.Up : Vector3.Back;
                Require((fromAxes * probe - expected * probe).Length() < 1e-9, "RotationFromBodyAxes must equal Rotation(q)");
            }
            passed++;
        }

        // 13. Part pose delta (plan 264): a +30 degree turn about model +X. The Unity pose moves a model vertex v to
        // (x, y cos a - z sin a, y sin a + z cos a) (hand formula for a turn about +X); the Godot node, whose mesh holds F·v and
        // whose own basis got F·D·F⁻¹ on top of its rest, must put the vertex where F puts the Unity result.
        var angle = System.Math.PI / 6.0;
        var delta = new Quaternion(Vector3.Right, angle);
        var deltaBasis = ModelRotationDelta(delta);
        foreach (var v in new[] { new Vector3(0.3, 1.2, -0.7), new Vector3(-1, 0.2, 0.5), new Vector3(0, 1, 0) })
        {
            var unityMoved = new Vector3(
                v.X,
                v.Y * System.Math.Cos(angle) - v.Z * System.Math.Sin(angle),
                v.Y * System.Math.Sin(angle) + v.Z * System.Math.Cos(angle));
            Require((deltaBasis * ModelPoint(v) - ModelPoint(unityMoved)).Length() < 1e-9, "pose delta must land a vertex where the Unity pose puts it");
            passed++;
        }
        // Independent sign check: model +Y (stack axis) turned +30 degrees about model +X leans toward model +Z; in Godot the
        // stack axis is (0,0,-1) and model +Z is (0,1,0), so the vertex moves from (0,0,-1) toward (0,sin,-cos).
        Require((deltaBasis * ModelPoint(Vector3.Up) - new Vector3(0, System.Math.Sin(angle), -System.Math.Cos(angle))).Length() < 1e-9,
            "stack axis must lean toward model +Z, which is Godot +Y");
        passed++;
        // The delta is a proper rotation and the translation delta follows F.
        Require(System.Math.Abs(deltaBasis.Determinant() - 1.0) < 1e-9, "pose delta must be a proper rotation");
        Require((ModelTranslationDelta(new Vector3(0, -1, 0)) - new Vector3(0, 0, 1)).Length() < 1e-9, "model -Y travel must be Godot +Z");
        passed += 2;

        // 14. A model node transform read back as its Unity TRS (plan 265): position, rotation and scale round-trip.
        var trsRot = new Quaternion(new Vector3(0.3, 1, -0.5).Normalized(), 0.8);
        var trsScale = new Vector3(0.5, 2.0, 1.5);
        var trsPos = new Vector3(0.2, -1.0, 0.7);
        var (rp, rr, rs) = ToModelTrs(ModelNodeTransform(trsPos, trsRot, trsScale));
        Require((rp - trsPos).Length() < 1e-9, "TRS position must round-trip");
        Require((rs - trsScale).Length() < 1e-9, "TRS scale must round-trip");
        Require(System.Math.Abs(System.Math.Abs(rr.Dot(trsRot)) - 1.0) < 1e-9, "TRS rotation must round-trip");
        passed += 3;

        // 15. Part pose under the vessel root (plan 278, plan 281). Independent of the chain under test: take an authored pose (assembly numbers as the craft file
        // holds them, Unity left-handed: a position, a rotation with turns about Y and Z, a model vertex), compose the craft as the player built it in the
        // authored space (P + q·m), relabel it right-handed once (negate X, the same map the facility chain uses) and carry it to the body frame by the 90 degree
        // turn about X (which commutes with the X negation) and to Godot by M. The holder chain on the snapshot's numbers (the sim's own assembly-to-body map, which carries that
        // relabelling since plan 281) must land the mesh vertex (M·S·m) at the same place. A holder that missed the relabelling puts a part at authored +X on the craft's left and
        // turns a part that has a rotation about Y or Z the wrong way, which is what made the Aeris wings edge-on.
        var turn = new Quat(System.Math.Sqrt(0.5), 0, 0, System.Math.Sqrt(0.5));
        var authored = new[]
        {
            (P: new Vec3(0.9, 0.4, -2.2), Q: Quat.FromAxisAngle(Vec3.UnitY, 0.7) * Quat.FromAxisAngle(Vec3.UnitZ, -0.3)),
            (P: new Vec3(-1.4, 2.0, 0.6), Q: Quat.FromAxisAngle(new Vec3(0.2, 1, 0.5).Normalized, 2.1)),
            (P: new Vec3(0.0, 1.0, 0.0), Q: Quat.FromAxisAngle(Vec3.UnitX, 1.2)),
        };
        var modelVertices = new[] { new Vector3(0.3, 1.2, -0.7), new Vector3(2.0, 0.1, 0.4), new Vector3(-1, -0.5, 1.5) };
        foreach (var (pa, qa) in authored)
        {
            var snapshotPosition = Periapsis.Sim.Craft.CraftAssembly.AssemblyToBodyPosition(pa);
            var snapshotRotation = Periapsis.Sim.Craft.CraftAssembly.AssemblyToBodyOrientation(qa);
            var modelRotation = snapshotRotation * turn;
            var holder = VesselPartTransform(snapshotPosition, modelRotation);
            foreach (var m in modelVertices)
            {
                var authoredPoint = new Vec3(pa.X, pa.Y, pa.Z) + qa.Rotate(new Vec3(m.X, m.Y, m.Z));
                var relabelled = new Vec3(-authoredPoint.X, authoredPoint.Y, authoredPoint.Z);
                var expected = Direction(turn.Rotate(relabelled));
                var actual = holder * ModelPoint(m);
                Require((expected - actual).Length() < 1e-9, $"part pose must place the vertex where the authored craft puts it, relabelled once: {expected} vs {actual}");
                passed++;
            }
        }

        return passed;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("selftest failed: " + message);
    }
}
