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
/// the textured sphere, close in the quadtree terrain, and the sphere is hidden while terrain is drawn (plan 296: it was a backing for
/// cracks that came from skirt walls facing into their chunk).
/// </remarks>
public sealed class BodyNodes
{
    /// <summary>Body id of the star in stock content: unlit, emissive, no surface texture.</summary>
    private const int StarId = 1;

    private static readonly Color StarBaseColor = new(1.0f, 0.93f, 0.7f);

    private sealed class BodyEntry
    {
        public Node3D Root = null!;
        public MeshInstance3D Sphere = null!;
        public StandardMaterial3D Material = null!;
        public TerrainNodes? Terrain;
        public ShaderMaterial? TerrainMaterial;
        public ulong UnwantedSinceMs;
    }

    private readonly Node3D _parent;
    private readonly string? _kspDataDirectory;
    private readonly BodyElevationSampler? _sampler;
    private readonly Action<string> _log;
    private readonly Dictionary<int, BodyEntry> _nodes = new();
    private BodyTextureCatalog? _catalog;
    private bool _catalogTried;

    private readonly BiomeCatalogue? _biomes;
    private readonly Dictionary<int, BiomeSurfaceImages?> _biomeImages = new();

    /// <summary>Plan 343: false draws every body's ground without its biomes (the harness's before pictures); it is read when a terrain material is built and applied to the ones that exist.</summary>
    public bool BiomeDressing
    {
        get => _biomeDressing;
        set
        {
            _biomeDressing = value;
            foreach (var entry in _nodes.Values)
                if (entry.TerrainMaterial is { } material)
                    TerrainShader.SetBiomeEnabled(material, value);
        }
    }

    private bool _biomeDressing = true;

    public BodyNodes(Node3D parent, string? installRoot, BodyElevationSampler? sampler, Action<string> log, BiomeCatalogue? biomes = null)
    {
        _parent = parent;
        _sampler = sampler;
        _biomes = biomes;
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

    /// <summary>The camera's forward in Godot world space (plan 345): terrain chunks are requested starting where the camera looks. Null leaves the order to the distance alone.</summary>
    public Vector3? CameraForwardWorld { get; set; }

    /// <summary>How long a body's terrain stays built after the camera left it, milliseconds (plan 345).</summary>
    public const ulong FreeTerrainAfterMs = 8000;

    private float _lodBias = 1.5f;
    private float _detailQuality = 2.0f;

    /// <summary>
    /// Plan 345: the graphics preset's shader levels (<see cref="Periapsis.Data.Settings.GraphicsQualityRules.ShaderLevels"/>), on every terrain material now and on the ones made later.
    /// </summary>
    public void SetQuality(float lodBias, float detailQuality)
    {
        _lodBias = lodBias;
        _detailQuality = detailQuality;
        foreach (var entry in _nodes.Values)
        {
            if (entry.TerrainMaterial is { } material)
                TerrainShader.SetQuality(material, _lodBias, _detailQuality);
            entry.Terrain?.SetWaterLodBias(_lodBias);
        }
    }

    private Color _starTint = Colors.White;

    /// <summary>
    /// Tints the star's disc by the sunlight reaching the camera (plan 283, <see cref="AtmosphereRules.SunlightColour"/>): white above the air, orange near the
    /// horizon. The disc is unlit, so its colour is its albedo.
    /// </summary>
    public void SetStarTint(Periapsis.Sim.Math.Vec3 tint)
    {
        var next = new Color((float)tint.X, (float)tint.Y, (float)tint.Z);
        if (next.IsEqualApprox(_starTint) || !_nodes.TryGetValue(StarId, out var entry))
            return;
        _starTint = next;
        entry.Material.AlbedoColor = StarBaseColor * next;
    }

    /// <summary>The body's surface material (the map view draws its spheres with the same colour map), or null before its first frame.</summary>
    public StandardMaterial3D? MaterialFor(int bodyId) => _nodes.TryGetValue(bodyId, out var entry) ? entry.Material : null;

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

            entry.Root.Position = GodotFrames.Position(body);
            entry.Root.Basis = new Basis(Vector3.Up, body.RotationAngle);
            UpdateTerrain(body, entry, cameraWorld);
        }
    }

    private void UpdateTerrain(RenderBodySnapshot body, BodyEntry entry, Vector3 cameraWorld)
    {
        if (_sampler is null || body.RadiusMetres <= 0 || !_sampler.HasTerrain(body.Id))
            return;

        var radius = (double)body.RadiusMetres;
        var distance = (cameraWorld - entry.Root.GlobalPosition).Length();
        // Plan 347: a body whose ground rises well above its radius (the procedural bodies: up to 8 km on a 13 km body) draws its terrain from that much further
        // out, or the camera is inside the ground before the terrain appears.
        var want = TerrainDisplayRule.WantsTerrain(distance, radius + _sampler.MaximumProceduralElevationMetres(body.Id));
        // Plan 345: terrain of a body the camera has been away from for a while is freed (chunks, build workers, material), not kept hidden: a flight over five bodies and a return
        // to the hub left the nodes and the memory of all five. It is built again, a few seconds' work, if the camera comes back.
        if (!want && entry.Terrain is not null)
        {
            var now = Time.GetTicksMsec();
            if (entry.UnwantedSinceMs == 0)
                entry.UnwantedSinceMs = now;
            if (now - entry.UnwantedSinceMs >= FreeTerrainAfterMs)
            {
                entry.Terrain.FreeAll();
                entry.Terrain = null;
                entry.TerrainMaterial = null;
                entry.UnwantedSinceMs = 0;
                entry.Sphere.Visible = true;
                _log($"[Periapsis.Godot] terrain for body '{body.Name ?? body.Id.ToString()}' (id {body.Id}) freed");
                return;
            }
        }
        else
        {
            entry.UnwantedSinceMs = 0;
        }
        if (want && entry.Terrain is null)
        {
            var id = body.Id;
            var sampler = _sampler;
            Material surface = entry.Material;
            if (entry.Material.AlbedoTexture is { } colourMap)
            {
                // Plan 316: the colour map shaded close up with detail textures (colour-matched, mean-preserving).
                var (detail, means) = DetailTextures(id);
                entry.TerrainMaterial = TerrainShader.CreateMaterial("Terrain " + (body.Name ?? id.ToString()), colourMap, detail, means, id, radius, BiomeImagesFor(id));
                TerrainShader.SetBiomeEnabled(entry.TerrainMaterial, _biomeDressing);
                TerrainShader.SetQuality(entry.TerrainMaterial, _lodBias, _detailQuality);
                surface = entry.TerrainMaterial;
            }
            entry.Terrain = new TerrainNodes(
                entry.Root, radius,
                (lat, lon) => sampler.TryGetRenderElevationMetres(id, lat, lon, out var elevation) ? elevation : 0.0,
                surface,
                withWater: TerrainDisplayRule.OceanBodyIds.Contains(id), bodyId: id);
            entry.Terrain.SetWaterLodBias(_lodBias);
            _log($"[Periapsis.Godot] terrain for body '{body.Name ?? id.ToString()}' (id {id}): max level {TerrainNodes.MaxLevel}, "
                + $"radius {radius:F0} m");
        }

        if (entry.Terrain is null)
            return;
        entry.Terrain.Visible = want;
        if (want)
        {
            Vector3? forward = TerrainCameraOverrideBodyLocal is null && CameraForwardWorld is { } look ? entry.Root.GlobalBasis.Inverse() * look : null;
            entry.Terrain.Update(TerrainCameraOverrideBodyLocal ?? entry.Root.ToLocal(cameraWorld), forward);
        }
        // Once chunks are drawn the sphere stops being the surface. Plan 296: it no longer backs the terrain (the skirt walls now face the way they
        // should, so no crack needs a backing); a brief hole before the first chunks are built is what the Unity head has too.
        var terrainShown = want && entry.Terrain.DrawnChunkCount > 0;
        entry.Sphere.Visible = !terrainShown;
    }

    /// <summary>Plan 343: the baked biome images of a body, made once per run (the terrain is freed and rebuilt as the camera comes and goes), or null for a body with no biome map.</summary>
    private BiomeSurfaceImages? BiomeImagesFor(int bodyId)
    {
        if (_biomes is null)
            return null;
        if (_biomeImages.TryGetValue(bodyId, out var cached))
            return cached;
        BiomeSurfaceImages? images = null;
        if (_biomes.TryGetMap(bodyId, out var map))
        {
            var started = System.Diagnostics.Stopwatch.StartNew();
            images = BiomeSurfaceImages.Bake(map, bodyId, overrides: BiomeSurfaceRules.OverridesFor(bodyId));
            _log($"[Periapsis.Godot] biome images for body {bodyId}: {images.Width}x{images.Height} baked in {started.ElapsedMilliseconds} ms");
        }
        _biomeImages[bodyId] = images;
        return images;
    }

    private BodyEntry Create(RenderBodySnapshot body)
    {
        var radius = body.RadiusMetres > 0 ? body.RadiusMetres : 1000f;
        // Plan 347: a body with procedural terrain has its typical ground above the nominal radius; the far globe is sized to it so it neither sinks into the
        // terrain nor leaves a gap when the terrain takes over.
        if (_sampler?.GetProceduralTerrain(body.Id) is { } procedural && !BodyElevationSampler.BodyMapNames.ContainsKey(body.Id))
            radius += (float)Math.Max(0.0, procedural.MeanMetres());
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
            material.AlbedoColor = StarBaseColor;
        }
        else if (BodyTextureNames.TryGet(body.Id, out var names) && LoadFirst(names.Diffuse) is { } texture)
        {
            material.AlbedoTexture = texture;
            material.AlbedoColor = Colors.White;
            // Plan 349: the colour map is laid out like the elevation map (EquirectMap: u = elevation longitude / 2 pi, lon = atan2(X, Y) on the body-fixed sim axes; v = 0.5 + lat / pi, the first stored row
            // is the south), which the terrain chunks use. The engine's sphere has u = 0 at -Z growing toward +X (so u = 0.25 + geodetic longitude / 2 pi) and v = 0 at the north pole:
            // u' = 0.5 - u and v' = 1 - v put every texel where the chunks and the sampler have it (measured: the harness's globe alignment, plan 349).
            material.Uv1Scale = new Vector3(-1f, -1f, 1f);
            material.Uv1Offset = new Vector3(0.5f, 1f, 0f);
        }
        else
        {
            material.AlbedoColor = new Color(0.55f, 0.6f, 0.62f);
            _log($"[Periapsis.Godot] body '{body.Name ?? body.Id.ToString()}' (id {body.Id}): no colour map; grey fallback");
        }

        var root = new Node3D { Name = body.Name ?? ("body" + body.Id) };
        var node = new MeshInstance3D { Name = "Sphere", Mesh = sphere, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        root.AddChild(node);
        _parent.AddChild(root);
        return new BodyEntry { Root = root, Sphere = node, Material = material };
    }

    /// <summary>The terrain shading material of a body (plan 316), or null before its terrain exists or when it has no colour map.</summary>
    public ShaderMaterial? TerrainMaterialFor(int bodyId) => _nodes.TryGetValue(bodyId, out var entry) ? entry.TerrainMaterial : null;

    private readonly Dictionary<string, (ImageTexture? Texture, double MeanLuminance)> _detailTextures = new();

    /// <summary>The four detail textures of a body (grass, rock, sand, snow) by the shared rule; a missing one is null (logged) and contributes no detail.</summary>
    private (ImageTexture?[] Textures, float[] MeanLuminance) DetailTextures(int bodyId)
    {
        var result = new ImageTexture?[4];
        var means = new float[] { 1f, 1f, 1f, 1f };
        foreach (DetailFamily family in Enum.GetValues(typeof(DetailFamily)))
        {
            foreach (var name in TerrainShadingRules.TextureNames(bodyId, family))
            {
                if (!_detailTextures.TryGetValue(name, out var loaded))
                {
                    loaded = LoadDetail(name);
                    _detailTextures[name] = loaded;
                }
                if (loaded.Texture is not null)
                {
                    result[(int)family] = loaded.Texture;
                    means[(int)family] = (float)loaded.MeanLuminance;
                    break;
                }
            }
            if (result[(int)family] is null)
                _log($"[Periapsis.Godot] terrain detail texture for {family} on body {bodyId} not found; no detail from that family");
        }
        return (result, means);
    }

    /// <summary>
    /// A detail image by texture name: of the catalogue's entries with that name, the biggest in DXT1/DXT5 up to 1024 square, turned into the detail image
    /// (<see cref="BuildDetailImage"/>).
    /// </summary>
    private (ImageTexture? Texture, double MeanLuminance) LoadDetail(string name)
    {
        var catalog = Catalog();
        if (catalog is null)
            return (null, 1.0);
        TextureEntry? best = null;
        foreach (var entry in catalog.FindByName(name))
        {
            if (entry.TextureFormat is not (10 or 12) || entry.Width > 1024)
                continue;
            if (best is null || entry.Width > best.Width)
                best = entry;
        }
        if (best is null)
        {
            _log($"[Periapsis.Godot] terrain detail texture '{name}': no entry with mips in DXT1/DXT5 up to 1024");
            return (null, 1.0);
        }
        var image = CatalogImages.Decode(catalog, best, name, _log);
        if (image is null)
            return (null, 1.0);
        var (detail, mean) = BuildDetailImage(image);
        _log($"[Periapsis.Godot] terrain detail texture '{name}': {best.Width}x{best.Height} read, detail image mean ratio {mean:F4}");
        return (ImageTexture.CreateFromImage(detail), mean);
    }

    /// <summary>
    /// The detail image of a texture (plan 316): per texel, the linear luminance divided by the average of its <see cref="TerrainShadingRules.ReferenceBlockTexels"/> square
    /// block (a high-pass, so blotches larger than the block cancel), limited to <see cref="TerrainShadingRules.MaxDetailRatio"/>, in a one-channel half-float image
    /// with a mip chain (so the far field averages to the same mean). The second result is the mean of that image, which the shader divides by so a patch averages 1.
    /// </summary>
    private static (Image Detail, double Mean) BuildDetailImage(Image source)
    {
        var image = (Image)source.Duplicate();
        if (image.IsCompressed())
            image.Decompress();
        image.Convert(Image.Format.Rgba8);
        image.ClearMipmaps();
        var data = image.GetData();
        var table = new double[256];
        for (var i = 0; i < 256; i++)
        {
            var c = i / 255.0;
            table[i] = c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        int w = image.GetWidth(), h = image.GetHeight();
        const int block = TerrainShadingRules.ReferenceBlockTexels;
        var lum = new double[w * h];
        for (var p = 0; p < lum.Length; p++)
            lum[p] = 0.2126 * table[data[p * 4]] + 0.7152 * table[data[p * 4 + 1]] + 0.0722 * table[data[p * 4 + 2]];
        // The block average is wrapped (the texture tiles), so the ratio is defined for every texel.
        var bytes = new byte[w * h * 2];
        var ratios = new double[w * h];
        for (var by = 0; by < h; by += block)
        {
            for (var bx = 0; bx < w; bx += block)
            {
                double sum = 0.0;
                var n = 0;
                for (var y = by; y < Math.Min(by + block, h); y++)
                    for (var x = bx; x < Math.Min(bx + block, w); x++)
                    {
                        sum += lum[y * w + x];
                        n++;
                    }
                var average = Math.Max(sum / n, 1e-4);
                for (var y = by; y < Math.Min(by + block, h); y++)
                    for (var x = bx; x < Math.Min(bx + block, w); x++)
                        ratios[y * w + x] = Math.Min(lum[y * w + x] / average, TerrainShadingRules.MaxDetailRatio);
            }
        }
        double total = 0.0;
        for (var p = 0; p < ratios.Length; p++)
        {
            var half = (Half)ratios[p];
            total += (double)half;
            BitConverter.TryWriteBytes(new Span<byte>(bytes, p * 2, 2), half);
        }
        var detail = Image.CreateFromData(w, h, false, Image.Format.Rh, bytes);
        detail.GenerateMipmaps();
        return (detail, Math.Max(total / ratios.Length, 1e-4));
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
        var image = CatalogImages.Decode(catalog, entry, name, _log);
        return image is null ? null : ImageTexture.CreateFromImage(image);
    }

    /// <summary>The install's texture catalogue (built on first use), or null when the data folder is missing. Shared with the UI's stage icon atlas (plan 267).</summary>
    public BodyTextureCatalog? SharedCatalog => Catalog();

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
