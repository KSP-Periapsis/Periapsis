// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Bundles;
using Periapsis.Data.Config;
using Periapsis.Data.Content;
using Periapsis.Data.Scene;

namespace Periapsis.ModHost.Native.Bodies;

/// <summary>
/// Plan 1650: the visual enhancements mod's layers read natively from its config nodes (after the patch statements) and the textures they name, not by
/// running its DLLs (they draw with the original engine's shaders from the mod's own shader bundle):
/// <list type="bullet">
/// <item><c>EVE_CLOUDS { OBJECT { name, body, altitude, speed, settings { _Color, _MainTex } } }</c>: one <see cref="BodyCloudLayer"/> per object, its
/// 2D layer only (the volumetric particles and the noise texture are not read; the detail texture is, plan 1675).</item>
/// <item><c>EVE_CITY_LIGHTS { OBJECT { body, cityLightsMaterial { _CityOverlayTex } } }</c>: one <see cref="BodyCityLights"/> per body.</item>
/// <item><c>EVE_TEXTURE_CONFIG { OBJECT { name, type, tex.. } }</c>: the cube maps a texture name stands for (<c>TEX_CUBE_6</c>: six faces,
/// <c>TEX_CUBE_2</c>: two halves).</item>
/// </list>
/// Every texture is baked to the body colour map's layout (<see cref="Periapsis.Data.Geometry.EquirectMap"/>, row 0 south) so a head draws it on a
/// sphere with the same UV turn as the globe.
/// </summary>
public sealed class EveOverlays : IBodyOverlaySource
{
    /// <summary>Config node names the mod's files use (data literals).</summary>
    public const string CloudsNode = "EVE_CLOUDS";

    /// <summary>The night-light node.</summary>
    public const string CityLightsNode = "EVE_CITY_LIGHTS";

    /// <summary>The texture-definition node.</summary>
    public const string TextureConfigNode = "EVE_TEXTURE_CONFIG";

    /// <summary>Width of a baked layer image (height is half).</summary>
    public const int BakeWidth = 2048;

    /// <summary>Plan 1675: the cloud detail's fade per metre of view distance when a layer gives none (every layer of the corpus gives this) [H].</summary>
    public const double DefaultDetailDistance = 2e-6;

    /// <summary>
    /// How a cube face direction relates to the colour map's longitude: the direction for longitude <c>lon</c> and latitude <c>lat</c> is
    /// (cos lat cos a, sin lat, cos lat sin a) with a = <see cref="Sign"/> lon + <see cref="QuarterTurns"/> x 90 degrees, Y the pole; faces in the
    /// engine's cube convention (+X, -X, +Y, -Y, +Z, -Z), image rows top first unless <see cref="FlipRows"/>.
    /// </summary>
    public readonly record struct CubeOrientation(int QuarterTurns, int Sign, bool FlipRows);

    /// <summary>
    /// The orientation the night-light mask fits the home body's land best with (<c>EveOverlayTests.City_lights_orientation_is_measured</c>, all 16
    /// candidates scored by the share of lit texels over land).
    /// </summary>
    public static CubeOrientation Orientation { get; set; } = new(3, -1, false);

    public IReadOnlyList<BodyCloudLayer>? Clouds(ConfigDatabase database, ICollection<string> infos, ICollection<string> warnings)
    {
        var textures = new TextureSource(database);
        var result = new List<BodyCloudLayer>();
        foreach (var top in database.TopLevel(CloudsNode))
            foreach (var obj in top.Node.Nodes.Where(n => n.Name == "OBJECT"))
            {
                var body = Value(obj, "body");
                var name = Value(obj, "name") ?? body ?? "?";
                if (body is null)
                {
                    warnings.Add($"[Periapsis] cloud layer '{name}': no body, left out");
                    continue;
                }
                var settings = obj.Nodes.FirstOrDefault(n => n.Name == "settings");
                var spec = settings is null ? null : TextureSpec.Of(settings, "_MainTex");
                if (spec is null)
                {
                    warnings.Add($"[Periapsis] cloud layer '{name}': no _MainTex, left out");
                    continue;
                }
                var image = textures.Bake(spec, forLights: false);
                if (image is null)
                {
                    warnings.Add($"[Periapsis] cloud layer '{name}': texture '{spec.Path}' not found or not read, left out");
                    continue;
                }
                var colour = settings is not null && Value(settings, "_Color") is { } c ? Colour(c) : new[] { 1.0, 1.0, 1.0, 1.0 };
                var speed = Vector(Value(obj, "speed"));
                // Plan 1675: the tiling detail texture over the coarse map (`_DetailTex`, `_DetailScale`; `_DetailDist` in settings or in
                // layer2D/macroCloudMaterial, the corpus's 9 layers all give 2E-06, used when it is missing [H]).
                var detailPath = settings is null ? null : Value(settings, "_DetailTex");
                var detail = detailPath is null ? null : textures.Detail(detailPath);
                if (detailPath is not null && detail is null)
                    warnings.Add($"[Periapsis] cloud layer '{name}': detail texture '{detailPath}' not found or not read, drawn without it");
                var macro = obj.Nodes.FirstOrDefault(n => n.Name == "layer2D")?.Nodes.FirstOrDefault(n => n.Name == "macroCloudMaterial");
                var detailDist = (settings is null ? null : Double(settings, "_DetailDist")) ?? (macro is null ? null : Double(macro, "_DetailDist")) ?? DefaultDetailDistance;
                var detailScale = (settings is null ? null : Double(settings, "_DetailScale")) ?? 0.0;
                result.Add(new BodyCloudLayer(body, name, Double(obj, "altitude") ?? 0.0, colour, speed?[1] ?? 0.0, image,
                    detail, detail is null ? 0.0 : detailScale, detailDist));
            }
        if (result.Count > 0)
            infos.Add($"[Periapsis] visual mod clouds: {result.Count} layers on {result.Select(r => r.BodyName).Distinct().Count()} bodies");
        return result;
    }

    public IReadOnlyList<BodyCityLights>? CityLights(ConfigDatabase database, ICollection<string> infos, ICollection<string> warnings)
    {
        var textures = new TextureSource(database);
        var result = new List<BodyCityLights>();
        foreach (var top in database.TopLevel(CityLightsNode))
            foreach (var obj in top.Node.Nodes.Where(n => n.Name == "OBJECT"))
            {
                var body = Value(obj, "body");
                var material = obj.Nodes.FirstOrDefault(n => n.Name == "cityLightsMaterial");
                var spec = material is null ? null : TextureSpec.Of(material, "_CityOverlayTex");
                if (body is null || spec is null)
                {
                    warnings.Add("[Periapsis] night lights object without body or _CityOverlayTex, left out");
                    continue;
                }
                if (textures.Bake(spec, forLights: true) is { } mask)
                {
                    // Plan 1675: the lit pattern inside the mask (`_CityLightOverlayDetailTex`); the dark day-side detail is not drawn.
                    var detailPath = Value(material!, "_CityLightOverlayDetailTex");
                    var detail = detailPath is null ? null : textures.Detail(detailPath);
                    if (detailPath is not null && detail is null)
                        warnings.Add($"[Periapsis] night lights of '{body}': detail texture '{detailPath}' not found or not read, drawn without it");
                    result.Add(new BodyCityLights(body, mask, detail));
                }
                else
                    warnings.Add($"[Periapsis] night lights of '{body}': texture '{spec.Path}' not found or not read, left out");
            }
        return result;
    }

    /// <summary>A texture key: its path, how it is read (<c>type</c>) and which channel holds the coverage (<c>alphaMask</c>).</summary>
    public sealed record TextureSpec(string Path, string Type, int Channel)
    {
        public static TextureSpec? Of(ConfigNode parent, string key)
        {
            if (Value(parent, key) is { Length: > 0 } plain)
                return new TextureSpec(plain, "2D", 3);
            if (parent.Nodes.FirstOrDefault(n => n.Name == key) is not { } node || Value(node, "value") is not { } path)
                return null;
            var channel = (Value(node, "alphaMask") ?? "ALPHAMAP_A").ToUpperInvariant() switch
            {
                "ALPHAMAP_R" => 0,
                "ALPHAMAP_G" => 1,
                "ALPHAMAP_B" => 2,
                _ => 3,
            };
            return new TextureSpec(path, Value(node, "type") ?? "2D", channel);
        }
    }

    /// <summary>Cube faces (+X, -X, +Y, -Y, +Z, -Z), each RGBA rows top first.</summary>
    public sealed record CubeFaces(int Size, byte[][] Faces);

    /// <summary>
    /// Bakes a cube map to the colour map's layout, <paramref name="width"/> x width/2: RGB white (the pack's cube maps are masks, one per channel), A from <paramref name="channel"/>
    /// (or, with <paramref name="channel"/> -1, the brightest of R, G and B).
    /// </summary>
    public static BodyImage BakeCube(CubeFaces cube, CubeOrientation o, int channel, int width = BakeWidth)
    {
        var height = width / 2;
        var rgba = new byte[width * height * 4];
        Parallel.For(0, height, y =>
        {
            var lat = ((y + 0.5) / height - 0.5) * Math.PI;
            var (cl, sl) = (Math.Cos(lat), Math.Sin(lat));
            for (var x = 0; x < width; x++)
            {
                var lon = (x + 0.5) / width * 2.0 * Math.PI;
                var a = o.Sign * lon + o.QuarterTurns * 0.5 * Math.PI;
                var p = Sample(cube, cl * Math.Cos(a), sl, cl * Math.Sin(a), o.FlipRows);
                var at = (y * width + x) * 4;
                var f = cube.Faces[p.Face];
                rgba[at] = rgba[at + 1] = rgba[at + 2] = 255;
                rgba[at + 3] = channel >= 0 ? f[p.Index + channel] : Math.Max(f[p.Index], Math.Max(f[p.Index + 1], f[p.Index + 2]));
            }
        });
        return new BodyImage(width, height, rgba);
    }

    /// <summary>The face and byte index the direction (x, y, z) samples (nearest texel), in the engine's cube face convention [P].</summary>
    public static (int Face, int Index) Sample(CubeFaces cube, double x, double y, double z, bool flipRows)
    {
        double ax = Math.Abs(x), ay = Math.Abs(y), az = Math.Abs(z), sc, tc, ma;
        int face;
        if (ax >= ay && ax >= az)
        {
            ma = ax;
            face = x > 0 ? 0 : 1;
            sc = x > 0 ? -z : z;
            tc = -y;
        }
        else if (ay >= az)
        {
            ma = ay;
            face = y > 0 ? 2 : 3;
            sc = x;
            tc = y > 0 ? z : -z;
        }
        else
        {
            ma = az;
            face = z > 0 ? 4 : 5;
            sc = z > 0 ? x : -x;
            tc = -y;
        }
        var n = cube.Size;
        var s = Math.Clamp((int)((sc / ma + 1) * 0.5 * n), 0, n - 1);
        var t = Math.Clamp((int)((tc / ma + 1) * 0.5 * n), 0, n - 1);
        if (flipRows)
            t = n - 1 - t;
        return (face, (t * n + s) * 4);
    }

    /// <summary>The six faces of a <c>TEX_CUBE_6</c> texture config (rows top first), or null (tests measure the orientation with it).</summary>
    public static CubeFaces? ReadCube(ConfigDatabase database, string textureName) => new TextureSource(database).Cube(textureName);

    /// <summary>One texture file under GameData (rows bottom first), or null (tests measure the two-half layout with it).</summary>
    public static BodyImage? ReadTexture(ConfigDatabase database, string path) => new TextureSource(database).Texture(path);

    /// <summary>Reads a texture path under GameData (DDS: DXT1/DXT5 or uncompressed; PNG) as RGBA with rows south (bottom) first.</summary>
    private sealed class TextureSource
    {
        private readonly ConfigDatabase _database;
        private readonly Dictionary<string, ConfigNode> _configs = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, BodyImage?> Baked = new(StringComparer.OrdinalIgnoreCase);

        public TextureSource(ConfigDatabase database)
        {
            _database = database;
            foreach (var top in database.TopLevel(TextureConfigNode))
                foreach (var obj in top.Node.Nodes.Where(n => n.Name == "OBJECT"))
                    if (Value(obj, "name") is { } name)
                        _configs[name] = obj;
        }

        public BodyImage? Bake(TextureSpec spec, bool forLights)
        {
            var key = _database.Root + "|" + spec + "|" + forLights;
            lock (Baked)
            {
                if (Baked.TryGetValue(key, out var kept))
                    return kept;
            }
            var image = BakeNow(spec);
            lock (Baked)
                Baked[key] = image;
            return image;
        }

        private BodyImage? BakeNow(TextureSpec spec)
        {
            var cubeType = spec.Type.Contains("Cube", StringComparison.OrdinalIgnoreCase);
            // A plain "CubeMap" (no alpha mask) carries its coverage in the colour [H: the home body's fair-weather map is RGB with no alpha].
            var channel = spec.Type.Equals("CubeMap", StringComparison.OrdinalIgnoreCase) ? -1 : spec.Channel;
            if (cubeType && _configs.TryGetValue(spec.Path, out var config))
            {
                var kind = Value(config, "type") ?? "";
                if (kind.Equals("TEX_CUBE_6", StringComparison.OrdinalIgnoreCase))
                    return Cube(spec.Path) is { } cube ? BakeCube(cube, Orientation, channel) : null;
                if (kind.Equals("TEX_CUBE_2", StringComparison.OrdinalIgnoreCase))
                {
                    // Plan 1653: each half is one hemisphere seen from its pole, the square's border the equator (P north, N south, N's texels the
                    // transpose of P's along the equator: `Two_half_border_match_is_measured`, step 50.3 against 74.0 unrelated) [P]; the radial
                    // map inside a half is taken as the hemi-octahedral one [H].
                    var n = Value(config, "texN") is { } pn ? Load(pn, topFirst: false) : null;
                    var p = Value(config, "texP") is { } pp ? Load(pp, topFirst: false) : null;
                    if (n is null || p is null || n.Width != p.Width || n.Width != n.Height || p.Width != p.Height)
                        return null;
                    return WithCoverage(BakeTwoHalf(n, p), channel);
                }
                return null;
            }
            var flat = Load(spec.Path, topFirst: false);
            return flat is null ? null : Fit(WithCoverage(flat, channel));
        }

        public BodyImage? Texture(string path) => Load(path, topFirst: false);

        /// <summary>Plan 1675: a detail texture as stored (tiling, so neither resampled nor re-laid out), read once per install and path.</summary>
        public BodyImage? Detail(string path)
        {
            var key = _database.Root + "|detail|" + path;
            lock (Baked)
            {
                if (Baked.TryGetValue(key, out var kept))
                    return kept;
            }
            var image = Load(path, topFirst: false);
            lock (Baked)
                Baked[key] = image;
            return image;
        }

        public CubeFaces? Cube(string name)
        {
            if (!_configs.TryGetValue(name, out var config) || !string.Equals(Value(config, "type"), "TEX_CUBE_6", StringComparison.OrdinalIgnoreCase))
                return null;
            var faces = new[] { "texXp", "texXn", "texYp", "texYn", "texZp", "texZn" }.Select(k => Value(config, k) is { } p ? Load(p, topFirst: true) : null).ToArray();
            if (faces.Any(f => f is null) || faces.Select(f => f!.Width).Distinct().Count() != 1 || faces.Any(f => f!.Width != f.Height))
                return null;
            return new CubeFaces(faces[0]!.Width, faces.Select(f => f!.Rgba).ToArray());
        }

        /// <summary>Loads a texture; rows bottom first unless <paramref name="topFirst"/>.</summary>
        private BodyImage? Load(string path, bool topFirst)
        {
            var root = Path.Combine(_database.Root, path.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(root + ".png"))
            {
                if (PngImage.Decode(File.ReadAllBytes(root + ".png")) is not { } png)
                    return null;
                var image = new BodyImage(png.W, png.H, png.Rgba);
                return topFirst ? image : FlipRows(image);
            }
            if (File.Exists(root + ".dds") && Dds(File.ReadAllBytes(root + ".dds")) is { } dds)
                return topFirst ? FlipRows(dds) : dds; // the original's DDS files are stored bottom row first [P]
            return null;
        }
    }

    /// <summary>The base level of a DDS file (DXT1, DXT5, 32-bit RGBA/BGRA), rows as stored; null for anything else.</summary>
    public static BodyImage? Dds(byte[] d)
    {
        if (d.Length < 128 || d[0] != 'D' || d[1] != 'D' || d[2] != 'S' || d[3] != ' ')
            return null;
        var h = BitConverter.ToInt32(d, 12);
        var w = BitConverter.ToInt32(d, 16);
        var four = System.Text.Encoding.ASCII.GetString(d, 84, 4);
        var bits = BitConverter.ToInt32(d, 88);
        var rMask = BitConverter.ToUInt32(d, 92);
        var format = four switch
        {
            "DXT1" => 10,
            "DXT5" => 12,
            _ => bits == 32 ? (rMask == 0x00ff0000u ? 14 : 4) : -1,
        };
        if (format < 0 || w <= 0 || h <= 0)
            return null;
        var data = new byte[d.Length - 128];
        Buffer.BlockCopy(d, 128, data, 0, data.Length);
        return BundleTextures.Pixels(data, w, h, format) is { } rgba ? new BodyImage(w, h, rgba) : null;
    }

    private static BodyImage FlipRows(BodyImage image)
    {
        var o = new byte[image.Rgba.Length];
        var stride = image.Width * 4;
        for (var y = 0; y < image.Height; y++)
            Buffer.BlockCopy(image.Rgba, y * stride, o, (image.Height - 1 - y) * stride, stride);
        return image with { Rgba = o };
    }

    /// <summary>Half the width, in degrees of latitude, of the band where a two-half map's hemispheres are cross-faded.</summary>
    public const double FeatherDegrees = 6.0;

    /// <summary>
    /// Bakes a two-half map (<c>TEX_CUBE_2</c>) to the colour map's layout: <paramref name="north"/> (P) and <paramref name="south"/> (N) are square
    /// hemispheres, pole at the centre, equator on the border, hemi-octahedral inside; the south half is read transposed so the two borders meet.
    /// </summary>
    public static BodyImage BakeTwoHalf(BodyImage south, BodyImage north, int width = BakeWidth)
    {
        var height = width / 2;
        var s = north.Width;
        var rgba = new byte[width * height * 4];
        Parallel.For(0, height, y =>
        {
            var lat = ((y + 0.5) / height - 0.5) * Math.PI;
            var (cl, sl) = (Math.Cos(lat), Math.Sin(lat));
            for (var x = 0; x < width; x++)
            {
                var lon = (x + 0.5) / width * 2.0 * Math.PI;
                double dx = cl * Math.Cos(lon), dy = cl * Math.Sin(lon), h = Math.Abs(sl);
                var d = Math.Abs(dx) + Math.Abs(dy) + h;
                double ox = dx / d, oy = dy / d;
                double u = ox + oy, v = ox - oy;
                var i = Math.Clamp((int)((u + 1) * 0.5 * s), 0, s - 1);
                var j = Math.Clamp((int)((v + 1) * 0.5 * s), 0, s - 1);
                // The halves do not meet texel for texel along the equator (step 32.8 across it against 8.6 between rows, plan 1653), so a band of
                // FeatherDegrees either side cross-fades them [H: hides the step; the true in-half map is open].
                var t = Math.Clamp((lat * 180.0 / Math.PI / FeatherDegrees + 1) * 0.5, 0, 1);
                t = t * t * (3 - 2 * t);
                var at = (y * width + x) * 4;
                var ni = (j * s + i) * 4;
                var si = (i * s + j) * 4;
                for (var c = 0; c < 4; c++)
                    rgba[at + c] = (byte)Math.Round(north.Rgba[ni + c] * t + south.Rgba[si + c] * (1 - t));
            }
        });
        return new BodyImage(width, height, rgba);
    }

    private static BodyImage WithCoverage(BodyImage image, int channel)
    {
        if (channel == 3)
            return image;
        var o = (byte[])image.Rgba.Clone();
        for (var i = 0; i < o.Length; i += 4)
        {
            o[i + 3] = channel >= 0 ? o[i + channel] : Math.Max(o[i], Math.Max(o[i + 1], o[i + 2]));
            o[i] = o[i + 1] = o[i + 2] = 255;
        }
        return image with { Rgba = o };
    }

    /// <summary>Resamples (nearest) to <see cref="BakeWidth"/> x half when larger or not 2:1.</summary>
    private static BodyImage Fit(BodyImage image)
    {
        var w = Math.Min(BakeWidth, image.Width);
        var h = w / 2;
        if (w == image.Width && h == image.Height)
            return image;
        var o = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            var sy = Math.Min(image.Height - 1, (int)((y + 0.5) * image.Height / h));
            for (var x = 0; x < w; x++)
            {
                var sx = Math.Min(image.Width - 1, (int)((x + 0.5) * image.Width / w));
                Buffer.BlockCopy(image.Rgba, (sy * image.Width + sx) * 4, o, (y * w + x) * 4, 4);
            }
        }
        return new BodyImage(w, h, o);
    }

    /// <summary>An <c>r,g,b,a</c> colour, 0 to 255 values (or 0 to 1 when none exceeds 1), as 0 to 1.</summary>
    public static double[] Colour(string text)
    {
        var v = Vector(text) ?? new[] { 1.0, 1.0, 1.0 };
        var scale = v.Any(x => x > 1.0) ? 1.0 / 255.0 : 1.0;
        return new[] { v[0] * scale, v.Length > 1 ? v[1] * scale : 1, v.Length > 2 ? v[2] * scale : 1, v.Length > 3 ? v[3] * scale : 1 };
    }

    private static double[]? Vector(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var parts = text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var v = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]))
                return null;
        return v;
    }

    private static string? Value(ConfigNode node, string key) => node.GetValues(key) is { Count: > 0 } v ? v[0].Trim() : null;

    private static double? Double(ConfigNode node, string key) =>
        Value(node, key) is { } s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
}
