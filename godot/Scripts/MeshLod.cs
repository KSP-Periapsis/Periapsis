// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1509: automatic screen-size level of detail for a built mesh. The renderer picks a level by the screen-space error of its
/// simplification (<c>Viewport.MeshLodThreshold</c>, 1 px by default), so a building far from the camera draws fewer triangles and a
/// close one draws them all, with no distance bands. Done once per mesh when a facility is built (<see cref="Totals"/> counts the cost).
/// </summary>
public static class MeshLod
{
    /// <summary>Off unless <c>PERIAPSIS_BUILDING_LOD=1</c>: plan 1509 measured 8 % fewer hub primitives, no GPU or frame gain and 1.3 s of main-thread build cost, so it is not on by default.</summary>
    public static readonly bool Enabled = System.Environment.GetEnvironmentVariable("PERIAPSIS_BUILDING_LOD") == "1";

    /// <summary>The screen-space error, in pixels, a level may add before the renderer takes the finer one (Godot's own default is 1; plan 1509 measured 1, 4 and 16).</summary>
    public const float DefaultThresholdPixels = 2f;

    private static bool _thresholdSet;

    /// <summary>One-off cost so far: meshes converted, base triangles, triangles of the coarsest level, milliseconds.</summary>
    public static (int Meshes, long BaseTriangles, long CoarsestTriangles, double Ms) Totals { get; private set; }

    /// <summary>
    /// Returns <paramref name="mesh"/> with levels of detail, or the mesh itself when it cannot take them (a ground splat surface carries custom
    /// arrays; a mesh under 300 triangles has nothing worth removing).
    /// </summary>
    public static ArrayMesh Apply(ArrayMesh mesh)
    {
        if (!Enabled)
            return mesh;
        var started = Time.GetTicksUsec();
        if (!_thresholdSet && Engine.GetMainLoop() is SceneTree tree)
        {
            _thresholdSet = true;
            var threshold = DefaultThresholdPixels;
            if (float.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_MESH_LOD_THRESHOLD"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var overridden))
                threshold = overridden;
            tree.Root.MeshLodThreshold = threshold;
        }
        var surfaces = mesh.GetSurfaceCount();
        long baseTriangles = 0;
        for (var s = 0; s < surfaces; s++)
        {
            if (mesh.SurfaceGetMaterial(s) is ShaderMaterial)
                return mesh;
            baseTriangles += mesh.SurfaceGetArrayIndexLen(s) / 3;
        }
        if (baseTriangles < 300)
            return mesh;
        var importer = new ImporterMesh();
        for (var s = 0; s < surfaces; s++)
            importer.AddSurface(Mesh.PrimitiveType.Triangles, mesh.SurfaceGetArrays(s), null, null, mesh.SurfaceGetMaterial(s));
        importer.GenerateLods(25f, 60f, new Godot.Collections.Array());
        var result = importer.GetMesh();
        if (result is null)
            return mesh;
        long coarsest = 0;
        for (var s = 0; s < importer.GetSurfaceCount(); s++)
        {
            var levels = importer.GetSurfaceLodCount(s);
            coarsest += levels > 0 ? importer.GetSurfaceLodIndices(s, levels - 1).Length / 3 : importer.GetSurfaceArrays(s)[(int)Mesh.ArrayType.Index].AsInt32Array().Length / 3;
        }
        var t = Totals;
        Totals = (t.Meshes + 1, t.BaseTriangles + baseTriangles, t.CoarsestTriangles + coarsest, t.Ms + (Time.GetTicksUsec() - started) / 1000.0);
        return result;
    }
}
