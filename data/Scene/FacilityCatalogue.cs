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
/// A facility node in the space-centre roster (docs/17 §5.3).
/// </summary>
public sealed class FacilityNode
{
    public string Name { get; init; } = "";
    public (float X, float Y, float Z) LocalPosition { get; init; }
    public SceneQuaternion LocalRotation { get; init; }
    public (float X, float Y, float Z) LocalScale { get; init; }
    public FacilityTierArray? Tiers { get; init; }
    public bool IsUpgradable { get; init; }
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
            var tierArray = ReadTierArray(sf, obj);
            if (tierArray != null)
            {
                tierRefs.Add(tierArray.Tier1);
                tierRefs.Add(tierArray.Tier2);
                tierRefs.Add(tierArray.Tier3);
            }

            nodes.Add(new FacilityNode
            {
                Name = ownerGo.Name,
                LocalPosition = ownerTransform.LocalPosition,
                LocalRotation = ownerTransform.LocalRotation,
                LocalScale = ownerTransform.LocalScale,
                Tiers = tierArray,
                IsUpgradable = isUpgrade,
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

    private static FacilityTierArray? ReadTierArray(SerializedFile sf, ObjectEntry obj)
    {
        var objBytes = sf.ReadObjectBytes(obj);
        var mbBase = CelestialBodyReader.ParseMonoBehaviourBase(objBytes, 0, objBytes.Length);
        if (mbBase == null) return null;

        int pos = mbBase.Value.CustomDataStart;
        if (pos + 36 > objBytes.Length) return null;

        var le = new LittleEndianReader(objBytes, pos);

        int t1FileId = le.ReadInt32(); long t1PathId = le.ReadInt64();
        int t2FileId = le.ReadInt32(); long t2PathId = le.ReadInt64();
        int t3FileId = le.ReadInt32(); long t3PathId = le.ReadInt64();

        return new FacilityTierArray
        {
            Tier1 = (t1FileId, t1PathId),
            Tier2 = (t2FileId, t2PathId),
            Tier3 = (t3FileId, t3PathId),
        };
    }
}
