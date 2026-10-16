// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>mirror-parity</c> scenario (plan 278): fixed views of things whose handedness a flight can get wrong without any number noticing, each held against an
/// independent picture of how it must look. The harness passed every earlier plan while a craft turned against its steering wheel, the wings hung edge-on and the
/// flag hung upside down, because each check compared the head with itself. Views (run with the Aeris 4A on the runway, <c>-site runway</c>):
/// <list type="bullet">
/// <item><c>flag</c>: the flag in the assembly building's room, from its front. Oracle: the texture's own pixels sampled the way the authored coordinates say (v = 0 is the
/// first stored row), rasterised over the flag's triangles through the camera, against the screenshot; the straight reading must beat the three flipped readings.</item>
/// <item><c>aeris-top</c>: the craft from above, nose up the screen. Oracle: the craft file's own part poses composed by hand in the authored space (position plus
/// rotation times the model's root rotation and scale), relabelled right-handed once, carried to the root's frame; every part's model vertices against the drawn nodes.</item>
/// <item><c>lights</c>: the runway light nearest the craft, and <c>pad</c>: the middle of the launch pad from above. Oracle: the pole's axis against the radial up (the facility chain keeps
/// up up); the textures of both are the ones the flag check covers (the same import path).</item>
/// <item><c>quad</c>: the texture oracle's own control, a known quad with a known picture; the same reading must pass on it, or the flag's result means nothing.</item>
/// <item><c>cull</c>: the renderer's rule for a negative determinant, measured (plan 278 hypothesis H1): the same triangle drawn under an identity and under a mirrored parent.</item>
/// </list>
/// With <c>-parity-ref &lt;dir&gt;</c> each view's screenshot is also compared with <c>&lt;view&gt;.png</c> in that folder (the other head's picture of the same pose), as
/// downsampled luminance correlation straight, mirrored left to right and flipped top to bottom; the straight reading must win clearly. Without a reference file the
/// view reports <c>reference: none</c>, which is not a pass of the comparison.
/// </summary>
public sealed class MirrorParityCheck
{
    public const string Scenario = "mirror-parity";

    /// <summary>How long the scenario runs, in scenario seconds (the views are taken one after the other, 6 frames each).</summary>
    public const double ScenarioSeconds = 14.0;

    /// <summary>The straight reading must beat the others by at least this correlation margin.</summary>
    public const double Margin = 0.1;

    /// <summary>Largest allowed distance between a drawn vertex and the hand-composed one, metres.</summary>
    public const double PoseToleranceMetres = 1e-3;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private static readonly string[] DefaultViews = { "cull", "quad", "flag", "aeris-top", "lights", "pad" };

    private readonly DemoFreePlaySession _session;
    private readonly VesselNodes _vessel;
    private readonly OrbitCamera _camera;
    private readonly Func<SpaceCentreNodes?> _site;
    private readonly Func<Vector3> _up;
    private readonly Node _host;
    private readonly string _installRoot;
    private readonly string? _referenceDir;
    private readonly Action<string> _saveShot;
    private readonly Action _finish;
    private readonly string _outDir;
    private readonly Action<string> _log;
    private readonly List<string> _views;
    private readonly Dictionary<string, object?> _results = new();
    private int _viewIndex;
    private int _frame;
    private Node3D? _interior;
    private MeshInstance3D? _flagMesh;
    private MeshInstance3D? _lightMesh;
    private Vector3 _cullPlain, _cullMirrored;

    /// <summary>The flag's texture coordinates exactly as the install's data holds them (the oracle samples with these, not with the ones the import built).</summary>
    private Vector2[]? _flagAuthoredUv;

    /// <summary>True when an oracle or a reference comparison failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public MirrorParityCheck(DemoFreePlaySession session, VesselNodes vessel, OrbitCamera camera, Func<SpaceCentreNodes?> site, Func<Vector3> up, Node host,
        string installRoot, string? referenceDir, string? viewList, Action<string> saveShot, Action finish, string outDir, Action<string> log)
    {
        _session = session;
        _vessel = vessel;
        _camera = camera;
        _site = site;
        _up = up;
        _host = host;
        _installRoot = installRoot;
        _referenceDir = referenceDir;
        _saveShot = saveShot;
        _finish = finish;
        _outDir = outDir;
        _log = log;
        _views = string.IsNullOrEmpty(viewList) ? DefaultViews.ToList() : viewList.Split(',').Select(v => v.Trim()).ToList();
    }

    /// <summary>The controls of this frame: none (the craft idles on the runway).</summary>
    public void DriveBeforeStep(double t)
    {
    }

    public void Sample(RenderFrameSnapshot frame, double t)
    {
        _frame++;
        if (_viewIndex >= _views.Count)
        {
            _finish();
            return;
        }
        var view = _views[_viewIndex];
        if (_frame == 1)
            Setup(view);
        else if (_frame == 6)
            Capture(view);
    }

    /// <summary>The scenario's JSON object.</summary>
    public object Report() => new { views = _views, referenceDirectory = _referenceDir, results = _results, pass = !Failed };

    // ---- the views -----------------------------------------------------------------------------------------------

    private void Setup(string view)
    {
        bool ok;
        switch (view)
        {
            case "cull": ok = SetupCull(); break;
            case "quad": ok = SetupQuad(); break;
            case "flag": ok = SetupFlag(); break;
            case "aeris-top": ok = SetupAerisTop(); break;
            case "lights": ok = SetupLights(); break;
            case "pad": ok = SetupPad(); break;
            case "runway-09": ok = SetupRunwayMarking(); break;
            default:
                _log($"[Periapsis.Godot] mirror-parity: unknown view '{view}'");
                ok = false;
                break;
        }
        if (!ok)
        {
            Failed = true;
            _results[view] = new { error = "view could not be set up" };
            _viewIndex++;
            _frame = 0;
        }
    }

    private void Capture(string view)
    {
        var path = System.IO.Path.Combine(_outDir, $"mirror-{view}.png");
        _saveShot(path);
        object? oracle = view switch
        {
            "cull" => MeasureCull(path),
            "flag" or "quad" => MeasureTextured(path),
            "aeris-top" => MeasureAerisPose(),
            "lights" => MeasureLightPole(),
            "pad" => new { note = "no oracle of its own: the pad's pieces take the textures the flag check covers; compared with the other head's picture when a reference is given" },
            _ => null,
        };
        var reference = CompareWithReference(view, path);
        _results[view] = new { shot = path, oracle, reference };
        _camera.ClearFreeView();
        _viewIndex++;
        _frame = 0;
    }

    // ---- cull: hypothesis H1, measured ---------------------------------------------------------------------------

    /// <summary>
    /// One front-facing triangle drawn twice with back-face culling, once under an identity parent and once under a parent with a negative X scale (the node chain of a
    /// mirrored object). The mirrored copy is the mirror image of the first, so it faces the same camera on the mirror plane exactly when the renderer flips the cull mode for
    /// a negative determinant, as the Unity head's renderer does.
    /// </summary>
    private bool SetupCull()
    {
        var origin = new Vector3(0, 40000, 0);
        var mesh = new ArrayMesh();
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        // Clockwise seen from +Z (the camera looks along -Z): (0,0), (0,1), (1,0) with x right and y up.
        arrays[(int)Mesh.ArrayType.Vertex] = new[] { new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 0, 0) };
        arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2 };
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1, 0, 0),
            CullMode = BaseMaterial3D.CullModeEnum.Back,
        });
        var holder = new Node3D { Name = "CullTest", Position = origin };
        var plain = new Node3D { Name = "Plain", Position = new Vector3(2, 0, 0) };
        plain.AddChild(new MeshInstance3D { Mesh = mesh });
        var mirrored = new Node3D { Name = "Mirrored", Position = new Vector3(-2, 0, 0), Scale = new Vector3(-1, 1, 1) };
        mirrored.AddChild(new MeshInstance3D { Mesh = mesh });
        holder.AddChild(plain);
        holder.AddChild(mirrored);
        _host.AddChild(holder);
        _cullPlain = origin + new Vector3(2.3f, 0.3f, 0);
        _cullMirrored = origin + new Vector3(-2.3f, 0.3f, 0);
        _camera.SetFreeView(origin + new Vector3(0, 0.5f, 8f), origin + new Vector3(0, 0.5f, 0), Vector3.Up);
        return true;
    }

    private bool SetupQuad()
    {
        var origin = new Vector3(0, 40000, 0);
        var texture = Image.CreateEmpty(64, 32, false, Image.Format.Rgba8);
        // Blocks of pseudo-random grey: asymmetric in both axes and rich in the high frequencies the oracle keeps.
        for (var y = 0; y < 32; y++)
        {
            for (var x = 0; x < 64; x++)
            {
                var hash = (uint)((x / 4) * 73856093 ^ (y / 4) * 19349663) * 2654435761u;
                var grey = (hash >> 16 & 0xFF) / 255f;
                texture.SetPixel(x, y, new Color(grey, grey, grey, 1));
            }
        }
        var mesh = new ArrayMesh();
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new[] { new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector3(2, 1, 0), new Vector3(2, 0, 0) };
        arrays[(int)Mesh.ArrayType.TexUV] = new[] { new Vector2(0, 1), new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1) };
        arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoTexture = ImageTexture.CreateFromImage(texture),
            CullMode = BaseMaterial3D.CullModeEnum.Back,
        });
        _flagMesh = new MeshInstance3D { Mesh = mesh, Name = "QuadTest", Position = origin };
        _host.AddChild(_flagMesh);
        _camera.SetFreeView(origin + new Vector3(1, 0.5f, 3f), origin + new Vector3(1, 0.5f, 0), Vector3.Up);
        return true;
    }

    private object MeasureCull(string path)
    {
        var image = Image.LoadFromFile(path);
        bool Red(Vector3 world)
        {
            var p = _camera.UnprojectPosition(world);
            var c = image.GetPixel((int)p.X, (int)p.Y);
            return c.R > 0.8f && c.G < 0.2f && c.B < 0.2f;
        }
        var plainShown = Red(_cullPlain);
        var mirroredShown = Red(_cullMirrored);
        var flips = plainShown && mirroredShown;
        Failed |= !flips;
        _log($"[Periapsis.Godot] cull test: plain shown {plainShown}, mirrored copy shown {mirroredShown}");
        return new { plainShown, mirroredShown, rendererFlipsCullForNegativeDeterminant = flips, pass = flips };
    }

    // ---- flag: the texture's own pixels ----------------------------------------------------------------------------

    private bool SetupFlag()
    {
        _interior ??= BuildInterior();
        if (_interior is null)
            return false;
        var flag = FindNode(_interior, "Flag");
        _flagMesh = flag?.GetChildren().OfType<MeshInstance3D>().FirstOrDefault();
        if (_flagMesh is null)
        {
            _log("[Periapsis.Godot] mirror-parity: no flag in the room");
            return false;
        }
        var faces = _flagMesh.Mesh.GetFaces();
        var toWorld = _flagMesh.GlobalTransform;
        var centre = Vector3.Zero;
        foreach (var f in faces)
            centre += toWorld * f;
        centre /= faces.Length;
        // A front face is clockwise seen by the viewer, so the right-handed cross of every front triangle points away from the viewer; the sum is the sheet's normal.
        var normal = Vector3.Zero;
        for (var t = 0; t + 2 < faces.Length; t += 3)
        {
            var a = toWorld * faces[t];
            normal += (toWorld * faces[t + 1] - a).Cross(toWorld * faces[t + 2] - a);
        }
        var viewerSide = -normal.Normalized();
        var extent = faces.Select(f => (toWorld * f - centre).Length()).Max();
        var position = centre + viewerSide * extent * 3.5f;
        _camera.SetFreeView(position, centre, Vector3.Up);
        if (_interior.GetNodeOrNull<OmniLight3D>("ParityLight") is { } light)
            light.GlobalPosition = centre + viewerSide * extent * 2.0f;
        return true;
    }

    private object MeasureTextured(string path)
    {
        var mesh = _flagMesh!;
        var shot = Image.LoadFromFile(path);
        var texture = (mesh.Mesh.SurfaceGetMaterial(0) as StandardMaterial3D)?.AlbedoTexture?.GetImage();
        if (texture is null)
        {
            Failed = true;
            return new { error = "the flag has no texture", pass = false };
        }
        texture = (Image)texture.Duplicate();
        if (texture.IsCompressed())
            texture.Decompress();
        texture.Convert(Image.Format.Rgba8);
        var arrays = mesh.Mesh.SurfaceGetArrays(0);
        var vertices = (Vector3[])arrays[(int)Mesh.ArrayType.Vertex];
        // The coordinates come from the data when the picture has an authored source (the flag), not from the mesh the import built: an import that flips v would otherwise
        // agree with itself.
        var uvs = (_flagAuthoredUv is { } authoredUv && authoredUv.Length == vertices.Length)
            ? authoredUv
            : (Vector2[])arrays[(int)Mesh.ArrayType.TexUV];
        var indices = (int[])arrays[(int)Mesh.ArrayType.Index];
        var screen = vertices.Select(v => _camera.UnprojectPosition(mesh.GlobalTransform * v)).ToArray();
        // Four readings of the texture over the pixels the flag covers: as the authored coordinates say (v = 0 is the first stored row), with v flipped, u flipped, both flipped.
        // Lighting (a lamp near the cloth, its folds) is smooth and nearly symmetric, so each picture is high-passed (minus its local mean over the covered pixels) before the
        // correlation; what is left is the printing.
        var minPx = new Vector2(screen.Min(p => p.X), screen.Min(p => p.Y));
        var maxPx = new Vector2(screen.Max(p => p.X), screen.Max(p => p.Y));
        var x0 = Math.Max(0, (int)Math.Floor(minPx.X));
        var y0 = Math.Max(0, (int)Math.Floor(minPx.Y));
        var w = Math.Min(shot.GetWidth() - 1, (int)Math.Ceiling(maxPx.X)) - x0 + 1;
        var h = Math.Min(shot.GetHeight() - 1, (int)Math.Ceiling(maxPx.Y)) - y0 + 1;
        var mask = new bool[w * h];
        var actualPixels = new float[w * h];
        var readings = new float[4][];
        for (var k = 0; k < 4; k++)
            readings[k] = new float[w * h];
        for (var t = 0; t + 2 < indices.Length; t += 3)
        {
            int i0 = indices[t], i1 = indices[t + 1], i2 = indices[t + 2];
            Vector2 a = screen[i0], b = screen[i1], c = screen[i2];
            var area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
            // Only the triangles the renderer draws: with back-face culling a front face is clockwise on the screen, which in pixel coordinates (y down) is a positive area.
            // A cloth like this one holds a second sheet for its back with mirrored coordinates; the renderer culls it and so must the oracle.
            if (area < 1e-6)
                continue;
            var minX = Math.Max(x0, (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X))));
            var maxX = Math.Min(x0 + w - 1, (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))));
            var minY = Math.Max(y0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))));
            var maxY = Math.Min(y0 + h - 1, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
            for (var y = minY; y <= maxY; y++)
            {
                for (var x = minX; x <= maxX; x++)
                {
                    var px = x + 0.5;
                    var py = y + 0.5;
                    var w0 = ((b.X - px) * (c.Y - py) - (c.X - px) * (b.Y - py)) / area;
                    var w1 = ((c.X - px) * (a.Y - py) - (a.X - px) * (c.Y - py)) / area;
                    var w2 = 1.0 - w0 - w1;
                    if (w0 < 0 || w1 < 0 || w2 < 0)
                        continue;
                    var uv = uvs[i0] * w0 + uvs[i1] * w1 + uvs[i2] * w2;
                    var at = (y - y0) * w + (x - x0);
                    mask[at] = true;
                    actualPixels[at] = Luminance(shot.GetPixel(x, y));
                    readings[0][at] = Sample(texture, uv.X, uv.Y);
                    readings[1][at] = Sample(texture, uv.X, 1.0 - uv.Y);
                    readings[2][at] = Sample(texture, 1.0 - uv.X, uv.Y);
                    readings[3][at] = Sample(texture, 1.0 - uv.X, 1.0 - uv.Y);
                }
            }
        }
        var covered = mask.Count(m => m);
        // The four readings and the picture, side by side for the eye (the report's evidence).
        var names = new[] { "straight", "v-flipped", "u-flipped", "both-flipped" };
        for (var k = 0; k < 4; k++)
        {
            var dump = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
            for (var at = 0; at < w * h; at++)
            {
                var value = mask[at] ? readings[k][at] : 0f;
                dump.SetPixel(at % w, at / w, new Color(value, value, value, 1));
            }
            dump.SavePng(System.IO.Path.Combine(_outDir, $"flag-expected-{names[k]}.png"));
        }
        const int radius = 10;
        var actualHigh = HighPass(actualPixels, mask, w, h, radius);
        var r = new double[4];
        for (var k = 0; k < 4; k++)
        {
            var high = HighPass(readings[k], mask, w, h, radius);
            var acc = new Accumulator();
            for (var at = 0; at < mask.Length; at++)
            {
                if (mask[at])
                    acc.Add(high[at], actualHigh[at]);
            }
            r[k] = acc.Correlation();
        }
        var best = Math.Max(r[1], Math.Max(r[2], r[3]));
        var pass = covered > 2000 && r[0] > 0.5 && r[0] - best >= Margin;
        Failed |= !pass;
        _log($"[Periapsis.Godot] texture oracle: {covered} pixels, straight {r[0]:F3}, v flipped {r[1]:F3}, u flipped {r[2]:F3}, both {r[3]:F3}");
        return new
        {
            pixels = covered,
            straight = Math.Round(r[0], 4),
            vFlipped = Math.Round(r[1], 4),
            uFlipped = Math.Round(r[2], 4),
            bothFlipped = Math.Round(r[3], 4),
            margin = Margin,
            pass,
        };
    }

    /// <summary>A picture minus its mean over the covered pixels in a (2 r + 1) square: the printing without the lighting.</summary>
    private static float[] HighPass(float[] values, bool[] mask, int w, int h, int r)
    {
        // Integral images of the masked values and of the mask, one row and one column larger.
        var sum = new double[(w + 1) * (h + 1)];
        var count = new double[(w + 1) * (h + 1)];
        for (var y = 0; y < h; y++)
        {
            double rowSum = 0, rowCount = 0;
            for (var x = 0; x < w; x++)
            {
                var at = y * w + x;
                if (mask[at])
                {
                    rowSum += values[at];
                    rowCount++;
                }
                sum[(y + 1) * (w + 1) + x + 1] = sum[y * (w + 1) + x + 1] + rowSum;
                count[(y + 1) * (w + 1) + x + 1] = count[y * (w + 1) + x + 1] + rowCount;
            }
        }
        var result = new float[w * h];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var at = y * w + x;
                if (!mask[at])
                    continue;
                int xa = Math.Max(0, x - r), xb = Math.Min(w, x + r + 1), ya = Math.Max(0, y - r), yb = Math.Min(h, y + r + 1);
                var s = sum[yb * (w + 1) + xb] - sum[ya * (w + 1) + xb] - sum[yb * (w + 1) + xa] + sum[ya * (w + 1) + xa];
                var n = count[yb * (w + 1) + xb] - count[ya * (w + 1) + xb] - count[yb * (w + 1) + xa] + count[ya * (w + 1) + xa];
                result[at] = n > 0 ? values[at] - (float)(s / n) : 0f;
            }
        }
        return result;
    }

    private static float Luminance(Color c) => 0.299f * c.R + 0.587f * c.G + 0.114f * c.B;

    /// <summary>Bilinear luminance of a texture at (u, v), v = 0 on the first stored row, clamped at the edges.</summary>
    private static float Sample(Image texture, double u, double v)
    {
        var w = texture.GetWidth();
        var h = texture.GetHeight();
        var x = (float)Math.Clamp(u * w - 0.5, 0.0, w - 1.0);
        var y = (float)Math.Clamp(v * h - 0.5, 0.0, h - 1.0);
        int x0 = (int)x, y0 = (int)y;
        int x1 = Math.Min(w - 1, x0 + 1), y1 = Math.Min(h - 1, y0 + 1);
        float fx = x - x0, fy = y - y0;
        var top = Luminance(texture.GetPixel(x0, y0)) * (1 - fx) + Luminance(texture.GetPixel(x1, y0)) * fx;
        var bottom = Luminance(texture.GetPixel(x0, y1)) * (1 - fx) + Luminance(texture.GetPixel(x1, y1)) * fx;
        return top * (1 - fy) + bottom * fy;
    }

    private sealed class Accumulator
    {
        private double _n, _sx, _sy, _sxx, _syy, _sxy;

        public void Add(double x, double y)
        {
            _n++;
            _sx += x;
            _sy += y;
            _sxx += x * x;
            _syy += y * y;
            _sxy += x * y;
        }

        public double Correlation()
        {
            if (_n < 2)
                return 0;
            var cov = _sxy - _sx * _sy / _n;
            var vx = _sxx - _sx * _sx / _n;
            var vy = _syy - _sy * _sy / _n;
            return vx <= 1e-12 || vy <= 1e-12 ? 0 : cov / Math.Sqrt(vx * vy);
        }
    }

    private Node3D? BuildInterior()
    {
        var data = System.IO.Path.Combine(_installRoot, "KSP_x64_Data");
        var result = EditorInteriorCatalogue.ExtractInterior(data, EditorFacility.VAB, EditorInterior.Tier);
        var plan = EditorInteriorLayout.Plan(result, EditorFacility.VAB);
        if (result.RootNode is not { } root)
            return null;
        _flagAuthoredUv = AuthoredUvOf(root, "Flag");
        // High above the planet, so nothing of the space centre shows. The room is the Unity-numbered world with X negated once, as the editor draws it.
        var holder = new Node3D { Name = "ParityInterior", Position = new Vector3(0, 30000, 0) };
        var room = new Node3D
        {
            Name = "Room",
            Transform = new Transform3D(GodotFrames.SimBasis.Inverse(), new Vector3(-(float)plan.OffsetX, (float)plan.OffsetY, (float)plan.OffsetZ)),
        };
        holder.AddChild(room);
        var rootHolder = new Node3D
        {
            Name = string.IsNullOrEmpty(root.Name) ? "root" : root.Name,
            Transform = GodotFrames.ModelNodeTransform(
                new Vector3(root.Position[0], root.Position[1], root.Position[2]),
                new Quaternion(root.Rotation[0], root.Rotation[1], root.Rotation[2], root.Rotation[3]),
                new Vector3(root.Scale[0], root.Scale[1], root.Scale[2])),
        };
        room.AddChild(rootHolder);
        var textures = new FacilityTextures(data, _log);
        var tree = new FacilityTreeBuild(rootHolder, result, textures, batchedInRootSpace: true);
        _host.AddChild(holder);
        while (!tree.Done)
            tree.Step(Time.GetTicksUsec() + 50_000);
        holder.AddChild(new OmniLight3D { OmniRange = 400f, LightEnergy = 3f, Name = "ParityLight" });
        return holder;
    }

    /// <summary>The first visual mesh's texture coordinates of the object named <paramref name="name"/>, as the file holds them.</summary>
    private static Vector2[]? AuthoredUvOf(Periapsis.Data.Model.ObjectNode node, string name)
    {
        if (node.Name == name)
        {
            foreach (var md in node.Meshes)
            {
                if (md.IsCollision || md.Uv0 is not { Length: >= 2 } uv)
                    continue;
                var list = new Vector2[uv.Length / 2];
                for (var i = 0; i < list.Length; i++)
                    list[i] = new Vector2(uv[i * 2], uv[i * 2 + 1]);
                return list;
            }
        }
        foreach (var child in node.Children)
        {
            if (AuthoredUvOf(child, name) is { } found)
                return found;
        }
        return null;
    }

    private static Node? FindNode(Node root, string name)
    {
        if (root.Name.ToString() == name)
            return root;
        foreach (var child in root.GetChildren())
        {
            if (FindNode(child, name) is { } found)
                return found;
        }
        return null;
    }

    // ---- aeris-top: the craft file's own poses ------------------------------------------------------------------------

    private bool SetupAerisTop()
    {
        var up = _up();
        var root = _vessel.Root;
        // The nose of this craft is the control frame's +Z; in the root frame that direction is carried to the world by the rendered root.
        var noseWorld = (root.GlobalBasis * GodotFrames.Direction(_session.ControlFrame.Rotate(Vec3.UnitZ))).Normalized();
        _camera.SetFreeView(root.GlobalPosition + up * 22.0, root.GlobalPosition, noseWorld);
        return true;
    }

    /// <summary>
    /// Every part's model vertices, composed by hand from the craft file's numbers in the authored (left-handed) space: assembly position minus the centre of mass plus the part
    /// rotation times (the model's root rotation times its scale times the vertex); relabelled right-handed once (X negated), carried from the assembly frame to the body frame
    /// by the 90 degree turn about X, and to the root's Godot frame by the sim to Godot map. Against the same vertex through the drawn nodes (holder, clone, the import map).
    /// </summary>
    private object MeasureAerisPose()
    {
        if (_session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts is not { Count: > 0 } parts)
        {
            Failed = true;
            return new { error = "the craft has no assembly parts", pass = false };
        }
        // The centre of mass the snapshot rebased the parts to, in the assembly frame: the first part's authored position less its snapshot position carried back.
        var frame = _session.CaptureFrame();
        if (frame.Vessels[0].Parts is not { Count: > 0 } snapshotParts)
        {
            Failed = true;
            return new { error = "the snapshot has no parts", pass = false };
        }
        var com = parts[0].LocalPose.Position - CraftAssembly.AssemblyToBodyBasis.Inverse.Rotate(snapshotParts[0].VesselBodyLocalPosition);
        var probe = new[] { new Vec3(0, 0, 0), new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1), new Vec3(0.3, -1.2, 0.7) };
        var worst = 0.0;
        var worstPart = "";
        var checkedParts = 0;
        var wrongSide = 0;
        for (var i = 0; i < parts.Count && i < _vessel.PartNodes.Count; i++)
        {
            var holder = _vessel.PartNodes[i];
            var clone = _vessel.CloneAt(i);
            var model = _vessel.ModelExtractFor(parts[i].PartName);
            var definition = _vessel.PartDefinitionAt(i);
            if (clone is null || model is null || definition is null)
                continue;
            var rootRotation = model.RootRotation is { Length: >= 4 } rr ? new Quat(rr[0], rr[1], rr[2], rr[3]) : Quat.Identity;
            var rootScale = model.RootScale is { Length: >= 3 } rs ? new Vec3(rs[0], rs[1], rs[2]) : new Vec3(1, 1, 1);
            var scale = new Vec3(rootScale.X * definition.ModelScale, rootScale.Y * definition.ModelScale, rootScale.Z * definition.ModelScale);
            var pose = parts[i].LocalPose;
            var offset = pose.Position - com;
            foreach (var v in probe)
            {
                var scaled = new Vec3(v.X * scale.X, v.Y * scale.Y, v.Z * scale.Z);
                var authored = offset + pose.Rotation.Rotate(rootRotation.Rotate(scaled));
                var relabelled = new Vec3(-authored.X, authored.Y, authored.Z);
                var expected = GodotFrames.Position(CraftAssembly.AssemblyToBodyBasis.Rotate(relabelled));
                var actual = holder.Transform * (clone.Transform * GodotFrames.ModelPoint(new Vector3(v.X, v.Y, v.Z)));
                var error = (expected - actual).Length();
                if (error > worst)
                {
                    worst = error;
                    worstPart = parts[i].PartName;
                }
            }
            // A part off the craft's centre line must sit on the side its authored X says: authored +X is the craft's right, which is the camera's right in the view above.
            if (Math.Abs(offset.X) > 0.3)
            {
                var side = (holder.GlobalPosition - _vessel.Root.GlobalPosition).Dot(_camera.GlobalBasis.X);
                if (side * offset.X < 0)
                    wrongSide++;
            }
            checkedParts++;
        }
        var pass = checkedParts > 5 && worst < PoseToleranceMetres && wrongSide == 0;
        Failed |= !pass;
        _log($"[Periapsis.Godot] aeris pose oracle: {checkedParts} parts, worst vertex error {worst:F6} m ({worstPart}), parts on the wrong side of the view {wrongSide}");
        return new { partsChecked = checkedParts, worstVertexErrorMetres = Math.Round(worst, 6), worstPart, partsOnTheWrongSide = wrongSide, toleranceMetres = PoseToleranceMetres, pass };
    }

    // ---- lights and pad ----------------------------------------------------------------------------------------------

    private bool SetupLights()
    {
        // The runway light nearest to the craft, seen from the runway side, level with its head.
        _lightMesh = null;
        var bestDistance = double.PositiveInfinity;
        if (_site() is { } site)
        {
            foreach (var mesh in site.Meshes("Runway"))
            {
                if (mesh.GetParent()?.Name.ToString().StartsWith("ksp_runway_light_large", StringComparison.Ordinal) != true)
                    continue;
                var d = (mesh.GlobalPosition - _vessel.Root.GlobalPosition).Length();
                if (d < bestDistance)
                {
                    bestDistance = d;
                    _lightMesh = mesh;
                }
            }
        }
        if (_lightMesh is null)
        {
            _log("[Periapsis.Godot] mirror-parity: no runway light found");
            return false;
        }
        var up = _up();
        var centre = _lightMesh.GlobalPosition;
        var side = _vessel.Root.GlobalPosition - centre;
        side -= up * side.Dot(up);
        _camera.SetFreeView(centre + side.Normalized() * 9.0 + up * 3.0, centre + up * 2.0, up);
        return true;
    }

    /// <summary>The light's pole is the model's +Y; through the import and the site chain it must stand along the radial up (the chain keeps up up).</summary>
    private object MeasureLightPole()
    {
        var pole = (_lightMesh!.GlobalBasis.Orthonormalized() * GodotFrames.ModelPoint(new Vector3(0, 1, 0))).Normalized();
        var angle = Math.Acos(Math.Clamp(pole.Dot(_up().Normalized()), -1.0, 1.0)) * 180.0 / Math.PI;
        var pass = angle < 2.0;
        Failed |= !pass;
        return new { poleAngleFromUpDegrees = Math.Round(angle, 3), pass };
    }

    /// <summary>The runway's "09" marking as the plan 262 comparison saw it: the camera 45 m behind the craft and 12 m up, looking along the nose.</summary>
    private bool SetupRunwayMarking()
    {
        var up = _up();
        var nose = (_vessel.Root.GlobalBasis * GodotFrames.Direction(_session.ControlFrame.Rotate(Vec3.UnitZ))).Normalized();
        var root = _vessel.Root.GlobalPosition;
        _camera.SetFreeView(root - nose * 45.0 + up * 12.0, root + nose * 30.0, up);
        return true;
    }

    private bool SetupPad()
    {
        MeshInstance3D? grate = null;
        if (_site() is { } site)
        {
            foreach (var mesh in site.Meshes("LaunchPad"))
            {
                if (mesh.GetParent()?.Name.ToString() == "Launch Pad Grate")
                {
                    grate = mesh;
                    break;
                }
            }
        }
        if (grate is null)
        {
            _log("[Periapsis.Godot] mirror-parity: no pad grate found");
            return false;
        }
        var up = _up();
        _camera.SetFreeView(grate.GlobalPosition + up * 40.0, grate.GlobalPosition, Vector3.Up);
        return true;
    }

    // ---- the other head's picture ----------------------------------------------------------------------------------

    /// <summary>Downsampled luminance correlation with <c>&lt;view&gt;.png</c> of the reference folder: straight, mirrored left to right, flipped top to bottom.</summary>
    private object CompareWithReference(string view, string shotPath)
    {
        if (string.IsNullOrEmpty(_referenceDir))
            return "none";
        var referencePath = System.IO.Path.Combine(_referenceDir, view + ".png");
        if (!System.IO.File.Exists(referencePath))
            return new { status = "missing", file = referencePath };
        const int cols = 32, rows = 18;
        var mine = Cells(Image.LoadFromFile(shotPath), cols, rows);
        var theirs = Cells(Image.LoadFromFile(referencePath), cols, rows);
        var straight = Correlate(mine, theirs, cols, rows, false, false);
        var mirrored = Correlate(mine, theirs, cols, rows, true, false);
        var flipped = Correlate(mine, theirs, cols, rows, false, true);
        var pass = straight - Math.Max(mirrored, flipped) >= Margin;
        Failed |= !pass;
        return new { status = "compared", straight = Math.Round(straight, 4), mirroredLeftRight = Math.Round(mirrored, 4), flippedTopBottom = Math.Round(flipped, 4), margin = Margin, pass };
    }

    private static float[] Cells(Image image, int cols, int rows)
    {
        var cells = new float[cols * rows];
        var w = image.GetWidth();
        var h = image.GetHeight();
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
            {
                double sum = 0;
                var n = 0;
                for (var y = r * h / rows; y < (r + 1) * h / rows; y += 3)
                {
                    for (var x = c * w / cols; x < (c + 1) * w / cols; x += 3)
                    {
                        sum += Luminance(image.GetPixel(x, y));
                        n++;
                    }
                }
                cells[r * cols + c] = n == 0 ? 0 : (float)(sum / n);
            }
        }
        return cells;
    }

    private static double Correlate(float[] a, float[] b, int cols, int rows, bool mirrorX, bool flipY)
    {
        var acc = new Accumulator();
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
                acc.Add(a[(flipY ? rows - 1 - r : r) * cols + (mirrorX ? cols - 1 - c : c)], b[r * cols + c]);
        }
        return acc.Correlation();
    }
}
