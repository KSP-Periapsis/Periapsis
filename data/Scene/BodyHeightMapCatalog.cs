namespace Periapsis.Data.Scene;

/// <summary>
/// Resolves the docs/14 §7.14.5 `_Height` component: the PQS sub-component that binds a body to
/// its elevation map asset, plus the two stored scale doubles (A, B). Combining A, B and a texel
/// value into metres is algorithm, not extracted data (docs/14 §8 item 12) — see plan 006 §4 for
/// the independently-designed interpretation this project adopts. This reader only reports the
/// stored numbers.
/// </summary>
public static class BodyHeightMapCatalog
{
    /// <summary>`_Height` component scriptId (docs/14 §7.14.5). 11 instances in the corpus.</summary>
    public static readonly byte[] HeightComponentScriptId =
        CelestialBodyReader.ParseHex("BFD85A1B14BA642AC8849254D32466AF");

    /// <summary>
    /// Read every `_Height` binding in a SerializedFile. Corpus-wide this should yield 11 of 11
    /// instances resolving (docs/14 §7.14.5) — callers doing corpus validation should report the
    /// count against that denominator rather than assume it silently.
    /// </summary>
    public static IReadOnlyList<HeightBinding> ReadAll(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);

        var results = new List<HeightBinding>();

        foreach (var (obj, _) in sf.EnumerateByClassId(114)) // 114 = MonoBehaviour
        {
            if (!CelestialBodyReader.MatchesScript(sf, obj, HeightComponentScriptId))
                continue;

            long objStart = sf.GetObjectOffset(obj);
            long objEnd = objStart + obj.ByteSize;

            var binding = TryReadBinding(sf, objStart, objEnd);
            if (binding != null)
                results.Add(binding);
            else
                System.Diagnostics.Debug.WriteLine(
                    $"[BodyHeightMapCatalog] _Height instance at {objStart} did not resolve to a binding");
        }

        return results;
    }

    private static HeightBinding? TryReadBinding(SerializedFile sf, long objStart, long objEnd)
    {
        var mbBase = CelestialBodyReader.ParseMonoBehaviourBase(sf.RawBytes, objStart, objEnd);
        if (mbBase == null)
            return null;

        long customDataStart = mbBase.Value.CustomDataStart;

        // docs/14 §7.14.5: 60 bytes of own data (from customDataStart), consumed exactly.
        if (objEnd - customDataStart != 60)
            return null;

        // Shared 24-byte PQS sub-component header (docs/14 §7.14.1), relative to customDataStart:
        // +0 PPtr sphere (back-reference, not needed here), +12 flags, +16 enabled, +20 order.
        var r = new LittleEndianReader(sf.RawBytes, (int)customDataStart);
        r.Position += 12; // sphere PPtr
        r.Position += 4;  // flags
        int enabled = r.ReadInt32();
        r.Position += 4;  // order
        r.Position += 4;  // +24: always 0 on all 11 instances (docs/14 §7.14.5)

        if (enabled == 0)
            return null; // docs/14 §7.14.5 records `enabled` as 1 on all 11 corpus instances

        // +28: PPtr -> a docs/14 §7.13 map asset.
        int mapFileId = r.ReadInt32();
        long mapPathId = r.ReadInt64();

        if (mapFileId != 0)
        {
            // Cross-file reference — resolvable through AssetWorkspace (docs/14 §7.17).
            // docs/14 §7.14.5 reports 11 of 11 elevation bindings resolving in-file, so this
            // branch may never fire for elevation data.
            System.Diagnostics.Debug.WriteLine(
                $"[BodyHeightMapCatalog] _Height at {objStart} references another file (fileId={mapFileId}) — not resolvable yet");
            return null;
        }

        // The two doubles sit at +40/+48 relative to customDataStart, 4-byte- but not necessarily
        // 8-byte-aligned overall — read at a computed byte offset, never via a struct overlay.
        double a = BitConverter.ToDouble(sf.RawBytes, (int)(customDataStart + 40));
        double b = BitConverter.ToDouble(sf.RawBytes, (int)(customDataStart + 48));

        var map = ResolveMapAsset(sf, mapPathId);
        if (map == null)
            return null;

        return new HeightBinding(map, a, b);
    }

    /// <summary>
    /// Follow the `_Height` component's PPtr to its map asset by PathId, sidestepping the
    /// inner-name/m_Name divergence entirely (docs/14 §7.13.2's Duna trap).
    /// </summary>
    private static SceneMapAssetData? ResolveMapAsset(SerializedFile sf, long pathId)
    {
        foreach (var obj in sf.Objects)
        {
            if (obj.PathId != pathId)
                continue;
            if (!SceneMapAsset.IsMapAssetScript(sf, obj))
                return null; // resolves, but to something other than a §7.13 map asset

            long objStart = sf.GetObjectOffset(obj);
            long objEnd = objStart + obj.ByteSize;

            var mbBase = CelestialBodyReader.ParseMonoBehaviourBase(sf.RawBytes, objStart, objEnd);
            if (mbBase == null)
                return null;

            return SceneMapAsset.Parse(sf.RawBytes, mbBase.Value.CustomDataStart, objEnd, mbBase.Value.Name);
        }

        return null;
    }
}

/// <summary>
/// One resolved `_Height` binding: the elevation map plus this instance's stored A/B doubles.
/// A body may carry more than one binding — Vall stacks two, at different resolutions with
/// different A (docs/14 §7.14.5), which is the structural evidence that elevation sums over
/// a body's instances rather than being a single lookup.
/// </summary>
public sealed class HeightBinding
{
    public SceneMapAssetData Map { get; }

    /// <summary>Stored scale double. Dimensionally plausible as metres; not a decoded formula (docs/14 §8 item 12).</summary>
    public double A { get; }

    /// <summary>Stored offset double. Dimensionally plausible as metres; not a decoded formula (docs/14 §8 item 12).</summary>
    public double B { get; }

    public HeightBinding(SceneMapAssetData map, double a, double b)
    {
        Map = map;
        A = a;
        B = b;
    }

    public override string ToString() => $"{Map.Name}: A={A}, B={B}";
}
