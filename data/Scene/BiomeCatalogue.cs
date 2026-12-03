// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Geometry;

namespace Periapsis.Data.Scene;

/// <summary>One biome map bound to its body through the body component's PPtr (docs/14 §7.22.2).</summary>
/// <param name="BodyName">The body's internal name (data literal; the misspelt one is normalised).</param>
/// <param name="BodyId">Id from <see cref="StockBodyConfigGenerator.BodyIdByName"/>, or -1 for a body it does not know.</param>
/// <param name="Map">The map the body's PPtr resolved to.</param>
/// <param name="PPtrOffsetFromObjectEnd">Bytes from the end of the body object back to the PPtr's start.</param>
public sealed record BiomeBinding(string BodyName, int BodyId, BiomeMapData Map, int PPtrOffsetFromObjectEnd);

/// <summary>The biome at a point: the attribute and the map it came from.</summary>
public readonly record struct BiomeSample(BiomeMapData Map, int AttributeIndex)
{
    public BiomeAttribute Attribute => Map.Attributes[AttributeIndex];
    public string Name => Attribute.Name;
    public string Key => Attribute.Key;
    public string DisplayKey => Attribute.DisplayKey;
}

/// <summary>
/// Every body's biome map, bound by the PPtr in the body's component and never by <c>m_Name</c> (docs/14 §7.22.2).
/// Built once at load next to the elevation sampler; the payloads stay the packed bytes read from the file.
/// </summary>
public sealed class BiomeCatalogue
{
    private readonly Dictionary<int, BiomeBinding> _byBodyId = new();
    private readonly List<BiomeBinding> _bindings = new();

    /// <summary>Every binding, in file order. 15 of 15 in the corpus.</summary>
    public IReadOnlyList<BiomeBinding> Bindings => _bindings;

    /// <summary>The maps in the file that no body referenced (0 in the corpus).</summary>
    public int UnboundMapCount { get; private set; }

    /// <summary>Maps read from the file, bound or not (15 in the corpus).</summary>
    public int MapCount { get; private set; }

    /// <summary>
    /// Build the catalogue. <paramref name="onMapBound"/>, when given, is called once per bound map (body name, map) as
    /// the binding is made, on the calling thread, so a loading screen can show the maps as they are read.
    /// </summary>
    public static BiomeCatalogue Build(SerializedFile sf, Action<string, BiomeMapData>? onMapBound = null)
    {
        Guard.ThrowIfNull(sf);
        var maps = BiomeMapAsset.ReadAll(sf);
        var byPath = new Dictionary<long, BiomeMapData>();
        foreach (var m in maps)
            byPath[m.PathId] = m;

        var catalogue = new BiomeCatalogue { MapCount = maps.Count };
        var bound = new HashSet<long>();

        foreach (var body in CelestialBodyReader.EnumerateBodyObjects(sf))
        {
            // PPtr<biome map>: int32 fileId (0, same file) + int64 pathId, 4-aligned from customDataStart.
            var raw = sf.RawBytes;
            for (long p = body.CustomDataStart; p + 12 <= body.ObjectEnd; p += 4)
            {
                if (BitConverter.ToInt32(raw, (int)p) != 0)
                    continue;
                long pathId = BitConverter.ToInt64(raw, (int)p + 4);
                if (!byPath.TryGetValue(pathId, out var map))
                    continue;

                var name = body.Name == "Eloo" ? "Eeloo" : body.Name; // docs/14 §7.6 misspelling
                var id = StockBodyConfigGenerator.BodyIdByName.TryGetValue(name, out var known) ? known : -1;
                var binding = new BiomeBinding(name, id, map, (int)(body.ObjectEnd - p));
                catalogue._bindings.Add(binding);
                if (id >= 0)
                    catalogue._byBodyId[id] = binding;
                bound.Add(pathId);
                onMapBound?.Invoke(name, map);
                break;
            }
        }

        catalogue.UnboundMapCount = maps.Count - bound.Count;
        return catalogue;
    }

    /// <summary>The map bound to a body id; false for a body with no surface map.</summary>
    public bool TryGetMap(int bodyId, out BiomeMapData map)
    {
        if (_byBodyId.TryGetValue(bodyId, out var b))
        {
            map = b.Map;
            return true;
        }
        map = null!;
        return false;
    }

    /// <summary>
    /// The biome at an elevation-convention latitude/longitude (radians): the nearest texel of the shared
    /// <see cref="EquirectMap"/> mapping, so it is the texel the body's elevation map uses. Null for a body with
    /// no map or a texel matching no attribute.
    /// </summary>
    public BiomeSample? Lookup(int bodyId, double latitudeRadians, double longitudeRadians)
    {
        if (!_byBodyId.TryGetValue(bodyId, out var b))
            return null;
        var map = b.Map;
        var (x, y) = EquirectMap.NearestTexel(latitudeRadians, longitudeRadians, map.Width, map.Height);
        int index = map.AttributeIndexAtTexel(x, y);
        return index < 0 ? null : new BiomeSample(map, index);
    }

    /// <summary>The biome at a point with its blend weights (plan 343): <see cref="BiomeBlend.Sample"/> over the body's map. Null for a body with no map.</summary>
    public BiomeBlendSample? LookupBlend(int bodyId, double latitudeRadians, double longitudeRadians) =>
        _byBodyId.TryGetValue(bodyId, out var b) ? BiomeBlend.Sample(b.Map, latitudeRadians, longitudeRadians) : null;

    /// <summary>A catalogue over hand-built maps, keyed by body id (tests, and callers that already hold maps).</summary>
    public static BiomeCatalogue FromMaps(IEnumerable<(int BodyId, string BodyName, BiomeMapData Map)> maps)
    {
        var c = new BiomeCatalogue();
        foreach (var (id, name, map) in maps)
        {
            var b = new BiomeBinding(name, id, map, 0);
            c._bindings.Add(b);
            c._byBodyId[id] = b;
        }
        c.MapCount = c._bindings.Count;
        return c;
    }

    /// <summary>Plan 1645: this catalogue's bindings plus <paramref name="maps"/> (a planet pack's bodies); a body in both takes the added map.</summary>
    public BiomeCatalogue With(IEnumerable<(int BodyId, string BodyName, BiomeMapData Map)> maps)
    {
        var c = new BiomeCatalogue { UnboundMapCount = UnboundMapCount };
        foreach (var b in _bindings)
        {
            c._bindings.Add(b);
            if (b.BodyId >= 0)
                c._byBodyId[b.BodyId] = b;
        }
        foreach (var (id, name, map) in maps)
        {
            var b = new BiomeBinding(name, id, map, 0);
            c._bindings.Add(b);
            c._byBodyId[id] = b;
        }
        c.MapCount = MapCount + (c._bindings.Count - _bindings.Count);
        return c;
    }
}
