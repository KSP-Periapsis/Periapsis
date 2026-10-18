// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// A person outside and a planted flag (plan 285): the shared pieces of <see cref="CrewFigureRules"/> (project-authored primitives, nothing from the install) built as
/// Godot nodes. A piece's centre and scale are in the body frame of the vessel it belongs to (+Y up, +Z facing, +X sideways), so the pieces are built straight into the
/// vessel root's local frame, where body (x, y, z) is Godot (x, z, -y) (<see cref="GodotFrames.Position(Periapsis.Sim.Math.Vec3)"/>, the root's basis being the conjugation by the sim map).
/// The unit shapes are the ones the Unity head's primitives are: a capsule 2 tall and 1 wide, a sphere 1, a cube 1, a cylinder 2 tall and 1 wide.
/// </summary>
public static class CrewFigureNodes
{
    /// <summary>The person's up in the root-local frame (body +Y).</summary>
    public static readonly Vector3 UpLocal = new(0, 0, -1);

    /// <summary>The person's facing in the root-local frame (body +Z).</summary>
    public static readonly Vector3 FacingLocal = new(0, 1, 0);

    /// <summary>A figure's pieces as one node, in the root-local frame.</summary>
    /// <param name="name">The node's name.</param>
    /// <param name="pieces">The pieces (<see cref="CrewFigureRules.Person"/> or <see cref="CrewFigureRules.Flag"/>).</param>
    public static Node3D Build(string name, IReadOnlyList<FigurePiece> pieces)
    {
        var root = new Node3D { Name = name };
        // The body frame's axes in the root-local frame: X stays X, Y (up) is -Z, Z (facing) is +Y.
        var toLocal = new Basis(new Vector3(1, 0, 0), new Vector3(0, 0, -1), new Vector3(0, 1, 0));
        foreach (var piece in pieces)
        {
            var mesh = new MeshInstance3D
            {
                Name = piece.Name,
                Mesh = MeshFor(piece.Shape),
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color((float)piece.Colour.R, (float)piece.Colour.G, (float)piece.Colour.B),
                    Roughness = 0.8f,
                },
                Transform = new Transform3D(
                    toLocal * Basis.FromScale(new Vector3((float)piece.SX, (float)piece.SY, (float)piece.SZ)),
                    toLocal * new Vector3((float)piece.X, (float)piece.Y, (float)piece.Z)),
            };
            root.AddChild(mesh);
        }
        return root;
    }

    private static Mesh MeshFor(FigureShape shape) => shape switch
    {
        FigureShape.Capsule => new CapsuleMesh { Radius = 0.5f, Height = 2f },
        FigureShape.Sphere => new SphereMesh { Radius = 0.5f, Height = 1f },
        FigureShape.Cylinder => new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 2f },
        _ => new BoxMesh { Size = new Vector3(1, 1, 1) },
    };

    /// <summary>The figure of a person for a role.</summary>
    public static Node3D BuildPerson(string? role) => Build("CrewFigure", CrewFigureRules.Person(CrewFigureRules.RoleColour(role)));

    /// <summary>Metadata key on a flag figure holding the url it draws now (so a repaint only happens when the flag changed).</summary>
    public const string FlagUrlMeta = "flag_url";

    /// <summary>The cloth's width and height, m: the flag image is 2 : 1.</summary>
    private const float ClothWidth = 0.9f, ClothHeight = 0.45f;

    /// <summary>
    /// The figure of a planted flag (plan 350): the shared pole, and a cloth panel per side that draws the flag image (read from the install at run time, never copied), so it
    /// reads the right way round from either side. <paramref name="url"/> null draws the default flag; <paramref name="label"/> is the plaque text or the flag's name, shown by a
    /// small sign that <see cref="FlagNodes"/> turns on near the camera.
    /// </summary>
    public static Node3D BuildFlag(string? url = null, string? label = null)
    {
        var pieces = new List<FigurePiece>();
        foreach (var piece in CrewFigureRules.Flag())
        {
            if (piece.Name is not ("Cloth" or "Stripe"))
                pieces.Add(piece);
        }
        var root = Build("FlagFigure", pieces);
        var toLocal = new Basis(new Vector3(1, 0, 0), new Vector3(0, 0, -1), new Vector3(0, 1, 0));
        var centre = new Vector3(0.45f, 2.0f, 0f);
        var quad = new QuadMesh { Size = new Vector2(ClothWidth, ClothHeight) };
        var back = new Basis(Vector3.Up, Mathf.Pi);
        root.AddChild(new MeshInstance3D { Name = "ClothFront", Mesh = quad, Transform = new Transform3D(toLocal, toLocal * (centre + new Vector3(0, 0, 0.012f))) });
        root.AddChild(new MeshInstance3D { Name = "ClothBack", Mesh = quad, Transform = new Transform3D(toLocal * back, toLocal * (centre - new Vector3(0, 0, 0.012f))) });
        var sign = new Label3D
        {
            Name = "Plaque",
            Text = label ?? "",
            PixelSize = 0.0022f,
            FontSize = 48,
            OutlineSize = 10,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Position = toLocal * new Vector3(0.45f, 1.55f, 0f),
            Visible = false,
        };
        root.AddChild(sign);
        SetFlag(root, url);
        return root;
    }

    /// <summary>Paints <paramref name="url"/> on a flag figure's cloth (does nothing when it already shows that flag).</summary>
    public static void SetFlag(Node3D figure, string? url)
    {
        var key = FlagLibrary.UrlOrDefault(url);
        if (figure.HasMeta(FlagUrlMeta) && figure.GetMeta(FlagUrlMeta).AsString() == key)
            return;
        figure.SetMeta(FlagUrlMeta, key);
        var texture = FlagLibrary.PreviewTexture(key);
        foreach (var name in new[] { "ClothFront", "ClothBack" })
        {
            if (figure.GetNodeOrNull<MeshInstance3D>(name) is not { } cloth)
                continue;
            var material = new StandardMaterial3D
            {
                AlbedoTexture = texture,
                AlbedoColor = texture is null ? new Color(0.15f, 0.35f, 0.75f) : Colors.White,
                Roughness = 1f,
                CullMode = BaseMaterial3D.CullModeEnum.Back,
                Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
                AlphaScissorThreshold = 0.5f,
            };
            if (texture is not null)
            {
                // A little of the picture glows, so the side of the cloth the sun does not reach is not black.
                material.EmissionEnabled = true;
                material.EmissionTexture = texture;
                material.EmissionEnergyMultiplier = 0.4f;
            }
            cloth.MaterialOverride = material;
        }
    }
}
