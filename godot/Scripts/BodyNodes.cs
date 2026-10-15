// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Periapsis.Data.Scene;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// One sphere per celestial body in the snapshot. Position is the camera-local snapshot position mapped through
/// <see cref="GodotFrames.Position(Periapsis.Sim.Math.Float3)"/>. Rotation is the body's spin about its polar axis (sim +Z,
/// which is Godot +Y), so the sphere's own Y axis is the polar axis. Colour maps come from the install's
/// <c>KSP_x64_Data</c> through <see cref="BodyTextureCatalog"/>, using the same names the Unity head uses.
/// </summary>
public sealed class BodyNodes
{
    /// <summary>Body id → diffuse texture names (first one found wins). Copied from the Unity head's table (BodyRenderer).</summary>
    private static readonly Dictionary<int, string[]> BodyDiffuseNames = new()
    {
        { 2, new[] { "moho01" } },
        { 3, new[] { "Eve2_00" } },
        { 4, new[] { "evemoon100" } },
        { 5, new[] { "KerbinScaledSpace300" } },
        { 6, new[] { "NewMunSurfaceMapDiffuse" } },
        { 7, new[] { "NewMunSurfaceMap00" } },
        { 8, new[] { "Duna [Albedo]" } },
        { 9, new[] { "desertplanetmoon00" } },
        { 10, new[] { "dwarfplanet100" } },
        { 11, new[] { "CloudPattern_low" } },
        { 12, new[] { "newoceanmoon00" } },
        { 13, new[] { "gp1icemoon00" } },
        { 14, new[] { "rockyMoon00" } },
        { 15, new[] { "gp1minormoon100" } },
        { 16, new[] { "gp1minormoon200" } },
        { 17, new[] { "snowydwarfplanet00" } },
    };

    /// <summary>Body id of the star in stock content: unlit, emissive, no surface texture.</summary>
    private const int StarId = 1;

    private readonly Node3D _parent;
    private readonly string? _kspDataDirectory;
    private readonly Action<string> _log;
    private readonly Dictionary<int, MeshInstance3D> _nodes = new();
    private BodyTextureCatalog? _catalog;
    private bool _catalogTried;

    public BodyNodes(Node3D parent, string? installRoot, Action<string> log)
    {
        _parent = parent;
        _log = log;
        _kspDataDirectory = installRoot is null ? null : Path.Combine(installRoot, "KSP_x64_Data");
    }

    /// <summary>The node for a body id, or null before its first frame.</summary>
    public MeshInstance3D? NodeFor(int bodyId) => _nodes.TryGetValue(bodyId, out var node) ? node : null;

    /// <summary>Places every body for this frame.</summary>
    public void Update(RenderFrameSnapshot frame)
    {
        foreach (var body in frame.Bodies)
        {
            if (!_nodes.TryGetValue(body.Id, out var node))
            {
                node = Create(body);
                _nodes[body.Id] = node;
            }

            node.Position = GodotFrames.Position(body.CameraLocalPosition);
            node.Basis = new Basis(Vector3.Up, body.RotationAngle);
        }
    }

    private MeshInstance3D Create(RenderBodySnapshot body)
    {
        var radius = body.RadiusMetres > 0 ? body.RadiusMetres : 1000f;
        var sphere = new SphereMesh
        {
            Radius = radius,
            Height = radius * 2f,
            RadialSegments = 128,
            Rings = 64,
        };

        var material = new StandardMaterial3D { Roughness = 0.95f };
        if (body.Id == StarId)
        {
            material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            material.AlbedoColor = new Color(1.0f, 0.93f, 0.7f);
        }
        else if (BodyDiffuseNames.TryGetValue(body.Id, out var names) && LoadFirst(names) is { } texture)
        {
            material.AlbedoTexture = texture;
            material.AlbedoColor = Colors.White;
        }
        else
        {
            material.AlbedoColor = new Color(0.55f, 0.6f, 0.62f);
            _log($"[Periapsis.Godot] body '{body.Name ?? body.Id.ToString()}' (id {body.Id}): no colour map; grey fallback");
        }

        var node = new MeshInstance3D { Name = body.Name ?? ("body" + body.Id), Mesh = sphere, MaterialOverride = material };
        _parent.AddChild(node);
        return node;
    }

    private ImageTexture? LoadFirst(string[] names)
    {
        foreach (var name in names)
        {
            var texture = LoadNamed(name);
            if (texture is not null)
                return texture;
        }
        return null;
    }

    private ImageTexture? LoadNamed(string name)
    {
        var catalog = Catalog();
        if (catalog is null)
            return null;
        var entry = catalog.FindFirst(name);
        if (entry is null)
        {
            _log($"[Periapsis.Godot] body texture '{name}' not in the install catalogue");
            return null;
        }
        // Only formats with a Godot mapping are decoded: 4 = RGBA32, 10 = DXT1, 12 = DXT5, 25 = BC7 (Unity TextureFormat values).
        // Decoding the others in software stalled the boot for minutes, so they are skipped before the decode.
        if (entry.TextureFormat is not (4 or 10 or 12 or 25))
        {
            _log($"[Periapsis.Godot] body texture '{name}' format {entry.TextureFormat} has no Godot mapping; grey fallback");
            return null;
        }
        // BC7 goes to the GPU as block data. ReadDecoded would decode it in managed code (about a minute per texture in a
        // Debug build), and Godot's BPTC format takes the blocks as they are.
        if (entry.TextureFormat == 25)
        {
            var blocks = catalog.ReadPixelBytes(entry);
            if (blocks is null)
            {
                _log($"[Periapsis.Godot] body texture '{name}' has no pixel data; grey fallback");
                return null;
            }
            var bc7 = Image.CreateFromData(entry.Width, entry.Height, entry.MipCount > 1, Image.Format.BptcRgba, blocks);
            return ImageTexture.CreateFromImage(bc7);
        }

        var decoded = catalog.ReadDecoded(entry);
        if (decoded is null)
        {
            _log($"[Periapsis.Godot] body texture '{name}' did not decode");
            return null;
        }

        Image? image = null;
        if (decoded.Format == DecodedFormat.RGBA32)
        {
            image = Image.CreateFromData(decoded.Width, decoded.Height, false, Image.Format.Rgba8, decoded.PixelData);
        }
        else if (entry.TextureFormat == 25) // Unity TextureFormat.BC7 (Godot Bptc_Rgba)
        {
            image = Image.CreateFromData(decoded.Width, decoded.Height, decoded.MipCount > 1, Image.Format.BptcRgba, decoded.PixelData);
        }
        else if (entry.TextureFormat == 10) // Unity TextureFormat.DXT1
        {
            image = Image.CreateFromData(decoded.Width, decoded.Height, decoded.MipCount > 1, Image.Format.Dxt1, decoded.PixelData);
        }
        else if (entry.TextureFormat == 12) // Unity TextureFormat.DXT5
        {
            image = Image.CreateFromData(decoded.Width, decoded.Height, decoded.MipCount > 1, Image.Format.Dxt5, decoded.PixelData);
        }

        if (image is null)
        {
            _log($"[Periapsis.Godot] body texture '{name}' format {entry.TextureFormat} has no Godot mapping; grey fallback");
            return null;
        }
        return ImageTexture.CreateFromImage(image);
    }

    private BodyTextureCatalog? Catalog()
    {
        if (_catalogTried)
            return _catalog;
        _catalogTried = true;
        if (_kspDataDirectory is null || !Directory.Exists(_kspDataDirectory))
        {
            _log("[Periapsis.Godot] KSP_x64_Data not found; all bodies untextured");
            return null;
        }
        _catalog = BodyTextureCatalog.Build(_kspDataDirectory);
        _log($"[Periapsis.Godot] body texture catalogue: {_catalog.Count} textures indexed");
        return _catalog;
    }
}
