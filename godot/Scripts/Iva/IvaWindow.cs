// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Model;

namespace Periapsis.GodotHead.Iva;

/// <summary>
/// A window camera of a built room (plan 683, an <c>InternalCameraSwitch</c>): the collider the player double-clicks and the camera node the view moves to. The collider's shape is
/// whatever the model gives its node (a box, a sphere, a capsule or a collision mesh, all read as triangles in the node's own frame), picked with a ray; hovering draws the same shape as
/// a translucent highlight so the player can see it is clickable.
/// </summary>
public sealed class IvaWindow
{
    /// <summary>The highlight colour of a hovered window collider.</summary>
    public static readonly Color HighlightColour = new(0.35f, 0.78f, 1f, 0.30f);

    /// <summary>One piece of a collider's shape: a mesh in the collider node's frame and its triangles there.</summary>
    public sealed class Shape
    {
        public Mesh Mesh = null!;
        public Transform3D Local = Transform3D.Identity;
        public Vector3[] Faces = Array.Empty<Vector3>();
        public MeshInstance3D? Highlight;
    }

    private static StandardMaterial3D? _highlightMaterial;

    private readonly List<Shape> _shapes = new();
    private bool _hover;

    public IvaWindow(int index, string colliderName, string cameraName, Node3D? collider, Node3D? camera)
    {
        Index = index;
        ColliderName = colliderName;
        CameraName = cameraName;
        Collider = collider;
        Camera = camera;
    }

    public int Index { get; }

    public string ColliderName { get; }

    public string CameraName { get; }

    /// <summary>The collider's node and the camera's, or null where the model has no such node.</summary>
    public Node3D? Collider { get; }

    public Node3D? Camera { get; }

    public IReadOnlyList<Shape> Shapes => _shapes;

    /// <summary>True when the window can be picked and switched to.</summary>
    public bool Usable => Collider is not null && Camera is not null && _shapes.Count > 0;

    /// <summary>True while the highlight is drawn.</summary>
    public bool Hover
    {
        get => _hover;
        set
        {
            if (_hover == value)
                return;
            _hover = value;
            foreach (var shape in _shapes)
            {
                if (shape.Highlight is { } h && GodotObject.IsInstanceValid(h))
                    h.Visible = value;
            }
        }
    }

    /// <summary>Adds a piece of the collider's shape: <paramref name="mesh"/> placed by <paramref name="local"/> in the collider node's frame. The highlight is built hidden.</summary>
    public void AddShape(Mesh mesh, Transform3D local)
    {
        if (Collider is null)
            return;
        var faces = mesh.GetFaces();
        for (var i = 0; i < faces.Length; i++)
            faces[i] = local * faces[i];
        _highlightMaterial ??= new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = HighlightColour,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = true,
        };
        var highlight = new MeshInstance3D
        {
            Name = "WindowHighlight",
            Mesh = mesh,
            Transform = local,
            MaterialOverride = _highlightMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = _hover,
        };
        Collider.AddChild(highlight);
        _shapes.Add(new Shape { Mesh = mesh, Local = local, Faces = faces, Highlight = highlight });
    }

    /// <summary>
    /// The nearest hit of the ray (<paramref name="origin"/>, unit <paramref name="direction"/>, world space) with the collider, as the distance along it. Both faces of a triangle count: a
    /// window seen from either side is hit.
    /// </summary>
    public bool TryHit(Vector3 origin, Vector3 direction, out double distance)
    {
        distance = double.MaxValue;
        if (!Usable || !GodotObject.IsInstanceValid(Collider))
            return false;
        var inverse = Collider!.GlobalTransform.AffineInverse();
        var o = inverse * origin;
        var d = inverse.Basis * direction;
        var hit = false;
        foreach (var shape in _shapes)
        {
            var f = shape.Faces;
            for (var i = 0; i + 2 < f.Length; i += 3)
            {
                if (RayTriangle(o, d, f[i], f[i + 1], f[i + 2], out var t) && t < distance)
                {
                    distance = t;
                    hit = true;
                }
            }
        }
        return hit;
    }

    /// <summary>Möller-Trumbore, both faces; <paramref name="t"/> is in units of <paramref name="d"/>.</summary>
    public static bool RayTriangle(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out double t)
    {
        t = 0.0;
        var e1 = b - a;
        var e2 = c - a;
        var p = d.Cross(e2);
        double det = e1.Dot(p);
        if (Math.Abs(det) < 1e-12)
            return false;
        var inv = 1.0 / det;
        var s = o - a;
        var u = s.Dot(p) * inv;
        if (u < 0.0 || u > 1.0)
            return false;
        var q = s.Cross(e1);
        var v = d.Dot(q) * inv;
        if (v < 0.0 || u + v > 1.0)
            return false;
        t = e2.Dot(q) * inv;
        return t > 0.0;
    }

    /// <summary>The world-space centre of the collider's bounding box (harness; where a ray is aimed to hit it).</summary>
    public Vector3 Centre()
    {
        if (!Usable || Collider is null)
            return Vector3.Zero;
        var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        var toWorld = Collider.GlobalTransform;
        foreach (var shape in _shapes)
        {
            foreach (var face in shape.Faces)
            {
                var p = toWorld * face;
                min = new Vector3(Math.Min(min.X, p.X), Math.Min(min.Y, p.Y), Math.Min(min.Z, p.Z));
                max = new Vector3(Math.Max(max.X, p.X), Math.Max(max.Y, p.Y), Math.Max(max.Z, p.Z));
            }
        }
        return (min + max) * 0.5f;
    }

    /// <summary>The pose of the window's camera in world space: at its node, looking along the node's forward (model +z) with model +y up, like a person's eye node.</summary>
    public Transform3D CameraPose() => IvaView.EyePose(Camera!.GlobalTransform, Vector3.Zero, 0, 0);

    /// <summary>The shape of a primitive collider as the mesh and placement in the node's Godot frame, or null for a shape this does not draw.</summary>
    public static (Mesh Mesh, Transform3D Local)? FromPrimitive(ObjectNode node)
    {
        if (node.BoxCollider is { } box)
            return Box(box.SizeX, box.SizeY, box.SizeZ, box.CenterX, box.CenterY, box.CenterZ);
        if (node.SphereCollider is { } sphere)
            return Sphere(sphere.Radius, sphere.CenterX, sphere.CenterY, sphere.CenterZ);
        if (node.CapsuleCollider is { } capsule)
            return Capsule(capsule.Radius, capsule.Height, capsule.Direction, capsule.CenterX, capsule.CenterY, capsule.CenterZ);
        // The small collider chunks (docs/02 section 8.9, docs/28 section 2): a leading byte, then the fields.
        foreach (var chunk in node.RawChunks)
        {
            var p = chunk.Payload;
            switch (chunk.Tag)
            {
                case 28 when p.Length >= 25:
                    return Box(F(p, 1), F(p, 5), F(p, 9), F(p, 13), F(p, 17), F(p, 21));
                case 26 when p.Length >= 17:
                    return Sphere(F(p, 1), F(p, 5), F(p, 9), F(p, 13));
                case 27 when p.Length >= 25:
                    return Capsule(F(p, 1), F(p, 5), BitConverter.ToInt32(p, 9), F(p, 13), F(p, 17), F(p, 21));
            }
        }
        return null;
    }

    private static float F(byte[] p, int at) => BitConverter.ToSingle(p, at);

    private static (Mesh Mesh, Transform3D Local) Box(float sx, float sy, float sz, float cx, float cy, float cz)
    {
        var f = GodotFrames.ModelBasis;
        var size = f * new Vector3(sx, sy, sz);
        return (new BoxMesh { Size = new Vector3(Math.Abs(size.X), Math.Abs(size.Y), Math.Abs(size.Z)) }, new Transform3D(Basis.Identity, f * new Vector3(cx, cy, cz)));
    }

    private static (Mesh Mesh, Transform3D Local) Sphere(float radius, float cx, float cy, float cz) =>
        (new SphereMesh { Radius = radius, Height = radius * 2f }, new Transform3D(Basis.Identity, GodotFrames.ModelBasis * new Vector3(cx, cy, cz)));

    private static (Mesh Mesh, Transform3D Local) Capsule(float radius, float height, int direction, float cx, float cy, float cz)
    {
        var f = GodotFrames.ModelBasis;
        var axis = f * (direction switch { 0 => Vector3.Right, 2 => Vector3.Back, _ => Vector3.Up });
        var basis = Math.Abs(axis.X) > 0.5f ? new Basis(Vector3.Back, Mathf.Pi * 0.5f) : Math.Abs(axis.Z) > 0.5f ? new Basis(Vector3.Right, Mathf.Pi * 0.5f) : Basis.Identity;
        return (new CapsuleMesh { Radius = radius, Height = Math.Max(height, radius * 2f) }, new Transform3D(basis, f * new Vector3(cx, cy, cz)));
    }
}
