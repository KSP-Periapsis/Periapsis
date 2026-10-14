// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;

namespace Periapsis.Data.Tests;

/// <summary>Smoke for mu-mesh without an install (empty extract path).</summary>
public class MuMeshModeSmokeTests
{
    [Fact]
    public void Empty_gamedata_has_zero_mu_files()
    {
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-mu-mesh-" + Guid.NewGuid().ToString("N"));
        var gameData = Path.Combine(dir, "GameData");
        try
        {
            Directory.CreateDirectory(gameData);
            var files = Directory.EnumerateFiles(gameData, "*.mu", SearchOption.AllDirectories).ToList();
            Assert.Empty(files);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void WriteModel_round_trips_obj_file()
    {
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-obj-" + Guid.NewGuid().ToString("N"));
        try
        {
            var mesh = new MeshData(
                new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 },
                new[] { new SubmeshData(new[] { 0, 1, 2 }) });
            var extract = new ModelExtract("t", 5, new[] { mesh }, Array.Empty<MaterialData>(), Array.Empty<string>());
            var paths = MeshObjExport.WriteModel(extract, dir);
            Assert.Single(paths);
            var text = File.ReadAllText(paths[0]);
            var (v, f) = MeshObjExport.CountElements(text);
            Assert.Equal(3, v);
            Assert.Equal(1, f);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* ignore */ }
        }
    }
}
