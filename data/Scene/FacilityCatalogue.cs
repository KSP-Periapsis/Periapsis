// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// A facility's three upgrade-tier prefab references (docs/17 §5.1).
/// </summary>
public sealed class FacilityTierArray
{
    public (int FileId, long PathId) Tier1 { get; init; }
    public (int FileId, long PathId) Tier2 { get; init; }
    public (int FileId, long PathId) Tier3 { get; init; }
}

/// <summary>
/// One upgrade level of a facility as the facility component stores it (plan 417, docs/17 §5.4): a price and the list of stat keys the level's tooltip shows. The keys are
/// the bracketed tags of the stored tooltip text (<c>[CraftParts]</c>, <c>[CrewCount]</c>, ...); the numbers behind them are not in the component.
/// </summary>
/// <param name="Cost">The float stored with the level. <c>[P]</c>: the funds an upgrade to this level costs (level 1's is the base value, never charged).</param>
/// <param name="StatTags">The tooltip text as stored (tags and localisation keys, newline separated).</param>
public sealed record FacilityLevelInfo(double Cost, string StatTags)
{
    /// <summary>The bracketed keys of <see cref="StatTags"/> that are plain stat names (a <c>[#autoLOC_...]</c> label is not one), in order, e.g. <c>CraftParts</c>, <c>ActionGroups</c>.</summary>
    public IReadOnlyList<string> StatKeys
    {
        get
        {
            var keys = new List<string>();
            var text = StatTags;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] != '[')
                    continue;
                var end = text.IndexOf(']', i + 1);
                if (end < 0)
                    break;
                var key = text.Substring(i + 1, end - i - 1);
                if (key.Length > 0 && key[0] != '#')
                    keys.Add(key);
                i = end;
            }
            return keys;
        }
    }
}

/// <summary>
/// A facility node in the space-centre roster (docs/17 §5.3).
/// </summary>
public sealed class FacilityNode
{
    public string Name { get; init; } = "";

    /// <summary>
    /// Plan 417 (docs/17 §5.4): the upgrade levels the facility component stores after its id, one per tier (three for each of the nine buildings), or null for a node that has none
    /// (the connectors, and the flag pole and crawlerway, whose component has no price list).
    /// </summary>
    public IReadOnlyList<FacilityLevelInfo>? Levels { get; init; }
    public (float X, float Y, float Z) LocalPosition { get; init; }
    public SceneQuaternion LocalRotation { get; init; }
    public (float X, float Y, float Z) LocalScale { get; init; }
    public FacilityTierArray? Tiers { get; init; }
    public bool IsUpgradable { get; init; }

    /// <summary>
    /// The node's placement in the space-centre frame: its own transform composed with every ancestor
    /// below the prefab root (plan 223). Equal to <see cref="LocalPosition"/> for the facilities, which hang
    /// directly under the root; a paved connector hangs under <c>Grounds</c> (0, 24.8, 0) turned 90 degrees about y, so its
    /// <see cref="LocalPosition"/> alone is 24.8 m too low and its x/z are turned.
    /// </summary>
    public (float X, float Y, float Z) SitePosition { get; init; }
    public SceneQuaternion SiteRotation { get; init; }

    /// <summary>
    /// For the 8 paved connectors (docs/17 §5.1): references into the shared
    /// <c>grounds_3sided</c>/<c>grounds_4sided</c> pool (2 per connector, always the same name
    /// twice — 2 distinct instances of that name shared across all 8). Null for every other node.
    /// <para>CORRECTION (plan 223): this used to say the referenced objects' own transforms are the
    /// placement. They are not: the pool is shared by all 8 connectors, so those transforms are identical for
    /// every one of them (two prefab roots at fixed authoring positions, one 2.5 km off-site). The placement is
    /// the connector node's own <see cref="SitePosition"/>. See <see cref="PlacedConnectorRef"/>.</para>
    /// </summary>
    public IReadOnlyList<(int FileId, long PathId)>? ConnectorRefs { get; init; }

    /// <summary>
    /// The one connector piece that is drawn (plan 223): <c>ConnectorRefs[1]</c>, the <c>model_filler_*</c> variant.
    /// <c>ConnectorRefs[0]</c> is the <c>filler_apollo_*</c> alternative, whose child sits at the prefab origin, so
    /// on the node it would lie 2.5 m under the paved plateau. Both are prefab roots parked at authoring positions
    /// (the first at x = -2558 m); neither root's own transform is a placement, the node's is.
    /// Null when the node is not a connector.
    /// </summary>
    public (int FileId, long PathId)? PlacedConnectorRef =>
        ConnectorRefs is { Count: >= 2 } r ? r[1] : ConnectorRefs is { Count: 1 } one ? one[0] : null;
}

/// <summary>
/// The space-centre facility roster (docs/17 §5).
/// </summary>
public sealed class FacilityCatalogue
{
    public IReadOnlyList<FacilityNode> Nodes { get; init; } = Array.Empty<FacilityNode>();
    public int UpgradeComponentCount { get; init; }
    public int NonUpgradableComponentCount { get; init; }

    /// <summary>
    /// All tier-prefab PPtr references collected from the facility nodes (docs/17 §5.1).
    /// 9 facilities × 3 = 27 from 842C23C1, plus 6 from 1DA4B41F (FlagPole 3 + Crawlerway 3) = 33.
    /// </summary>
    public IReadOnlyList<(int FileId, long PathId)> TierPrefabRefs { get; init; } = Array.Empty<(int, long)>();

    /// <summary>
    /// Build the facility catalogue from a SerializedFile.
    /// </summary>
    public static FacilityCatalogue Build(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);

        int upgradeCount = 0;
        int nonUpgradableCount = 0;
        var nodes = new List<FacilityNode>();
        var tierRefs = new List<(int, long)>();
        var hierarchy = SceneHierarchy.Build(sf);

        var objectsByPathId = new Dictionary<long, ObjectEntry>();
        foreach (var o in sf.Objects) objectsByPathId[o.PathId] = o;

        foreach (var (obj, _) in sf.EnumerateByClassId(114))
        {
            bool isUpgrade = CelestialBodyReader.MatchesScript(sf, obj, FacilityScriptIds.FacilityUpgrade);
            bool isNonUpgradable = !isUpgrade && CelestialBodyReader.MatchesScript(sf, obj, FacilityScriptIds.NonUpgradableStructure);

            if (!isUpgrade && !isNonUpgradable) continue;

            if (isUpgrade) upgradeCount++;
            else nonUpgradableCount++;

            // Find the owning GameObject via the component→GameObject map
            var ownerGo = hierarchy.GetGameObjectOfComponent(obj.PathId);
            if (ownerGo == null) continue;

            // Find the Transform of the owning GameObject
            // We need the GameObject's pathId, which we get from the component map
            long goPathId = -1;
            foreach (var (tpid, t) in hierarchy.TransformsByPathId)
            {
                if (t.GameObject.FileId == 0)
                {
                    var tGo = hierarchy.GameObjectsByPathId.TryGetValue(t.GameObject.PathId, out var go) ? go : null;
                    if (tGo != null && tGo.Name == ownerGo.Name)
                    {
                        goPathId = t.GameObject.PathId;
                        break;
                    }
                }
            }

            var ownerTransform = goPathId >= 0 ? hierarchy.GetTransformOfGameObject(goPathId) : null;
            if (ownerTransform == null) continue;

            // Read the tier array from the MonoBehaviour payload
            var tierArray = ReadTierArray(sf, obj, objectsByPathId);
            if (tierArray != null)
            {
                tierRefs.Add(tierArray.Tier1);
                tierRefs.Add(tierArray.Tier2);
                tierRefs.Add(tierArray.Tier3);
            }

            // Non-upgradable nodes with no 3-tier match are the 8 paved connectors — read their
            // own 2-reference shape instead (docs/17 §5.1).
            IReadOnlyList<(int, long)>? connectorRefs = null;
            if (tierArray == null && isNonUpgradable)
                connectorRefs = ReadConnectorRefs(sf, obj, objectsByPathId);

            var (sitePos, siteRot) = ComposeToSite(hierarchy, ownerTransform);

            nodes.Add(new FacilityNode
            {
                SitePosition = sitePos,
                SiteRotation = siteRot,
                Name = ownerGo.Name,
                LocalPosition = ownerTransform.LocalPosition,
                LocalRotation = ownerTransform.LocalRotation,
                LocalScale = ownerTransform.LocalScale,
                Tiers = tierArray,
                Levels = isUpgrade ? ReadLevels(sf, obj) : null,
                IsUpgradable = isUpgrade,
                ConnectorRefs = connectorRefs,
            });
        }

        return new FacilityCatalogue
        {
            Nodes = nodes,
            UpgradeComponentCount = upgradeCount,
            NonUpgradableComponentCount = nonUpgradableCount,
            TierPrefabRefs = tierRefs,
        };
    }

    /// <summary>
    /// Find all tier-prefab scene roots by name pattern (docs/17 §5.2).
    /// Matches /(Level[0-9]+$|_lvl[0-9]+$)/ against scene-root GameObjects.
    /// </summary>
    public static IReadOnlyList<(long PathId, string Name)> FindTierPrefabsByName(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);
        var hierarchy = SceneHierarchy.Build(sf);
        var result = new List<(long, string)>();

        // Find root transforms (m_Father == {0,0})
        foreach (var (tpid, t) in hierarchy.TransformsByPathId)
        {
            if (t.Father.FileId != 0 || t.Father.PathId != 0) continue;

            var go = hierarchy.GameObjectsByPathId.TryGetValue(t.GameObject.PathId, out var g) ? g : null;
            if (go == null) continue;

            // Check name pattern: ends with LevelN or _lvlN
            var name = go.Name;
            if (MatchesTierPattern(name))
                result.Add((t.GameObject.PathId, name));
        }

        return result;
    }

    private static bool MatchesTierPattern(string name)
    {
        // Match /(Level[0-9]+$|_lvl[0-9]+$)/
        if (name.Length < 5) return false;

        // Check for "Level" suffix
        int levelIdx = name.LastIndexOf("Level", StringComparison.Ordinal);
        if (levelIdx >= 0 && levelIdx + 5 < name.Length)
        {
            bool allDigits = true;
            for (int i = levelIdx + 5; i < name.Length; i++)
                if (!char.IsDigit(name[i])) { allDigits = false; break; }
            if (allDigits && levelIdx + 5 < name.Length) return true;
        }

        // Check for "_lvl" suffix
        int lvlIdx = name.LastIndexOf("_lvl", StringComparison.Ordinal);
        if (lvlIdx >= 0 && lvlIdx + 4 < name.Length)
        {
            bool allDigits = true;
            for (int i = lvlIdx + 4; i < name.Length; i++)
                if (!char.IsDigit(name[i])) { allDigits = false; break; }
            if (allDigits && lvlIdx + 4 < name.Length) return true;
        }

        return false;
    }

    /// <summary>
    /// Locate the three tier-prefab <c>PPtr&lt;GameObject&gt;</c> references inside a facility
    /// roster component's custom data, by <b>oracle scan</b> rather than a fixed byte offset.
    ///
    /// <para>The naive fixed-offset read (three PPtrs starting immediately at
    /// <c>CustomDataStart</c>) is wrong: every instance's custom data actually opens with an
    /// aligned identifier string (e.g. <c>"SpaceCenter/VehicleAssemblyBuilding"</c>), then two
    /// int32 scalars, then a second aligned string of localization tags (e.g.
    /// <c>"[#autoLOC_6002236] [CrewCount] ..."</c>) — confirmed by hex dump against the reference
    /// install: the fixed-offset read was consuming the leading string's own length prefix as
    /// <c>m_FileID</c> and the string's first 8 ASCII bytes as <c>m_PathID</c>, which is why every
    /// instance produced the identical (wrong) PathID — the bytes of the shared "SpaceCente" prefix
    /// reinterpreted as an int64. The gap between successive tier PPtrs also varies per instance
    /// (each tier entry carries its own variously-sized trailing string, likely a per-tier
    /// upgrade description), so no fixed stride exists either.</para>
    ///
    /// <para>The oracle that replaces both assumptions: scan every 4-byte-aligned position in the
    /// custom data for a PPtr whose <c>m_FileID == 0</c> and whose <c>m_PathID</c> resolves, in the
    /// same file, to a <c>classId == 1</c> (<c>GameObject</c>) object whose name matches the
    /// tier-prefab pattern <see cref="MatchesTierPattern"/> already validated by
    /// <see cref="FindTierPrefabsByName"/> (docs/17 §5.2). Verified against the reference install:
    /// every one of the 9 upgradable facilities plus <c>FlagPole</c>/<c>Crawlerway</c> yields
    /// exactly three matches, in ascending offset order, reproducing docs/17 §5.1's table exactly
    /// (e.g. <c>VehicleAssemblyBuilding</c> → <c>VABLevel1</c>, <c>VABLevel2</c>, <c>VABLevel4</c>,
    /// matching the table's own tier-index gap). The eight paved connectors correctly yield zero
    /// matches — their own two references point at the shared <c>grounds_3sided</c>/
    /// <c>grounds_4sided</c> pool, which is not <c>Level</c>/<c>_lvl</c>-named and is a different
    /// shape this type does not model.</para>
    /// </summary>
    private static FacilityTierArray? ReadTierArray(SerializedFile sf, ObjectEntry obj, Dictionary<long, ObjectEntry> objectsByPathId)
    {
        var objBytes = sf.ReadObjectBytes(obj);
        var mbBase = CelestialBodyReader.ParseMonoBehaviourBase(objBytes, 0, objBytes.Length);
        if (mbBase == null) return null;

        var found = new List<(int FileId, long PathId)>();
        int limit = objBytes.Length - 12;
        for (int pos = mbBase.Value.CustomDataStart; pos + 4 <= limit && found.Count < 3; pos += 4)
        {
            int fileId = BitConverter.ToInt32(objBytes, pos);
            if (fileId != 0) continue; // tier prefabs are always in-file (docs/17 §5.1)

            long pathId = BitConverter.ToInt64(objBytes, pos + 4);
            if (pathId == 0) continue;
            if (!objectsByPathId.TryGetValue(pathId, out var targetObj)) continue;
            int classId = targetObj.TypeId >= 0 && targetObj.TypeId < sf.Types.Count ? sf.Types[targetObj.TypeId].ClassId : -1;
            if (classId != 1) continue;

            var go = SceneGameObject.Parse(sf.ReadObjectBytes(targetObj));
            if (!MatchesTierPattern(go.Name)) continue;

            found.Add((fileId, pathId));
        }

        return found.Count == 3
            ? new FacilityTierArray { Tier1 = found[0], Tier2 = found[1], Tier3 = found[2] }
            : null;
    }

    /// <summary>
    /// Plan 417 (docs/17 §5.4): the per-level records of a facility component. The custom data is an aligned id string (<c>SpaceCenter/AstronautComplex</c>), the int32s 1 and the level
    /// count (3), then one record per level: a float32, three zero int32s, an aligned tooltip string, and a tail of fixed words and prefab references of varying length. The tail is not
    /// decoded; the next record is found by the same shape (three zeros, then a string that opens with a bracket). Null when the data does not have that shape or does not hold the
    /// stated number of levels, so a damaged component reads as "no levels" and not as wrong prices.
    /// </summary>
    internal static IReadOnlyList<FacilityLevelInfo>? ReadLevels(SerializedFile sf, ObjectEntry obj)
    {
        var bytes = sf.ReadObjectBytes(obj);
        var mb = CelestialBodyReader.ParseMonoBehaviourBase(bytes, 0, bytes.Length);
        if (mb == null)
            return null;
        var pos = mb.Value.CustomDataStart;
        if (!TryReadString(bytes, ref pos, out var id) || !id.StartsWith("SpaceCenter/", StringComparison.Ordinal))
            return null;
        if (pos + 8 > bytes.Length)
            return null;
        var count = BitConverter.ToInt32(bytes, pos + 4);
        pos += 8;
        if (count < 1 || count > 8)
            return null;
        var levels = new List<FacilityLevelInfo>(count);
        for (var level = 0; level < count; level++)
        {
            if (pos + 20 > bytes.Length)
                return null;
            var cost = BitConverter.ToSingle(bytes, pos);
            if (BitConverter.ToInt32(bytes, pos + 4) != 0 || BitConverter.ToInt32(bytes, pos + 8) != 0 || BitConverter.ToInt32(bytes, pos + 12) != 0)
                return null;
            var textPos = pos + 16;
            if (!TryReadString(bytes, ref textPos, out var tags))
                return null;
            levels.Add(new FacilityLevelInfo(cost, tags));
            if (level == count - 1)
                break;
            // The next record: scan forward for the same opening shape.
            var next = -1;
            for (var p = textPos + 8; p + 24 <= bytes.Length && p < textPos + 8 + 200; p += 4)
            {
                if (BitConverter.ToInt32(bytes, p + 4) != 0 || BitConverter.ToInt32(bytes, p + 8) != 0 || BitConverter.ToInt32(bytes, p + 12) != 0)
                    continue;
                var length = BitConverter.ToInt32(bytes, p + 16);
                if (length < 3 || length > 400 || p + 20 + length > bytes.Length)
                    continue;
                if (bytes[p + 20] == (byte)'[' || bytes[p + 20] == (byte)'#')
                {
                    next = p;
                    break;
                }
            }
            if (next < 0)
                return null;
            pos = next;
        }
        return levels;
    }

    private static bool TryReadString(byte[] bytes, ref int pos, out string text)
    {
        text = "";
        if (pos + 4 > bytes.Length)
            return false;
        var length = BitConverter.ToInt32(bytes, pos);
        if (length < 0 || length > 1024 || pos + 4 + length > bytes.Length)
            return false;
        text = System.Text.Encoding.ASCII.GetString(bytes, pos + 4, length);
        pos += 4 + ((length + 3) & ~3);
        return true;
    }

    /// <summary>Compose a node's transform with its ancestors, excluding the root-most one (the prefab root, identity).</summary>
    private static ((float X, float Y, float Z), SceneQuaternion) ComposeToSite(SceneHierarchy hierarchy, SceneTransform node)
    {
        var pos = node.LocalPosition;
        var rot = node.LocalRotation;
        var t = node;
        for (int guard = 0; guard < 32 && t.Father.PathId != 0; guard++)
        {
            if (!hierarchy.TransformsByPathId.TryGetValue(t.Father.PathId, out var parent)) break;
            if (parent.Father.PathId == 0) break; // the prefab root is the frame itself
            (pos, rot) = TransformCompose.Apply(parent.LocalPosition, parent.LocalRotation, parent.LocalScale, pos, rot);
            t = parent;
        }
        return (pos, rot);
    }

    /// <summary>
    /// Locate the 2 <c>PPtr&lt;GameObject&gt;</c> references a paved connector holds into the
    /// shared <c>grounds_3sided</c>/<c>grounds_4sided</c> pool (docs/17 §5.1), by the same
    /// oracle scan as <see cref="ReadTierArray"/> but without the tier-name-pattern filter — a
    /// connector's own references are always exactly 2 same-named-as-each-other GameObjects, not
    /// <c>Level</c>/<c>_lvl</c>-suffixed. Verified against the reference install: all 8 connectors
    /// yield exactly 2, at custom-data offsets +72/+128 (a fixed stride here, unlike the tiered
    /// roster's variable one — this component's layout has no per-entry trailing string).
    /// </summary>
    private static IReadOnlyList<(int, long)>? ReadConnectorRefs(SerializedFile sf, ObjectEntry obj, Dictionary<long, ObjectEntry> objectsByPathId)
    {
        var objBytes = sf.ReadObjectBytes(obj);
        var mbBase = CelestialBodyReader.ParseMonoBehaviourBase(objBytes, 0, objBytes.Length);
        if (mbBase == null) return null;

        var found = new List<(int, long)>();
        int limit = objBytes.Length - 12;
        for (int pos = mbBase.Value.CustomDataStart; pos + 4 <= limit; pos += 4)
        {
            int fileId = BitConverter.ToInt32(objBytes, pos);
            if (fileId != 0) continue;
            long pathId = BitConverter.ToInt64(objBytes, pos + 4);
            if (pathId == 0) continue;
            if (!objectsByPathId.TryGetValue(pathId, out var targetObj)) continue;
            int classId = targetObj.TypeId >= 0 && targetObj.TypeId < sf.Types.Count ? sf.Types[targetObj.TypeId].ClassId : -1;
            if (classId != 1) continue;
            found.Add((fileId, pathId));
        }

        return found.Count > 0 ? found : null;
    }
}
