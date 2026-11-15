// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;

namespace Periapsis.GodotHead;

/// <summary>
/// A payload fairing's shell, drawn from the craft's cross-sections (plan 378). The part's model carries only its base ring and a catalogue picture (the node
/// <c>icon</c>, which is never drawn in a hangar or in flight); the shell itself is procedural: a body of revolution about the part's +Y through the <c>XSECTION</c>
/// list (height above the base, radius), split into <c>nArcs</c> equal panels. Both heads' editors and the flight build it the same way from the same
/// <see cref="FairingShell"/>. Deploying (staged or the part window) lets the panels go: each swings outward about the shell's axis at a speed taken from the
/// module's <c>ejectionForce</c> [H] and is gone after a few seconds; the base stays. Panels are presentation only: the sim takes the shell's drag and mass off
/// at the deploy itself.
/// </summary>
public sealed class FairingShellNodes
{
    /// <summary>Seconds a released panel is drawn before it is gone.</summary>
    public const double PanelLifeSeconds = 7.0;

    /// <summary>Ejection speed per newton of the module's <c>ejectionForce</c>, metres per second [H]; clamped to <see cref="MinSpeed"/> to <see cref="MaxSpeed"/>.</summary>
    public const double SpeedPerNewton = 0.02;
    public const double MinSpeed = 1.5;
    public const double MaxSpeed = 8.0;

    /// <summary>How fast a released panel tumbles outward about its tangent, radians per second [H].</summary>
    public const double TumbleRate = 0.45;

    internal const string IconNodeName = "icon";

    private static readonly TextureCache Textures = new(_ => { });

    private readonly Node3D _root;
    private readonly List<Panel> _panels = new();
    private double _released = -1.0;

    /// <summary>The editor's expanded view (plan 1719): how far each panel swings open about its bottom edge, radians [H]. A view only; the launch is not changed.</summary>
    public const double ExpandAngle = 0.9;

    /// <summary>The instance of each shell root, so a holder's shell can be found again (to spread it open).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Node3D, FairingShellNodes> ByRoot = new();

    /// <summary>Height of the panels' bottom edge above each panel's own origin (mid height), in model metres.</summary>
    private double _hingeOffset;

    private sealed class Panel
    {
        public Node3D Node = null!;
        public Vector3 Rest;
        public Vector3 Outward;
        public Vector3 Tangent;
    }

    private FairingShellNodes(Node3D root) => _root = root;

    /// <summary>The shell instance under a part holder, or null when the holder has no shell.</summary>
    public static FairingShellNodes? Of(Node3D holder) =>
        holder.GetNodeOrNull<Node3D>(RootNodeName) is { } root && ByRoot.TryGetValue(root, out var shell) ? shell : null;

    /// <summary>
    /// The editor's expanded view (plan 1719): each panel swings outward about its bottom edge, so the base ring stays where it is. False puts every panel back on the shell.
    /// A released shell is flying and is not posed here.
    /// </summary>
    public void Expand(bool expanded)
    {
        if (_released >= 0.0 || _panels.Count == 0)
            return;
        var hinge = GodotFrames.ModelPoint(new Vector3(0f, (float)_hingeOffset, 0f));
        foreach (var panel in _panels)
        {
            if (!expanded)
            {
                panel.Node.Transform = new Transform3D(Basis.Identity, panel.Rest);
                continue;
            }
            // A positive turn about the tangent carries a panel's top inward, so the spread is negative. The hinge point stays where it is.
            var turn = new Basis(panel.Tangent, (float)-ExpandAngle);
            panel.Node.Transform = new Transform3D(turn, panel.Rest + hinge - turn * hinge);
        }
    }

    /// <summary>The shell's root node (under the part holder).</summary>
    public Node3D Root => _root;

    /// <summary>The panel nodes still part of the drawing (empty once the panels are gone).</summary>
    public IReadOnlyList<Node3D> PanelNodes
    {
        get
        {
            var nodes = new List<Node3D>(_panels.Count);
            foreach (var p in _panels)
                nodes.Add(p.Node);
            return nodes;
        }
    }

    /// <summary>The direction panel <paramref name="index"/> leaves in, a unit vector in the world (the part's outward direction at the panel's middle).</summary>
    public Vector3 PanelOutwardWorld(int index) => (_root.GlobalBasis * _panels[index].Outward).Normalized();

    /// <summary>True from the frame the panels were let go until they are gone.</summary>
    public bool Released => _released >= 0.0;

    /// <summary>Seconds since the panels were let go (negative while the shell is closed).</summary>
    public double ReleasedSeconds => _released;

    /// <summary>Hides the catalogue picture the part's model carries (its <c>icon</c> node): it is not part of the part as built.</summary>
    public static void HideIcon(Node3D clone)
    {
        if (GodotClipTree.Find(clone, IconNodeName) is { } icon)
            icon.Visible = false;
    }

    /// <summary>
    /// Builds the shell under <paramref name="holder"/> (the node the part is posed with) from <paramref name="shell"/>; null when the part has no shell. A shell built already
    /// <paramref name="deployed"/> draws nothing. <paramref name="gameData"/> is the install's <c>GameData</c> folder the config's textures are read from at run time.
    /// </summary>
    public static FairingShellNodes? Build(Node3D holder, PartDefinition definition, FairingShell? shell, bool deployed, string? gameData, string? variantName = null)
    {
        if (shell is null)
            return null;
        var root = new Node3D { Name = RootNodeName };
        var result = new FairingShellNodes(root);
        ByRoot.AddOrUpdate(root, result);
        holder.AddChild(root);
        if (deployed)
            return result;

        var material = MaterialFor(definition, gameData, variantName);
        var top = shell.Profile[shell.Profile.Count - 1].Height;
        var bottom = shell.Profile[0].Height;
        var middle = (top + bottom) * 0.5;
        result._hingeOffset = bottom - middle;
        var sweep = 2.0 * Math.PI / shell.ArcCount;
        for (var p = 0; p < shell.ArcCount; p++)
        {
            var angle0 = p * sweep;
            var mid = angle0 + sweep * 0.5;
            var node = new MeshInstance3D { Name = "Panel" + p, Mesh = BuildPanel(shell, angle0, sweep, middle), MaterialOverride = material };
            // The panel's own origin is on the shell's axis at mid height, so it swings about the axis when it is let go.
            var rest = GodotFrames.ModelPoint(new Vector3(0f, (float)middle, 0f));
            node.Position = rest;
            root.AddChild(node);
            result._panels.Add(new Panel
            {
                Node = node,
                Rest = rest,
                Outward = GodotFrames.ModelPoint(new Vector3((float)Math.Cos(mid), 0f, (float)Math.Sin(mid))).Normalized(),
                Tangent = GodotFrames.ModelPoint(new Vector3((float)-Math.Sin(mid), 0f, (float)Math.Cos(mid))).Normalized(),
            });
        }
        return result;
    }

    /// <summary>
    /// Every frame: the first call with <paramref name="deployed"/> true lets the panels go; later calls fly them. Panels are drawn relative to the part: the vessel they
    /// leave is accelerating away, so they also drift back along the part's axis.
    /// </summary>
    public void Apply(bool deployed, double deltaSeconds, double ejectionForce)
    {
        if (_panels.Count == 0)
            return;
        if (deployed && _released < 0.0)
            _released = 0.0;
        else if (_released >= 0.0)
            _released += deltaSeconds;
        if (_released < 0.0)
            return;
        if (_released > PanelLifeSeconds)
        {
            _root.Visible = false;
            return;
        }
        var speed = Math.Clamp(ejectionForce * SpeedPerNewton, MinSpeed, MaxSpeed);
        var t = (float)_released;
        var drift = GodotFrames.ModelPoint(new Vector3(0f, -1f, 0f)) * (float)(0.5 * 2.0 * _released * _released);
        foreach (var panel in _panels)
        {
            var angle = (float)(TumbleRate * _released);
            var turn = new Basis(panel.Tangent, angle);
            panel.Node.Transform = new Transform3D(turn, panel.Rest + panel.Outward * (float)(speed * _released) + drift);
        }
    }

    /// <summary>
    /// Plan 485: the translucent shape the next section would give while a fairing is being built: one whole turn of surface between two sections, under
    /// <paramref name="holder"/>, in the part's own frame. Replaces an earlier preview; <paramref name="from"/> null removes it.
    /// </summary>
    public static void SetBuildPreview(Node3D holder, FairingSection? from, FairingSection? to)
    {
        if (holder.GetNodeOrNull<Node3D>(PreviewNodeName) is { } old)
        {
            holder.RemoveChild(old);
            old.QueueFree();
        }
        if (from is not { } a || to is not { } b)
            return;
        var preview = new FairingShell(new[] { a, b }, 1);
        var node = new MeshInstance3D
        {
            Name = PreviewNodeName,
            Mesh = BuildPanel(preview, 0.0, 2.0 * Math.PI, 0.0),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.35f, 0.8f, 1.0f, 0.38f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            },
        };
        holder.AddChild(node);
    }

    /// <summary>The shell root's node name under a part holder.</summary>
    public const string RootNodeName = "FairingShell";

    /// <summary>The build preview's node name under a part holder.</summary>
    public const string PreviewNodeName = "FairingBuildPreview";

    private static StandardMaterial3D MaterialFor(PartDefinition definition, string? gameData, string? variantName)
    {
        var material = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.92f, 0.92f, 0.94f),
            Roughness = 0.75f,
            Metallic = 0.1f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        // Plan 485: the chosen variant's panel picture (its EXTRA_INFO), else the module's own.
        if (gameData is not null && (FairingSkin.For(definition, variantName)?.ShellTextureUrl ?? TextureUrl(definition)) is { } url)
        {
            foreach (var extension in new[] { ".dds", ".png", ".mbm", ".tga" })
            {
                var path = Path.Combine(gameData, url.Replace('/', Path.DirectorySeparatorChar) + extension);
                if (!File.Exists(path))
                    continue;
                if (Textures.Load(path) is { } texture)
                {
                    material.AlbedoTexture = texture;
                    material.AlbedoColor = Colors.White;
                }
                break;
            }
        }
        return material;
    }

    private static string? TextureUrl(PartDefinition definition)
    {
        foreach (var module in definition.SourceNode.Nodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = module.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), FairingShell.ModuleName, StringComparison.Ordinal))
                continue;
            var urls = module.GetValues("TextureURL");
            return urls.Count > 0 ? urls[0].Trim() : null;
        }
        return null;
    }

    /// <summary>
    /// One panel's mesh, in the model's own (Unity-authored) numbers mapped through <see cref="GodotFrames.ModelPoint"/>, relative to the shell's axis at
    /// <paramref name="originHeight"/>: the outside surface through the profile (smooth normals from the profile's slope) and a flat disc closing the top.
    /// Double-sided, so the winding does not matter.
    /// </summary>
    public static ArrayMesh BuildPanel(FairingShell shell, double angle0, double sweep, double originHeight)
    {
        // Plan 526: the shell ends in a rounded nose down to the axis (mesh only; the profile the craft stores is unchanged).
        var profile = new List<FairingSection>(shell.Profile);
        if (profile.Count >= 2)
            profile.AddRange(FairingNose.Rings(profile[profile.Count - 2], profile[profile.Count - 1]));
        else if (profile.Count == 1)
            profile.AddRange(FairingNose.Rings(null, profile[0]));
        var segments = Math.Max(4, (int)Math.Ceiling(30.0 / shell.ArcCount));
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<int>();
        var span = Math.Max(1e-6, profile[profile.Count - 1].Height - profile[0].Height);

        // Smooth normal of each section: the average of its two neighbouring segments' outward normals in the (radius, height) plane.
        var ringNormal = new (double R, double H)[profile.Count];
        for (var i = 0; i < profile.Count; i++)
        {
            double nr = 0, nh = 0;
            if (i > 0)
                AddSegmentNormal(profile[i - 1], profile[i], ref nr, ref nh);
            if (i < profile.Count - 1)
                AddSegmentNormal(profile[i], profile[i + 1], ref nr, ref nh);
            var length = Math.Sqrt(nr * nr + nh * nh);
            ringNormal[i] = length < 1e-9 ? (1.0, 0.0) : (nr / length, nh / length);
        }

        for (var i = 0; i < profile.Count; i++)
        {
            for (var s = 0; s <= segments; s++)
            {
                var angle = angle0 + sweep * s / segments;
                var c = Math.Cos(angle);
                var sn = Math.Sin(angle);
                vertices.Add(GodotFrames.ModelPoint(new Vector3((float)(profile[i].Radius * c), (float)(profile[i].Height - originHeight), (float)(profile[i].Radius * sn))));
                normals.Add(GodotFrames.ModelNormal(new Vector3((float)(ringNormal[i].R * c), (float)ringNormal[i].H, (float)(ringNormal[i].R * sn))).Normalized());
                // The shell texture holds the white panel in its left half and a gold one in its right (u 0 to 0.5 and 0.5 to 1); the panel body fills v 0.17 to 1 [H].
                uvs.Add(new Vector2((float)(0.5 * s / segments), (float)(0.17 + 0.83 * (profile[i].Height - profile[0].Height) / span)));
            }
        }
        var row = segments + 1;
        for (var i = 0; i < profile.Count - 1; i++)
        {
            for (var s = 0; s < segments; s++)
            {
                var a = i * row + s;
                var b = a + 1;
                var c = a + row;
                var d = c + 1;
                indices.AddRange(new[] { a, c, b, b, c, d });
            }
        }

        // The top: a disc closing the last section's ring.
        var last = profile[profile.Count - 1];
        if (last.Radius > 1e-4)
        {
            var centre = vertices.Count;
            vertices.Add(GodotFrames.ModelPoint(new Vector3(0f, (float)(last.Height - originHeight), 0f)));
            normals.Add(GodotFrames.ModelNormal(new Vector3(0f, 1f, 0f)).Normalized());
            uvs.Add(new Vector2(0.25f, 0.9f));
            var ringStart = vertices.Count;
            for (var s = 0; s <= segments; s++)
            {
                var angle = angle0 + sweep * s / segments;
                vertices.Add(GodotFrames.ModelPoint(new Vector3((float)(last.Radius * Math.Cos(angle)), (float)(last.Height - originHeight), (float)(last.Radius * Math.Sin(angle)))));
                normals.Add(GodotFrames.ModelNormal(new Vector3(0f, 1f, 0f)).Normalized());
                uvs.Add(new Vector2(0.25f, 0.9f));
            }
            for (var s = 0; s < segments; s++)
                indices.AddRange(new[] { centre, ringStart + s, ringStart + s + 1 });
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static void AddSegmentNormal(FairingSection a, FairingSection b, ref double nr, ref double nh)
    {
        var dh = b.Height - a.Height;
        var dr = b.Radius - a.Radius;
        var length = Math.Sqrt(dh * dh + dr * dr);
        if (length < 1e-9)
            return;
        // Outward in the (radius, height) plane: perpendicular to the profile's direction, on the side away from the axis.
        nr += dh / length;
        nh += -dr / length;
    }
}
