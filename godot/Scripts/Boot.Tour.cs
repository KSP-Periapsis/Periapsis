// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>One body's terrain as the <c>tour</c> scenario (plan 345) reads it.</summary>
public readonly record struct TourBodyTerrain(int Id, string Name, bool HasTerrain, bool TerrainVisible, int Drawn, int Cached, int Pending);

/// <summary>What the scene holds at one moment: what the <c>tour</c> scenario records at each step (plan 345).</summary>
public sealed record TourSceneStats(
    IReadOnlyList<TourBodyTerrain> Terrain, int OtherVesselEntries, int OtherVesselsVisible, int Flags, int PrimaryVesselNodes, bool PrimaryVisible);

public partial class Boot
{
    /// <summary>Plan 345 harness: the terrain schedulers per body, the other-vessel entries, the flags and the primary vessel's node count.</summary>
    public TourSceneStats TourStats()
    {
        var terrain = new List<TourBodyTerrain>();
        if (_bodies is not null && _session is not null)
        {
            foreach (var body in _session.World.Bodies)
            {
                var t = _bodies.TerrainFor(body.Id);
                terrain.Add(new TourBodyTerrain(body.Id, body.Name ?? ("body" + body.Id), t is not null, t?.Visible ?? false, t?.DrawnChunkCount ?? 0, t?.CachedChunkCount ?? 0, t?.PendingChunkCount ?? 0));
            }
        }
        return new TourSceneStats(
            terrain, _others?.EntryCount ?? 0, _others?.VisibleEntryCount ?? 0, _flags?.Nodes.Count(n => n.Visible) ?? 0,
            _vessel is null ? 0 : CountNodes(_vessel.Root), _vessel?.Root.Visible ?? false);
    }

    /// <summary>Plan 1499 measurement: for every visible terrain, the chunks the camera frustum holds, those wholly below the horizon, the water chunks likewise and the vertex spacing in pixels.</summary>
    public string[] TourViewStats()
    {
        var list = new List<string>();
        if (_bodies is null || _session is null || GetViewport().GetCamera3D() is not { } camera)
            return list.ToArray();
        foreach (var body in _session.World.Bodies)
        {
            if (_bodies.TerrainFor(body.Id) is not { Visible: true } t)
                continue;
            var v = t.ViewStats(camera, 8000.0, GetViewport().GetVisibleRect().Size.Y);
            list.Add($"{body.Name}: drawn {v.Drawn}, in frustum {v.InFrustum} (below horizon {v.InFrustumBelowHorizon}), water {v.Water}/{v.WaterInFrustum}/{v.WaterBelowHorizon} (drawn/frustum/below horizon), levels in frustum [{v.VisibleLevels}], vertex spacing px median {v.MedianVertexSpacingPixels:F1} max {v.MaxVertexSpacingPixels:F1}");
        }
        return list.ToArray();
    }

    /// <summary>Plan 1623 harness: the water chunks drawn over a body's terrain now (0 when it has no terrain or no water).</summary>
    public int HarnessWaterChunksShown(int bodyId) => _bodies?.TerrainFor(bodyId)?.WaterCounts().Shown ?? 0;

    /// <summary>Plan 466 harness: the home terrain's drawn chunks per quadtree level ("level:count ...").</summary>
    public string TourHomeTerrainLevels() => _bodies?.TerrainFor(_boot?.BodyId ?? 0)?.DrawnLevelHistogram() ?? "";

    /// <summary>Plan 501 harness: true while the home terrain's ground bake has nothing queued, being baked or waiting to upload (true when this terrain has no bake).</summary>
    public bool TourTerrainBakeIdle() => _bodies?.TerrainFor(_boot?.BodyId ?? 0)?.Bake?.IsIdle ?? true;

    /// <summary>Plan 501 harness: baked chunks draw from their texture (true) or run the full ground shader (false), for the before and after pictures.</summary>
    public void TourSetBakeOn(bool on)
    {
        _bodies?.TerrainFor(_boot?.BodyId ?? 0)?.Bake?.SetEnabled(on);
    }

    /// <summary>
    /// Plan 1503 harness: for each direct child of the space centre (a facility, the runway, ...): its mesh instances, triangles, distance from the camera and the pixels its bounding box covers
    /// on screen, one line each, largest triangle count first. The base for judging whether a screen-size level of detail would pay.
    /// </summary>
    public List<string> TourFacilityStats()
    {
        var lines = new List<(long Tris, string Text)>();
        if (_siteNodes?.SiteRoot is not { } root || GetViewport().GetCamera3D() is not { } camera)
            return new List<string>();
        var size = GetViewport().GetVisibleRect().Size;
        foreach (var child in root.GetChildren())
        {
            if (child is not Node3D top)
                continue;
            long tris = 0;
            int meshes = 0, drawn = 0;
            Aabb? box = null;
            void Walk(Node n)
            {
                if (n is MeshInstance3D mi && mi.Mesh is { } mesh)
                {
                    meshes++;
                    for (var s = 0; s < mesh.GetSurfaceCount(); s++)
                    {
                        var arrays = mesh.SurfaceGetArrays(s);
                        var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                        tris += index.Length > 0 ? index.Length / 3 : arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length / 3;
                    }
                    if (mi.IsVisibleInTree())
                        drawn++;
                    var b = mi.GlobalTransform * mi.GetAabb();
                    box = box is { } cur ? cur.Merge(b) : b;
                }
                foreach (var c in n.GetChildren())
                    Walk(c);
            }
            Walk(top);
            if (meshes == 0 || box is not { } bb)
                continue;
            var minX = double.MaxValue; var minY = double.MaxValue; var maxX = double.MinValue; var maxY = double.MinValue;
            for (var i = 0; i < 8; i++)
            {
                var p = bb.GetEndpoint(i);
                if (camera.IsPositionBehind(p)) { minX = minY = 0; maxX = maxY = 0; break; }
                var sp = camera.UnprojectPosition(p);
                minX = System.Math.Min(minX, sp.X); maxX = System.Math.Max(maxX, sp.X); minY = System.Math.Min(minY, sp.Y); maxY = System.Math.Max(maxY, sp.Y);
            }
            var w = System.Math.Max(0, System.Math.Min(maxX, size.X) - System.Math.Max(minX, 0));
            var h = System.Math.Max(0, System.Math.Min(maxY, size.Y) - System.Math.Max(minY, 0));
            var dist = (bb.GetCenter() - camera.GlobalPosition).Length();
            lines.Add((tris, $"{top.Name}: {meshes} meshes ({drawn} visible), {tris} triangles, {dist:F0} m from the camera, box covers {w * h:F0} px ({w * h / (size.X * size.Y) * 100:F1} % of the screen)"));
        }
        lines.Sort((a, b) => b.Tris.CompareTo(a.Tris));
        return lines.ConvertAll(l => l.Text);
    }

    /// <summary>Plan 501 harness: the home terrain's ground bake, as "key: value" pairs for the report (empty when it has none).</summary>
    public Dictionary<string, object> TourTerrainBakeStats()
    {
        var stats = new Dictionary<string, object>();
        var terrain = _bodies?.TerrainFor(_boot?.BodyId ?? 0);
        stats["atmosphereShells"] = _atmosphere?.ShellInfo() ?? "";
        if (terrain is not null)
        {
            var (shown, opaque) = terrain.WaterCounts();
            stats["waterChunksDrawn"] = shown;
            stats["waterChunksOpaque"] = opaque;
        }
        if (terrain?.Bake is not { } bake)
            return stats;
        var (baked, eligible) = terrain.BakedDrawn();
        stats["bakeDrawnBaked"] = baked;
        stats["bakeDrawnEligible"] = eligible;
        stats["bakeLayersInUse"] = bake.LayersInUse;
        stats["bakeLayerCapacity"] = TerrainBakeSystem.LayerCapacity;
        stats["bakeTotalBaked"] = bake.BakedTotal;
        stats["bakeWorkerMsTotal"] = System.Math.Round(bake.BakeMillisecondsTotal);
        stats["bakeWorkerMsMax"] = System.Math.Round(bake.BakeMillisecondsMax, 1);
        stats["bakeMainThreadUploadMsTotal"] = System.Math.Round(bake.UploadMillisecondsTotal, 1);
        stats["bakeDroppedForLayers"] = bake.DroppedForLayers;
        stats["bakeSnowyBaked"] = bake.SnowyBaked;
        stats["bakeStolenLayers"] = bake.Stolen;
        stats["bakeTextureKiB"] = TerrainBakeSystem.LayerBytes / 1024;
        stats["bakeArrayMiB"] = System.Math.Round(TerrainBakeSystem.ArrayBytes / 1048576.0, 1);
        stats["bakeInUseMiB"] = System.Math.Round(bake.LayersInUse * (double)TerrainBakeSystem.LayerBytes / 1048576.0, 1);
        return stats;
    }

    /// <summary>Plan 345 harness: what the debug window does after a placement that was accepted.</summary>
    public void AfterDebugPlacementForHarness() => AfterDebugPlacement(true, "harness");

    /// <summary>Plan 345 harness: the lod bias and detail quality the home terrain's material holds now, or null before it has terrain.</summary>
    public (float LodBias, int DetailQuality)? TourTerrainShaderLevels()
    {
        var material = _bodies?.TerrainMaterialFor(_boot?.BodyId ?? 0);
        if (material is null)
            return null;
        return ((float)material.GetShaderParameter("lod_bias"), (int)System.Math.Round((float)material.GetShaderParameter("detail_quality")));
    }

    /// <summary>Plan 373 harness: the number of part lights the vessel nodes allow to be real lights now (0 before the vessel exists).</summary>
    public int TourMaxActiveLights() => _vessel?.MaxActiveLights ?? 0;

    /// <summary>Plan 345 harness: the spin root of a body (or null).</summary>
    public Node3D? TourBodyNode(int bodyId) => _bodies?.NodeFor(bodyId);

    /// <summary>Plan 345 harness: the hub's sun button (the clock runs to the next local morning, the sun low).</summary>
    public void TourWarpToMorning() => WarpHubToMorning();

    /// <summary>Plan 345 harness: the home body's ground drawn matte (the plan's look) or as it was before it.</summary>
    public void TourSetMatte(bool matte) => _bodies?.TerrainMaterialFor(_boot?.BodyId ?? 0)?.SetShaderParameter("matte_on", matte ? 1.0f : 0.0f);

    /// <summary>The number of <see cref="Node3D"/> nodes under (and including) <paramref name="node"/>: the scene, without the interface.</summary>
    public static int CountNodes3D(Node node)
    {
        var count = node is Node3D ? 1 : 0;
        foreach (var child in node.GetChildren())
            count += CountNodes3D(child);
        return count;
    }

    /// <summary>The number of nodes under (and including) <paramref name="node"/>.</summary>
    public static int CountNodes(Node node)
    {
        var count = 1;
        foreach (var child in node.GetChildren())
            count += CountNodes(child);
        return count;
    }

    /// <summary>Plan 471 harness: puts the 3D scale and the upscaler on the window (a harness comparison, not stored in the settings); returns what puts them back.</summary>
    public System.Action TourSetUpscaler(float scale, int upscaler)
    {
        var window = GetWindow();
        var wasScale = window.Scaling3DScale;
        var wasMode = window.Scaling3DMode;
        var wasBias = window.TextureMipmapBias;
        var wasMsaa = window.Msaa3D;
        if (upscaler == Periapsis.Data.Settings.GodotGraphicsSettings.UpscalerFsr2)
            window.Msaa3D = Viewport.Msaa.Disabled;
        DisplayApplier.ApplyUpscaler(window, scale, upscaler);
        return () =>
        {
            window.Msaa3D = wasMsaa;
            window.Scaling3DScale = wasScale;
            window.Scaling3DMode = wasMode;
            window.TextureMipmapBias = wasBias;
        };
    }

    /// <summary>Plan 471 harness: turns the orbit camera by <paramref name="yawDegrees"/> (called every frame, a moving camera for the temporal upscaler).</summary>
    public void TourNudgeCamera(float yawDegrees)
    {
        if (_camera is not null)
            _camera.YawDegrees += yawDegrees;
    }

    /// <summary>Plan 343 harness: sets the graphics preset (0 Low, 1 Medium, 2 High) before a measurement.</summary>
    public void TourSetQuality(int preset)
    {
        if (Settings is { } settings)
            settings.SetGraphics(settings.Graphics.WithQuality(preset));
    }

    /// <summary>
    /// Plan 345 harness: the features whose frame cost the <c>tour</c> and <c>hubperf</c> scenarios measure, each as a switch that turns it off and returns what turns it back on.
    /// </summary>
    public IReadOnlyList<(string Name, System.Func<System.Action> Off)> TourToggles()
    {
        var list = new List<(string, System.Func<System.Action>)>();
        var bodyId = _boot?.BodyId ?? 0;
        // Plan 466: the terrain's own visibility is rewritten every frame by the body update, so the toggle hides the home body's whole root (terrain, water and the far sphere).
        list.Add(("home body hidden (terrain, water)", () =>
        {
            var node = _bodies?.NodeFor(bodyId);
            if (node is null) return () => { };
            node.Visible = false;
            return () => { node.Visible = true; };
        }));
        list.Add(("terrain drawn with a plain material (vertex and raster floor)", () =>
        {
            var t = _bodies?.TerrainFor(bodyId);
            t?.SetMaterialForHarness(new StandardMaterial3D { AlbedoColor = new Color(0.25f, 0.3f, 0.1f), Roughness = 1.0f });
            return () => t?.SetMaterialForHarness(null);
        }));
        list.Add(("terrain drawn unshaded (raster and vertex floor without lighting)", () =>
        {
            var t = _bodies?.TerrainFor(bodyId);
            t?.SetMaterialForHarness(new StandardMaterial3D { AlbedoColor = new Color(0.25f, 0.3f, 0.1f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded });
            return () => t?.SetMaterialForHarness(null);
        }));
        // Plan 501: baked chunks drawn with the full ground shader instead (the cost the bake saves).
        list.Add(("terrain baked ground off (plan 501: the full ground shader on every chunk)", () =>
        {
            var bake = _bodies?.TerrainFor(bodyId)?.Bake;
            bake?.SetEnabled(false);
            return () => bake?.SetEnabled(true);
        }));
        // Plan 501: the whole plan switched off: every chunk runs the full ground shader and the colour map is read where it is not needed, as before the plan.
        list.Add(("terrain as before plan 501 (no bake and the colour map always read)", () =>
        {
            var terrain = _bodies?.TerrainFor(bodyId);
            var m = _bodies?.TerrainMaterialFor(bodyId);
            terrain?.Bake?.SetEnabled(false);
            m?.SetShaderParameter("map_skip", 0.0f);
            return () =>
            {
                terrain?.Bake?.SetEnabled(true);
                m?.SetShaderParameter("map_skip", 1.0f);
            };
        }));
        list.Add(("anisotropic filtering off", () =>
        {
            var viewport = GetViewport();
            var was = viewport.AnisotropicFilteringLevel;
            viewport.AnisotropicFilteringLevel = Viewport.AnisotropicFiltering.Disabled;
            return () => { viewport.AnisotropicFilteringLevel = was; };
        }));
        list.Add(("anisotropic filtering 16x", () =>
        {
            var viewport = GetViewport();
            var was = viewport.AnisotropicFilteringLevel;
            viewport.AnisotropicFilteringLevel = Viewport.AnisotropicFiltering.Anisotropy16X;
            return () => { viewport.AnisotropicFilteringLevel = was; };
        }));
        list.Add(("stars background off", () =>
        {
            _atmosphere?.SetStarsHiddenForHarness(true);
            return () => _atmosphere?.SetStarsHiddenForHarness(false);
        }));
        list.Add(("2D interface hidden", () =>
        {
            var hidden = new List<(CanvasItem Item, bool Was)>();
            var layers = new List<CanvasLayer>();
            void Collect(Node n)
            {
                if (n is CanvasLayer layer && layer.Visible) { layer.Visible = false; layers.Add(layer); }
                foreach (var c in n.GetChildren()) Collect(c);
            }
            Collect(GetTree().Root);
            foreach (var c in GetChildren().Concat(GetParent()?.GetChildren() ?? new Godot.Collections.Array<Node>()))
                if (c is Control control && control.Visible) { control.Visible = false; hidden.Add((control, true)); }
            return () =>
            {
                foreach (var l in layers) l.Visible = true;
                foreach (var (item, was) in hidden) item.Visible = was;
            };
        }));
        list.Add(("facilities cast no shadows", () =>
        {
            var changed = new List<(GeometryInstance3D Mesh, GeometryInstance3D.ShadowCastingSetting Was)>();
            void Walk(Node n)
            {
                if (n is GeometryInstance3D g) { changed.Add((g, g.CastShadow)); g.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off; }
                foreach (var c in n.GetChildren()) Walk(c);
            }
            if (_siteNodes?.SiteRoot is { } root) Walk(root);
            return () => { foreach (var (mesh, was) in changed) mesh.CastShadow = was; };
        }));
        list.Add(("home water hidden", () =>
        {
            var t = _bodies?.TerrainFor(bodyId);
            t?.SetWaterVisible(false);
            return () => t?.SetWaterVisible(true);
        }));
        list.Add(("terrain detail and procedural off", () =>
        {
            var m = _bodies?.TerrainMaterialFor(bodyId);
            m?.SetShaderParameter("detail_on", 0.0f);
            return () => m?.SetShaderParameter("detail_on", 1.0f);
        }));
        list.Add(("biome dressing off", () =>
        {
            if (_bodies is null) return () => { };
            _bodies.BiomeDressing = false;
            return () => { _bodies.BiomeDressing = true; };
        }));
        list.Add(("atmosphere shells off", () =>
        {
            _atmosphere?.SetShellsHiddenForHarness(true);
            return () => _atmosphere?.SetShellsHiddenForHarness(false);
        }));
        list.Add(("distance haze off", () =>
        {
            _atmosphere?.SetHazeEnabledForHarness(false);
            return () => _atmosphere?.SetHazeEnabledForHarness(true);
        }));
        list.Add(("sun shadows off", () =>
        {
            var was = _sun?.Shadows ?? false;
            if (_sun is not null) _sun.Shadows = false;
            return () => { if (_sun is not null) _sun.Shadows = was; };
        }));
        list.Add(("facilities hidden", () =>
        {
            var root = _siteNodes?.SiteRoot;
            if (root is null) return () => { };
            root.Visible = false;
            return () => { root.Visible = true; };
        }));
        list.Add(("other bodies hidden", () =>
        {
            var hidden = new List<Node3D>();
            if (_session is not null && _bodies is not null)
            {
                foreach (var body in _session.World.Bodies)
                {
                    if (body.Id != bodyId && _bodies.NodeFor(body.Id) is { Visible: true } node)
                    {
                        node.Visible = false;
                        hidden.Add(node);
                    }
                }
            }
            return () => { foreach (var n in hidden) n.Visible = true; };
        }));
        list.Add(("3D resolution 50 %", () =>
        {
            var viewport = GetViewport();
            var was = viewport.Scaling3DScale;
            viewport.Scaling3DScale = 0.5f;
            return () => { viewport.Scaling3DScale = was; };
        }));
        list.Add(("primary vessel hidden", () =>
        {
            var root = _vessel?.Root;
            if (root is null) return () => { };
            var was = root.Visible;
            root.Visible = false;
            return () => { root.Visible = was; };
        }));
        foreach (var mode in new[] { Viewport.Scaling3DModeEnum.Bilinear, Viewport.Scaling3DModeEnum.Fsr })
        {
            var scaling = mode;
            list.Add(("3D scale 77 % " + scaling + " (hub frozen: window settings left alone)", () =>
            {
                var viewport = GetViewport();
                var wasScale = viewport.Scaling3DScale;
                var wasMode = viewport.Scaling3DMode;
                viewport.Scaling3DScale = 0.77f;
                viewport.Scaling3DMode = scaling;
                return () => { viewport.Scaling3DScale = wasScale; viewport.Scaling3DMode = wasMode; };
            }));
        }
        foreach (var level in new[] { 0, 1, 2 })
        {
            var preset = level;
            list.Add(("quality preset " + Periapsis.Data.Settings.GraphicsQualityRules.Names[preset] + " (instead of the default)", () =>
            {
                var settings = Settings;
                if (settings is null) return () => { };
                var was = settings.Graphics;
                settings.SetGraphics(was.WithQuality(preset));
                return () => settings.SetGraphics(was);
            }));
        }
        // The terrain shader's parts, one at a time (the shader's own uniforms).
        list.Add(("terrain ground noise and procedural dressing off", () =>
        {
            var m = _bodies?.TerrainMaterialFor(bodyId);
            var was = m?.GetShaderParameter("proc_fade");
            m?.SetShaderParameter("proc_fade", new Vector2(0.0f, 0.001f));
            return () => { if (m is not null && was is { } v) m.SetShaderParameter("proc_fade", v); };
        }));
        list.Add(("terrain detail textures off", () =>
        {
            var m = _bodies?.TerrainMaterialFor(bodyId);
            var wasFine = m?.GetShaderParameter("fine_fade");
            var wasCoarse = m?.GetShaderParameter("coarse_fade");
            m?.SetShaderParameter("fine_fade", new Vector2(0.0f, 0.001f));
            m?.SetShaderParameter("coarse_fade", new Vector2(0.0f, 0.001f));
            return () =>
            {
                if (m is null) return;
                if (wasFine is { } f) m.SetShaderParameter("fine_fade", f);
                if (wasCoarse is { } c) m.SetShaderParameter("coarse_fade", c);
            };
        }));
        list.Add(("terrain colour-map smoothing off", () =>
        {
            var m = _bodies?.TerrainMaterialFor(bodyId);
            m?.SetShaderParameter("smooth_on", 0.0f);
            return () => m?.SetShaderParameter("smooth_on", 1.0f);
        }));
        return list;
    }
}
