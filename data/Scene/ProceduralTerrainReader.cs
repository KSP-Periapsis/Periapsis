// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Data.Scene;

/// <summary>
/// Plan 347: reads the procedural surface modifiers that hang under each body's terrain root in
/// <c>sharedassets9.assets</c> (<c>docs/14</c> §7.23). The terrain root is the PQS-scriptId object (§7.6)
/// whose GameObject is named after the body; every modifier is a <c>MonoBehaviour</c> on a descendant
/// GameObject and starts with the shared 24-byte header (§7.14.1: +12 flags, +16 enabled, +20 order).
/// Byte layouts below are <c>[C]</c> (value ranges, exact byte consumption and cross-body consistency,
/// §7.23); the meaning of each field is <c>[P]</c> and the noise function itself is not in the data.
/// </summary>
public static class ProceduralTerrainReader
{
    /// <summary>The terrain-root (PQS) component, <c>docs/14</c> §7.6.</summary>
    public static readonly byte[] PqsScriptId = CelestialBodyReader.ParseHex("27D4F45C3AD0190BC3F3190912BC1215");

    /// <summary>64 bytes: <c>[+28 int seed][+32 d amplitude][+40 d octaves][+48 d persistence][+56 d frequency]</c> (12 instances).</summary>
    public static readonly byte[] RollingNoiseScriptId = CelestialBodyReader.ParseHex("085CCAA0242352BE9D45EC90D6384997");

    /// <summary>Same 64-byte layout as <see cref="RollingNoiseScriptId"/> (7 instances; the "fine detail" sibling).</summary>
    public static readonly byte[] RollingNoiseSiblingScriptId = CelestialBodyReader.ParseHex("F3AF0E07E2052CF50E59846AFB085570");

    /// <summary>60 bytes: <c>[+32 f amplitude][+36 int seed][+40 f frequency][+44 f lacunarity][+48 f persistence][+52 int octaves]</c> (8 instances).</summary>
    public static readonly byte[] OctaveNoiseScriptId = CelestialBodyReader.ParseHex("567D219FC038F4B5E314B7FDB51DC2E3");

    /// <summary>36 bytes: <c>[+28 d metres]</c>; one instance, on body 16 (<c>docs/14</c> §7.23.4).</summary>
    public static readonly byte[] OffsetScriptId = CelestialBodyReader.ParseHex("DAF1E02918815807C9919BAAA69375F5");

    /// <summary>700 bytes, one instance, on body 7 (<c>docs/14</c> §7.23.5).</summary>
    public static readonly byte[] PlanetScriptId = CelestialBodyReader.ParseHex("BDC90123C2720FBF4C8872169B17497A");

    /// <summary>
    /// Procedural terrain for every body whose terrain root carries at least one modifier this reader
    /// understands and that has <b>no stored height map</b> (<see cref="BodyElevationSampler.BodyMapNames"/>).
    /// Keyed by body id. Corpus-wide this is ids 4, 7, 9, 15 and 16 (5 of the 15 solid bodies).
    /// </summary>
    public static IReadOnlyDictionary<int, ProceduralBodyTerrain> ReadMaplessBodies(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);
        var all = ReadAll(sf);
        var result = new Dictionary<int, ProceduralBodyTerrain>();
        foreach (var (id, terrain) in all)
        {
            if (!BodyElevationSampler.BodyMapNames.ContainsKey(id))
                result[id] = terrain;
        }
        return result;
    }

    /// <summary>The recognised modifiers of every body (also those that have a height map). Keyed by body id.</summary>
    public static IReadOnlyDictionary<int, ProceduralBodyTerrain> ReadAll(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);

        var byPathId = new Dictionary<long, ObjectEntry>(sf.Objects.Count);
        foreach (var o in sf.Objects)
            byPathId[o.PathId] = o;

        // GameObject pathId -> its Transform pathId, for the downward walk. Transforms are parsed on demand.
        var transformOfGo = new Dictionary<long, long>();
        foreach (var (obj, _) in sf.EnumerateByClassId(4))
        {
            var t = SceneTransform.Parse(sf.ReadObjectBytes(obj));
            if (t.GameObject.FileId == 0 && t.GameObject.PathId != 0)
                transformOfGo[t.GameObject.PathId] = obj.PathId;
        }

        var result = new Dictionary<int, ProceduralBodyTerrain>();
        foreach (var (obj, _) in sf.EnumerateByClassId(114))
        {
            if (!CelestialBodyReader.MatchesScript(sf, obj, PqsScriptId))
                continue;
            var mb = CelestialBodyReader.ParseMonoBehaviourBase(sf.RawBytes, sf.GetObjectOffset(obj), sf.GetObjectOffset(obj) + obj.ByteSize);
            if (mb == null || mb.Value.GameObjectFileId != 0 || !byPathId.TryGetValue(mb.Value.GameObjectPathId, out var goObj))
                continue;
            var rootGo = SceneGameObject.Parse(sf.ReadObjectBytes(goObj));
            if (!StockBodyConfigGenerator.BodyIdByName.TryGetValue(rootGo.Name, out var bodyId))
                continue; // the three "<Body>Ocean" roots are named otherwise and carry no height modifiers

            var terms = new List<ProceduralHeightTerm>();
            Walk(sf, byPathId, transformOfGo, mb.Value.GameObjectPathId, terms);
            if (terms.Count > 0)
                result[bodyId] = new ProceduralBodyTerrain(bodyId, terms);
        }
        return result;
    }

    private static void Walk(
        SerializedFile sf, Dictionary<long, ObjectEntry> byPathId, Dictionary<long, long> transformOfGo,
        long rootGoPathId, List<ProceduralHeightTerm> terms)
    {
        if (!transformOfGo.TryGetValue(rootGoPathId, out var rootTransform))
            return;
        var stack = new Stack<long>();
        stack.Push(rootTransform);
        var seen = new HashSet<long>();
        while (stack.Count > 0)
        {
            var tp = stack.Pop();
            if (!seen.Add(tp) || !byPathId.TryGetValue(tp, out var tObj))
                continue;
            var t = SceneTransform.Parse(sf.ReadObjectBytes(tObj));
            foreach (var (fid, pid) in t.Children)
                if (fid == 0) stack.Push(pid);
            if (t.GameObject.FileId != 0 || t.GameObject.PathId == rootGoPathId || !byPathId.TryGetValue(t.GameObject.PathId, out var goObj))
                continue;
            var go = SceneGameObject.Parse(sf.ReadObjectBytes(goObj));
            foreach (var (cfid, cpid) in go.Components)
            {
                if (cfid != 0 || !byPathId.TryGetValue(cpid, out var comp) || comp.TypeId < 0 || comp.TypeId >= sf.Types.Count)
                    continue;
                var type = sf.Types[comp.TypeId];
                if (type.ClassId != 114 || type.ScriptId == null)
                    continue;
                var term = TryReadTerm(sf, comp, type.ScriptId);
                if (term != null)
                    terms.Add(term);
            }
        }
    }

    private static ProceduralHeightTerm? TryReadTerm(SerializedFile sf, ObjectEntry comp, byte[] scriptId)
    {
        bool rolling = scriptId.AsSpan().SequenceEqual(RollingNoiseScriptId) || scriptId.AsSpan().SequenceEqual(RollingNoiseSiblingScriptId);
        bool octave = scriptId.AsSpan().SequenceEqual(OctaveNoiseScriptId);
        bool offset = scriptId.AsSpan().SequenceEqual(OffsetScriptId);
        bool planet = scriptId.AsSpan().SequenceEqual(PlanetScriptId);
        if (!rolling && !octave && !offset && !planet)
            return null;

        long start = sf.GetObjectOffset(comp), end = start + comp.ByteSize;
        var mb = CelestialBodyReader.ParseMonoBehaviourBase(sf.RawBytes, start, end);
        if (mb == null)
            return null;
        var b = sf.RawBytes;
        int cs = mb.Value.CustomDataStart;
        int len = (int)(end - cs);
        if (len < 24)
            return null;
        int enabled = BitConverter.ToInt32(b, cs + 16);
        int order = BitConverter.ToInt32(b, cs + 20);
        if (enabled != 1)
            return null;

        if (rolling && len == 64)
            return new RollingNoiseTerm(order, BitConverter.ToInt32(b, cs + 28), D(b, cs + 32), D(b, cs + 40), D(b, cs + 48), D(b, cs + 56));
        if (octave && len == 60)
            return new OctaveNoiseTerm(order, BitConverter.ToInt32(b, cs + 36), BitConverter.ToSingle(b, cs + 32), BitConverter.ToInt32(b, cs + 52),
                BitConverter.ToSingle(b, cs + 48), BitConverter.ToSingle(b, cs + 44), BitConverter.ToSingle(b, cs + 40));
        if (offset && len == 36)
            return new OffsetTerm(order, D(b, cs + 28));
        if (planet && len == 700)
        {
            // Fixed offsets of the single instance (docs/14 §7.23.5): seed +28, amplitude +32; the noise parameters
            // this project's shape uses are the stored doubles at +156/+132 (broad), +124/+100 (rugged), +180/+164 (detail).
            return new PlanetNoiseTerm(order, BitConverter.ToInt32(b, cs + 28), D(b, cs + 32),
                broadFrequency: D(b, cs + 156), broadPersistence: D(b, cs + 132),
                ruggedFrequency: D(b, cs + 124), ruggedPersistence: D(b, cs + 100),
                detailFrequency: D(b, cs + 180), detailPersistence: D(b, cs + 164));
        }
        return null;
    }

    private static double D(byte[] b, int offset) => BitConverter.ToDouble(b, offset);
}
