// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 694 harness part of <c>plumes</c> (run with <c>PERIAPSIS_PLUME_FIT=1</c>): every engine part, in every variant and every engine mode that can change its plume
/// (<see cref="VesselNodes.EngineFitModes"/>), is built alone, fired at full throttle at sea level and photographed side-on from one fixed distance and height
/// (<c>fit-&lt;part&gt;[-&lt;variant&gt;][-secondary].png</c>). The numbers come from the drawn geometry in the world, not from the rule that sized the flame: the flame's radius at the exit
/// plane (the tube's own scale) against the widest vertex of the visible meshes in a thin slab behind that plane (the bell's rim as drawn), and where the flame starts against the
/// lowest point of the bell (positive: a gap below the bell; negative: the flame starts inside it).
/// </summary>
internal sealed partial class PlumeCensus
{
    private static bool FitRequested => System.Environment.GetEnvironmentVariable("PERIAPSIS_PLUME_FIT") == "1";

    /// <summary>A flame whose width differs from the bell's rim (times the style's width scale) by more than this fraction is a mismatch; so is a start further than <see cref="FitOffsetTolerance"/> of the radius from the bell's end.</summary>
    private const double FitRatioTolerance = 0.10, FitOffsetTolerance = 0.10;

    private readonly List<object> _fitRows = new();
    private List<(string Part, string? Variant, bool Secondary)>? _fitModes;
    private int _fitIndex, _fitFrame;
    private Node3D? _fitParent;
    private PlumeNodes? _fitPlumes;
    private int _fitMismatches;
    private Image? _fitWithFlame, _fitNoFlame;
    private readonly List<string> _fitLines = new();

    private void StepFit()
    {
        // PERIAPSIS_PLUME_FIT_ONLY=<text>: only the engine parts whose name contains it (a quick run).
        var only = System.Environment.GetEnvironmentVariable("PERIAPSIS_PLUME_FIT_ONLY");
        _fitModes ??= _vessel.EngineFitModes().Where(m => string.IsNullOrEmpty(only) || only.Split(',').Any(o => m.Part.Contains(o, StringComparison.OrdinalIgnoreCase))).ToList();
        if (_camera is null || _fitIndex >= _fitModes.Count)
        {
            _camera?.ClearFreeView();
            _fitParent?.QueueFree();
            if (_fitMismatches > 0)
                _fails.Add($"{_fitMismatches} nozzle(s) whose flame does not start at the bell's rim (see fit)");
            _phase = 14;
            return;
        }
        var (part, variant, secondary) = _fitModes[_fitIndex];
        var label = part + (variant is null ? "" : "-" + variant) + (secondary ? "-secondary" : "");
        var up = (_vessel.RadialUpProvider?.Invoke() ?? Vector3.Up).Normalized();
        if (_fitPlumes is null)
        {
            _fitParent?.QueueFree();
            _fitParent = new Node3D { Name = "FitGallery" };
            (_vessel.Root.GetParent() ?? _vessel.Root).AddChild(_fitParent);
            _fitParent.GlobalPosition = _vessel.Root.GlobalPosition + up * 90f + new Vector3(0f, 0f, 40f);
            _fitPlumes = _vessel.BuildEnginePartPosed(part, _fitParent, out _, variant);
            _fitFrame = 0;
            if (_fitPlumes is null)
            {
                _fitRows.Add(new { label, error = "no plume nodes" });
                _fitIndex++;
                return;
            }
        }
        _galleryTime += 1.0 / 60.0;
        _fitPlumes.Apply(true, 1.0, 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, _galleryTime, secondary);
        var first = _fitPlumes.Nozzles[0];
        // The part is built with the Godot axes of the gallery, not the vessel's: the framing follows the nozzle's own exhaust axis (its up is against the exhaust).
        var engineUp = -first.ExhaustWorld.Normalized();
        var side = engineUp.Cross(Vector3.Right).Normalized();
        if (side.LengthSquared() < 0.5f)
            side = engineUp.Cross(Vector3.Forward).Normalized();
        // One framing for every engine: the first nozzle's exit 7 m away, looking at the point 1.5 m down the exhaust from it.
        const float distance = 7f;
        var focus = first.ExitWorld + first.ExhaustWorld.Normalized() * 1.5f;
        _camera.SetFreeView(focus + side * distance, focus, engineUp);
        _fitFrame++;
        if (_fitFrame < 6)
            return;
        if (_fitFrame == 6)
        {
            _saveShot(System.IO.Path.Combine(_outDir, $"fit-{label}.png"));
            _fitWithFlame = _camera.GetViewport().GetTexture().GetImage();
            foreach (var n in _fitPlumes.Nozzles)
                n.Node.Visible = false;
            return;
        }
        if (_fitFrame < 9)
            return;
        if (_fitFrame == 9)
        {
            _fitNoFlame = _camera.GetViewport().GetTexture().GetImage();
            _fitParent!.GetChild<Node3D>(0).Visible = false;
            return;
        }
        if (_fitFrame < 12)
            return;
        var background = _camera.GetViewport().GetTexture().GetImage();
        _fitParent!.GetChild<Node3D>(0).Visible = true;
        foreach (var n in _fitPlumes.Nozzles)
            n.Node.Visible = n.TubeShown;
        var withoutFlame = _fitNoFlame!;
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_PLUME_FIT_SOURCES") == "1")
            withoutFlame.SavePng(System.IO.Path.Combine(_outDir, $"fit-{label}-noflame.png"));
        var withFlame = _fitWithFlame!;
        _fitWithFlame = null;
        _fitNoFlame = null;
        // The part's own width as drawn near the exit plane: where the part-and-background picture differs from the background alone, the widest row between 0.15 m behind the plane and 0.05 m past it.
        double RenderedBellWidth(PlumeNodes.Plume nozzle)
        {
            double best = 0;
            for (var d = -0.15; d <= 0.0501; d += 0.025)
                best = Math.Max(best, ScanWidth(withoutFlame, background, nozzle.ExitWorld + nozzle.ExhaustWorld.Normalized() * (float)d));
            return best;
        }
        double ScanWidth(Image a, Image b, Vector3 centreWorld)
        {
            var right = _camera.GlobalBasis.X.Normalized();
            var centre = _camera.UnprojectPosition(centreWorld);
            var unit = _camera.UnprojectPosition(centreWorld + right * 0.1f).X - centre.X;
            if (Math.Abs(unit) < 1e-3f)
                return 0;
            var toImage = a.GetWidth() / (double)_camera.GetViewport().GetVisibleRect().Size.X;
            var pxPerMetre = Math.Abs(unit) * toImage / 0.1;
            var cx = (int)(centre.X * toImage);
            var y = Math.Clamp((int)(centre.Y * toImage), 0, a.GetHeight() - 1);
            bool Differs(int x)
            {
                if (x < 0 || x >= a.GetWidth())
                    return false;
                var p = a.GetPixel(x, y);
                var q = b.GetPixel(x, y);
                return Math.Max(Math.Abs(p.R - q.R), Math.Max(Math.Abs(p.G - q.G), Math.Abs(p.B - q.B))) > 0.06f;
            }
            var left = cx;
            var misses = 0;
            for (var x = cx; x > cx - 4000 && misses < 3; x--)
            {
                if (Differs(x)) { left = x; misses = 0; } else misses++;
            }
            var rightEdge = cx;
            misses = 0;
            for (var x = cx; x < cx + 4000 && misses < 3; x++)
            {
                if (Differs(x)) { rightEdge = x; misses = 0; } else misses++;
            }
            return (rightEdge - left + 1) / pxPerMetre;
        }
        // The flame's width as drawn: where the picture differs from the one without the flame, along the screen row at a depth below the exit (metres per pixel from the camera's own projection).
        double[] RenderedWidths(PlumeNodes.Plume nozzle, double[] depths)
        {
            var result = new double[depths.Length];
            var right = _camera.GlobalBasis.X.Normalized();
            for (var k = 0; k < depths.Length; k++)
            {
                var centreWorld = nozzle.ExitWorld + nozzle.ExhaustWorld.Normalized() * (float)depths[k];
                var centre = _camera.UnprojectPosition(centreWorld);
                var unit = _camera.UnprojectPosition(centreWorld + right * 0.1f).X - centre.X;
                if (Math.Abs(unit) < 1e-3f)
                    continue;
                // The picture may be a different size than the viewport the camera projects into (render scale): convert to picture pixels.
                var toImage = withFlame.GetWidth() / (double)_camera.GetViewport().GetVisibleRect().Size.X;
                var pxPerMetre = Math.Abs(unit) * toImage / 0.1;
                centre *= (float)toImage;
                var y = Math.Clamp((int)centre.Y, 0, withFlame.GetHeight() - 1);
                bool Flame(int x)
                {
                    if (x < 0 || x >= withFlame.GetWidth())
                        return false;
                    var a = withFlame.GetPixel(x, y);
                    var b = withoutFlame.GetPixel(x, y);
                    return Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B))) > 0.06f;
                }
                var cx = (int)centre.X;
                var left = cx;
                var misses = 0;
                for (var x = cx; x > cx - 4000 && misses < 3; x--)
                {
                    if (Flame(x)) { left = x; misses = 0; } else misses++;
                }
                var rightEdge = cx;
                misses = 0;
                for (var x = cx; x < cx + 4000 && misses < 3; x++)
                {
                    if (Flame(x)) { rightEdge = x; misses = 0; } else misses++;
                }
                result[k] = (rightEdge - left + 1) / pxPerMetre;
            }
            return result;
        }
        var depthsM = new[] { 0.05, 0.25, 0.5, 1.0 };

        var vertices = new List<Vector3>();
        var shrouds = new List<Vector3>();
        CollectWorld(_fitParent!.GetChild(0), PartShroudNames(part), vertices, shrouds);
        var nozzleRows = new List<object>();
        foreach (var nozzle in _fitPlumes.Nozzles)
        {
            if (!nozzle.Visible)
            {
                nozzleRows.Add(new { flame = "none" });
                continue;
            }
            var exit = nozzle.ExitWorld;
            var down = nozzle.ExhaustWorld.Normalized();
            var flameR = nozzle.Node.GlobalTransform.Basis.X.Length();
            var widthScale = nozzle.IsRing ? 1.0 : EngineEffects.WidthScale(nozzle.FlameStyle ?? nozzle.Style);
            double Rim(List<Vector3> set, double lowestCap, out double lowest)
            {
                double rim = 0.0;
                lowest = double.NegativeInfinity;
                foreach (var v in set)
                {
                    var q = v - exit;
                    var s = q.Dot(down);
                    var lateral = (q - down * (float)s).Length();
                    if (lateral > lowestCap)
                        continue;
                    // The vertex belongs to this nozzle when no other nozzle's axis is nearer.
                    var mine = true;
                    foreach (var other in _fitPlumes.Nozzles)
                    {
                        if (ReferenceEquals(other, nozzle))
                            continue;
                        var r = v - other.ExitWorld;
                        if ((r - down * r.Dot(down)).Length() < lateral - 1e-6)
                        {
                            mine = false;
                            break;
                        }
                    }
                    if (!mine)
                        continue;
                    lowest = Math.Max(lowest, s);
                    if (s >= -0.1 && s <= 0.03)
                        rim = Math.Max(rim, lateral);
                }
                return rim;
            }
            var cap = Math.Max(2.5 * flameR / Math.Max(widthScale, 0.1), 0.6);
            var rimR = Rim(vertices, cap, out var lowest);
            var seenR = Rim(vertices.Concat(shrouds).ToList(), cap, out var seenLowest);
            var expected = rimR * widthScale;
            var ratio = rimR > 1e-3 ? flameR / expected : double.NaN;
            var startOffset = double.IsNegativeInfinity(lowest) ? double.NaN : -lowest;
            var drawn = RenderedWidths(nozzle, depthsM);
            // The picture's own answer: the flame's drawn width at the exit against the part's drawn width there (times the style's width scale).
            var bellDrawn = RenderedBellWidth(nozzle);
            var renderedRatio = bellDrawn > 1e-3 ? drawn[0] / (bellDrawn * widthScale) : double.NaN;
            // The verdict is the picture's: the flame at the exit against the part as drawn (only for a lone nozzle with no shroud wider than the bell: side-by-side flames merge in the picture and a
            // shroud is drawn round the bell), and where the flame starts against the bell's end (a plug nozzle's ring lip is above its spike by design). The vertex-slab numbers are for reading.
            var shroudWider = seenR > rimR * 1.05 + 0.02;
            var judgeWidth = _fitPlumes.Nozzles.Count == 1 && !shroudWider && !nozzle.IsRing;
            var mismatch = (judgeWidth && (double.IsNaN(renderedRatio) || Math.Abs(renderedRatio - 1.0) > 2 * FitRatioTolerance))
                || (!nozzle.IsRing && !double.IsNaN(startOffset) && Math.Abs(startOffset) > FitOffsetTolerance * Math.Max(rimR, 0.2) + 0.03);
            nozzleRows.Add(new
            {
                flame = (nozzle.FlameStyle ?? nozzle.Style).ToString(),
                measured = nozzle.BellMeasured,
                flameRadius = Math.Round(flameR, 3),
                bellRimRadius = Math.Round(rimR, 3),
                rimRadiusWithShrouds = Math.Round(seenR, 3),
                widthScale,
                ratio = Math.Round(ratio, 3),
                startOffsetFromBellEnd = Math.Round(startOffset, 3),
                renderedWidthsAt005_025_05_1m = drawn.Select(w => Math.Round(w, 3)).ToArray(),
                renderedRatioAtExit = Math.Round(renderedRatio, 3),
                renderedBellWidth = Math.Round(bellDrawn, 3),
                ruleRadius = Math.Round(nozzle.NozzleRadiusMetres, 3),
                ruleExitOffset = Math.Round(nozzle.ExitOffsetMetres, 3),
                mismatch,
            });
            _fitLines.Add($"{(mismatch ? "X" : " ")} {label} | flame {flameR:F3} rim {rimR:F3} ratio {ratio:F2} drawn flame/bell {renderedRatio:F2} (bell drawn {bellDrawn:F2} m) widths {string.Join("/", drawn.Select(w => w.ToString("F2")))} startOffset {startOffset:F3} {nozzle.FlameStyle ?? nozzle.Style}");
            if (System.Environment.GetEnvironmentVariable("PERIAPSIS_PLUME_FIT_SOURCES") == "1")
            {
                var camRight = _camera.GlobalBasis.X.Normalized();
                var ex = _camera.UnprojectPosition(nozzle.ExitWorld);
                var el = _camera.UnprojectPosition(nozzle.ExitWorld - camRight * (float)rimR);
                var er = _camera.UnprojectPosition(nozzle.ExitWorld + camRight * (float)rimR);
                _fitLines.Add($"    screen: image {withFlame.GetWidth()}x{withFlame.GetHeight()} viewport {_camera.GetViewport().GetVisibleRect().Size} fov {_camera.Fov} exit {ex} rimLeft {el} rimRight {er} camDist {(_camera.GlobalPosition - nozzle.ExitWorld).Length():F2}");
            }
            if (System.Environment.GetEnvironmentVariable("PERIAPSIS_PLUME_FIT_SOURCES") == "1")
                _fitLines.Add($"    slab sources of {label}: {SlabSources(_fitParent!.GetChild(0), nozzle, cap)}");
            if (mismatch)
                _fitMismatches++;
        }
        _fitRows.Add(new { label, part, variant, secondary, nozzles = _fitPlumes.Nozzles.Count, rows = nozzleRows });
        _fitPlumes.HideAll();
        _fitPlumes = null;
        _fitIndex++;
    }

    /// <summary>Which mesh objects put vertices in the rim slab (0.1 m behind the exit plane to 0.03 m past it) and how far from the axis the widest of each reaches, widest first.</summary>
    private static string SlabSources(Node root, PlumeNodes.Plume nozzle, double cap)
    {
        var found = new List<(string Name, double Lateral, double Deepest)>();
        var exit = nozzle.ExitWorld;
        var down = nozzle.ExhaustWorld.Normalized();
        void Visit(Node node)
        {
            foreach (var child in node.GetChildren())
            {
                if (child is Node3D { Visible: false })
                    continue;
                if (child is MeshInstance3D { Mesh: { } mesh } instance)
                {
                    double lateralMax = -1, deepest = double.NegativeInfinity;
                    foreach (var v in mesh.GetFaces())
                    {
                        var q = instance.GlobalTransform * v - exit;
                        var s = q.Dot(down);
                        var lateral = (q - down * (float)s).Length();
                        if (lateral > cap)
                            continue;
                        deepest = Math.Max(deepest, s);
                        if (s >= -0.1 && s <= 0.03)
                            lateralMax = Math.Max(lateralMax, lateral);
                    }
                    if (lateralMax >= 0)
                    {
                        var surfaces = new List<string>();
                        for (var si = 0; si < mesh.GetSurfaceCount(); si++)
                        {
                            var verts = mesh.SurfaceGetArrays(si)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                            double sMax = -1;
                            foreach (var v in verts)
                            {
                                var q = instance.GlobalTransform * v - exit;
                                var s = q.Dot(down);
                                var lateral = (q - down * (float)s).Length();
                                if (lateral <= cap && s >= -0.1 && s <= 0.03)
                                    sMax = Math.Max(sMax, lateral);
                            }
                            // Vertices of the wide ring (lateral over 0.95 of the widest in the slab): how many, their depth range and whether their normals face out of the axis.
                            var normals = mesh.SurfaceGetArrays(si)[(int)Mesh.ArrayType.Normal].AsVector3Array();
                            int wideCount = 0, outward = 0;
                            double wideMinS = double.MaxValue, wideMaxS = double.MinValue;
                            for (var vi = 0; vi < verts.Length; vi++)
                            {
                                var q = instance.GlobalTransform * verts[vi] - exit;
                                var s = q.Dot(down);
                                var radial = q - down * (float)s;
                                if (radial.Length() < 0.95 * lateralMax || radial.Length() > cap || s < -0.6 || s > 0.1)
                                    continue;
                                wideCount++;
                                wideMinS = Math.Min(wideMinS, s);
                                wideMaxS = Math.Max(wideMaxS, s);
                                var n = vi < normals.Length ? instance.GlobalBasis * normals[vi] : Vector3.Zero;
                                if (n.Dot(radial) > 0)
                                    outward++;
                            }
                            surfaces.Add($"wideRing:{wideCount}v s[{wideMinS:F2},{wideMaxS:F2}] outwardNormals {outward}");
                            var bins = new double[18];
                            foreach (var v in verts)
                            {
                                var q = instance.GlobalTransform * v - exit;
                                var s = q.Dot(down);
                                var lateral = (q - down * (float)s).Length();
                                var bi = (int)Math.Floor((s + 1.7) / 0.1);
                                if (lateral <= cap && bi >= 0 && bi < bins.Length)
                                    bins[bi] = Math.Max(bins[bi], lateral);
                            }
                            surfaces.Add("bins(s -1.7..0.1 step .1)=" + string.Join(",", bins.Select(b => b.ToString("F2"))));
                            var material = instance.GetSurfaceOverrideMaterial(si) ?? mesh.SurfaceGetMaterial(si);
                            surfaces.Add($"[{si}:{verts.Length}v r{sMax:F3} {(material is BaseMaterial3D bm ? bm.Transparency + "/" + bm.CullMode + "/a" + bm.AlbedoColor.A.ToString("F2") : material?.GetType().Name ?? "none")}]");
                        }
                        found.Add((instance.Name + " " + string.Join("", surfaces), lateralMax, deepest));
                    }
                }
                if (child is Node3D)
                    Visit(child);
            }
        }
        Visit(root);
        return string.Join("; ", found.OrderByDescending(f => f.Lateral).Take(4).Select(f => $"{f.Name} r{f.Lateral:F3} deepest{f.Deepest:F3}"));
    }

    private HashSet<string> PartShroudNames(string part) => _vessel.ShroudNamesOf(part);

    /// <summary>The visible meshes' vertices in the world; those of the engine shroud objects go to <paramref name="shrouds"/> (they are drawn, but the plume leaves the bell inside them).</summary>
    private static void CollectWorld(Node node, HashSet<string> shroudNames, List<Vector3> points, List<Vector3> shrouds, bool inShroud = false)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is Node3D { Visible: false })
                continue;
            var shroud = inShroud || shroudNames.Contains(child.Name.ToString());
            if (child is MeshInstance3D { Mesh: { } mesh } instance)
            {
                var toWorld = instance.GlobalTransform;
                foreach (var v in mesh.GetFaces())
                    (shroud ? shrouds : points).Add(toWorld * v);
            }
            if (child is Node3D)
                CollectWorld(child, shroudNames, points, shrouds, shroud);
        }
    }
}
