// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Periapsis.Data.Geometry;
using Periapsis.Data.Scene;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// One node per celestial body in the snapshot: a spin root holding the body's sphere and, for a body with a height map that the
/// camera is near, its <see cref="TerrainNodes"/> (plan 261). Position is the camera-local snapshot position mapped through
/// <see cref="GodotFrames.Position(Periapsis.Sim.Math.Float3)"/>. Rotation is the body's spin about its polar axis (sim +Z,
/// which is Godot +Y), so the root's own Y axis is the polar axis. Colour maps come from the install's
/// <c>KSP_x64_Data</c> through <see cref="BodyTextureCatalog"/>, using the shared <see cref="BodyTextureNames"/> table.
/// </summary>
/// <remarks>
/// Terrain replaces the sphere by the same distance rule the Unity head uses (<see cref="TerrainDisplayRule"/>): from far out
/// the textured sphere, close in the quadtree terrain. While terrain is drawn the sphere is not hidden but shrunk to sit below
/// all of it, as a backing for the pixel-wide gaps at chunk-level boundaries.
/// </remarks>
public sealed class BodyNodes
{
    /// <summary>Body id of the star in stock content: unlit, emissive, no surface texture.</summary>
    private const int StarId = 1;

    /// <summary>How far below the nominal radius the backing sphere sits while terrain is drawn: under the deepest sea floor.</summary>
    private const double BackingDepthMetres = 5_000.0;

    private sealed class BodyEntry
    {
        public Node3D Root = null!;
        public MeshInstance3D Sphere = null!;
        public StandardMaterial3D Material = null!;
        public TerrainNodes? Terrain;
    }

    private readonly Node3D _parent;
    private readonly string? _kspDataDirectory;
    private readonly BodyElevationSampler? _sampler;
    private readonly Action<string> _log;
    private readonly Dictionary<int, BodyEntry> _nodes = new();
    private BodyTextureCatalog? _catalog;
    private bool _catalogTried;

    public BodyNodes(Node3D parent, string? installRoot, BodyElevationSampler? sampler, Action<string> log)
    {
        _parent = parent;
        _sampler = sampler;
        _log = log;
        _kspDataDirectory = installRoot is null ? null : Path.Combine(installRoot, "KSP_x64_Data");
    }

    /// <summary>The spin root of a body id (its origin is the body centre), or null before its first frame.</summary>
    public Node3D? NodeFor(int bodyId) => _nodes.TryGetValue(bodyId, out var entry) ? entry.Root : null;

    /// <summary>
    /// When set, terrain is built for this camera position (body-local Godot space of whichever body has terrain) instead of the
    /// real camera. The harness uses it to get the finest chunks at a measured point (plan 261). Null in normal play.
    /// </summary>
    public Vector3? TerrainCameraOverrideBodyLocal { get; set; }

    /// <summary>The body's terrain, or null while it has none (not near, no height map).</summary>
    public TerrainNodes? TerrainFor(int bodyId) => _nodes.TryGetValue(bodyId, out var entry) ? entry.Terrain : null;

    /// <summary>Places every body for this frame and updates the terrain of those the camera is near.</summary>
    /// <param name="frame">The captured frame.</param>
    /// <param name="cameraWorld">The camera's position in Godot world space (metres from the scene origin).</param>
    public void Update(RenderFrameSnapshot frame, Vector3 cameraWorld)
    {
        foreach (var body in frame.Bodies)
        {
            if (!_nodes.TryGetValue(body.Id, out var entry))
            {
                entry = Create(body);
                _nodes[body.Id] = entry;
            }

            entry.Root.Position = GodotFrames.Position(body.CameraLocalPosition);
            entry.Root.Basis = new Basis(Vector3.Up, body.RotationAngle);
            UpdateTerrain(body, entry, cameraWorld);
        }
    }

    private void UpdateTerrain(RenderBodySnapshot body, BodyEntry entry, Vector3 cameraWorld)
    {
        if (_sampler is null || body.RadiusMetres <= 0 || !BodyElevationSampler.BodyMapNames.ContainsKey(body.Id))
            return;

        var radius = (double)body.RadiusMetres;
        var distance = (cameraWorld - entry.Root.GlobalPosition).Length();
        var want = TerrainDisplayRule.WantsTerrain(distance, radius);
        if (want && entry.Terrain is null)
        {
            var id = body.Id;
            var sampler = _sampler;
            entry.Terrain = new TerrainNodes(
                entry.Root, radius,
                (lat, lon) => sampler.TryGetRenderElevationMetres(id, lat, lon, out var elevation) ? elevation : 0.0,
                entry.Material,
                withWater: TerrainDisplayRule.OceanBodyIds.Contains(id));
            _log($"[Periapsis.Godot] terrain for body '{body.Name ?? id.ToString()}' (id {id}): max level {TerrainNodes.MaxLevel}, "
                + $"radius {radius:F0} m");
        }

        if (entry.Terrain is null)
            return;
        entry.Terrain.Visible = want;
        if (want)
            entry.Terrain.Update(TerrainCameraOverrideBodyLocal ?? entry.Root.ToLocal(cameraWorld));
        // Once chunks are drawn the sphere stops being the surface. It is shrunk below every height the map has instead of being
        // hidden: the few pixels where two chunk levels meet at a grazing angle then show ground colour, not black space.
        // A brief hole before the first chunks are built is what the Unity head has too.
        var terrainShown = want && entry.Terrain.DrawnChunkCount > 0;
        entry.Sphere.Scale = terrainShown ? Vector3.One * ((radius - BackingDepthMetres) / radius) : Vector3.One;
    }

    private BodyEntry Create(RenderBodySnapshot body)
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
        else if (BodyTextureNames.TryGet(body.Id, out var names) && LoadFirst(names.Diffuse) is { } texture)
        {
            material.AlbedoTexture = texture;
            material.AlbedoColor = Colors.White;
        }
        else
        {
            material.AlbedoColor = new Color(0.55f, 0.6f, 0.62f);
            _log($"[Periapsis.Godot] body '{body.Name ?? body.Id.ToString()}' (id {body.Id}): no colour map; grey fallback");
        }

        var root = new Node3D { Name = body.Name ?? ("body" + body.Id) };
        var node = new MeshInstance3D { Name = "Sphere", Mesh = sphere, MaterialOverride = material };
        root.AddChild(node);
        _parent.AddChild(root);
        return new BodyEntry { Root = root, Sphere = node, Material = material };
    }

    private ImageTexture? LoadFirst(IEnumerable<string> names)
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
