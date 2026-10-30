// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;

namespace Periapsis.Data.Scene;

/// <summary>
/// The engine-free half of the body elevation loader (docs/14 §7.13/§7.14.5, plan 006 M1, plan 210): parses the
/// install's <c>sharedassets9.assets</c> once into the height bindings, launch-site decal bindings and per-body biome
/// maps, and owns the single <see cref="BodyElevationSampler"/> built from them. Texture upload stays with the Unity
/// wrapper (<c>BodyHeightMapLoader</c>); everything here runs without an engine.
/// </summary>
public sealed class BodyElevationCatalog
{
    /// <summary>The home body's elevation map; it carries the painted coastline's sea-level correction (plan 059).</summary>
    public const string HomeElevationMapName = "kerbin_height_new";

    private readonly object _samplerGate = new();
    private BodyElevationSampler? _sampler;

    private BodyElevationCatalog(
        IReadOnlyList<HeightBinding> bindings,
        IReadOnlyList<LaunchSiteDecalBinding> decals,
        BiomeCatalogue? biomes,
        IReadOnlyDictionary<int, ProceduralBodyTerrain> procedural)
    {
        Bindings = bindings;
        Decals = decals;
        Biomes = biomes;
        ProceduralTerrains = procedural;
    }

    /// <summary>Elevation map bindings resolved from the install (docs/14 §7.14.5).</summary>
    public IReadOnlyList<HeightBinding> Bindings { get; }

    /// <summary>Launch-site decal bindings resolved from the install.</summary>
    public IReadOnlyList<LaunchSiteDecalBinding> Decals { get; }

    /// <summary>Per-body biome maps (plan 210). Null when they could not be built.</summary>
    public BiomeCatalogue? Biomes { get; }

    /// <summary>Plan 347: procedural terrain of the bodies that have no stored height map, by body id (ids 4, 7, 9, 15, 16 in the install).</summary>
    public IReadOnlyDictionary<int, ProceduralBodyTerrain> ProceduralTerrains { get; }

    /// <summary>
    /// The CPU-side elevation query, built on first use from <see cref="Bindings"/> and <see cref="Decals"/>. There is one
    /// instance per catalogue, so anything registered on it (site flattens, terrain detail) is seen by every reader.
    /// </summary>
    public BodyElevationSampler Sampler
    {
        get
        {
            lock (_samplerGate)
            {
                if (_sampler == null)
                {
                    var sampler = BodyElevationSampler.BuildFromBindings(Bindings, Decals);
                    // Plan 059 interim: put the home body's sea level on its painted coastline (measured; see
                    // BodyElevationSampler.SetSeaLevelCorrection). Set once, before any caller samples.
                    foreach (var binding in Bindings)
                    {
                        if (binding.Map.Name == HomeElevationMapName)
                            sampler.SetSeaLevelCorrection(binding.Map.Name,
                                BodyElevationSampler.HomeSeaLevelByteShift / 255.0 * binding.A);
                    }
                    RegisterIceShelfFloor(sampler);
                    foreach (var (bodyId, terrain) in ProceduralTerrains)
                        sampler.SetProceduralTerrain(bodyId, terrain);
                    _sampler = sampler;
                }
                return _sampler;
            }
        }
    }

    /// <summary>
    /// Plan 763: height (m) of the home body's polar ice shelves, above the datum so no water is drawn over them. The install's height
    /// map puts the shelves about 1,000 m under sea level and no terrain modifier found raises them; the owner observed (2026-10-30) the
    /// original's northern shelf as flat white ground, landed, not water. The exact height is <c>[H]</c> (a few metres above the datum).
    /// </summary>
    public const double IceShelfLevelMetres = 3.0;

    private const int HomeBodyId = 5;

    private void RegisterIceShelfFloor(BodyElevationSampler sampler)
    {
        if (Biomes == null || !Biomes.TryGetMap(HomeBodyId, out var map))
            return;
        var shelves = new List<int>();
        for (int i = 0; i < map.Attributes.Count; i++)
            if (map.Attributes[i].Name is "Northern Ice Shelf" or "Southern Ice Shelf")
                shelves.Add(i);
        if (shelves.Count == 0)
            return;
        sampler.SetSurfaceFloor(HomeBodyId, (lat, lon) =>
        {
            var blend = BiomeBlend.Sample(map, lat, lon);
            if (blend == null)
                return 0.0;
            double w = 0;
            foreach (var i in shelves)
                w += blend.Value.WeightOf(i);
            return w;
        }, IceShelfLevelMetres);
    }

    /// <summary>
    /// Read the catalogue from an install root. Returns null (after <paramref name="warn"/>) when the install has no
    /// <c>KSP_x64_Data/sharedassets9.assets</c> or it cannot be parsed; a biome failure alone leaves <see cref="Biomes"/> null.
    /// </summary>
    /// <param name="installRoot">The install root (the directory holding <c>KSP_x64_Data</c>).</param>
    /// <param name="log">Informational messages; null discards them.</param>
    /// <param name="warn">Warnings; null discards them.</param>
    /// <param name="onBiomeMapBound">Called per biome map as it is bound (the loading scene uses it for progress).</param>
    public static BodyElevationCatalog? Load(
        string installRoot,
        Action<string>? log = null,
        Action<string>? warn = null,
        Action<string, BiomeMapData>? onBiomeMapBound = null)
    {
        if (string.IsNullOrEmpty(installRoot))
            return null;

        var assetsPath = Path.Combine(installRoot, "KSP_x64_Data", "sharedassets9.assets");
        if (!File.Exists(assetsPath))
        {
            warn?.Invoke($"[Periapsis] sharedassets9.assets not found at: {assetsPath}");
            return null;
        }

        try
        {
            var data = SharedAssetBytes.Read(assetsPath);
            var sf = SerializedFile.Parse(data);
            var bindings = BodyHeightMapCatalog.ReadAll(sf);
            var decals = LaunchSiteDecalCatalog.ReadAll(sf);

            // Plan 347: terrain for the bodies with no height map, from the procedural modifiers under their terrain roots.
            IReadOnlyDictionary<int, ProceduralBodyTerrain> procedural = new Dictionary<int, ProceduralBodyTerrain>();
            try
            {
                var proceduralClock = System.Diagnostics.Stopwatch.StartNew();
                procedural = ProceduralTerrainReader.ReadMaplessBodies(sf);
                log?.Invoke($"[Periapsis] Procedural terrain: {procedural.Count} of 5 map-less bodies read in {proceduralClock.ElapsedMilliseconds} ms");
            }
            catch (Exception ex)
            {
                warn?.Invoke($"[Periapsis] Failed to read procedural terrain: {ex.Message}");
            }

            // Plan 210: the per-body biome maps live in the same file, so they are built here, once, beside the
            // elevation bindings, from the already-parsed container. The catalogue keeps each map as the packed
            // RGB bytes read from the file (about 200 MB across 15 maps), never expanded per texel.
            BiomeCatalogue? biomes = null;
            try
            {
                var biomeClock = System.Diagnostics.Stopwatch.StartNew();
                var managedBefore = GC.GetTotalMemory(false);
                biomes = BiomeCatalogue.Build(sf, onBiomeMapBound);
                biomeClock.Stop();
                log?.Invoke($"[Periapsis] Biome maps: {biomes.Bindings.Count} of 15 bound to bodies in {biomeClock.ElapsedMilliseconds} ms, " +
                            $"managed memory +{(GC.GetTotalMemory(false) - managedBefore) / (1024 * 1024)} MB");
            }
            catch (Exception ex)
            {
                warn?.Invoke($"[Periapsis] Failed to build biome catalogue: {ex.Message}");
            }

            // docs/14 §7.14.5: 11 of 11 corpus instances should resolve. Report the count against that denominator
            // rather than assume it silently (CLAUDE.md working agreements — numbers need a denominator).
            log?.Invoke($"[Periapsis] Elevation map bindings: {bindings.Count} of 11 expected resolved");
            log?.Invoke($"[Periapsis] Launch-site decal bindings: {decals.Count} resolved");
            return new BodyElevationCatalog(bindings, decals, biomes, procedural);
        }
        catch (Exception ex)
        {
            warn?.Invoke($"[Periapsis] Failed to build elevation map catalog: {ex.Message}");
            return null;
        }
    }
}
