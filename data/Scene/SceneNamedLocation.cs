// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// A named surface location (docs/17 §2.3).
/// The 6A102EB8 component carries two aligned strings: a display name and a localization key.
/// </summary>
public sealed class SceneNamedLocation
{
    /// <summary>The owning GameObject's name.</summary>
    public string GameObjectName { get; init; } = "";

    /// <summary>The owning GameObject's pathId in the file (commnet step 02: pairs a name with a placed record of the same object).</summary>
    public long GameObjectPathId { get; init; }

    /// <summary>The display name string from the component payload.</summary>
    public string DisplayName { get; init; } = "";

    /// <summary>The localization key string from the component payload.</summary>
    public string LocalizationKey { get; init; } = "";

    /// <summary>
    /// Find all 6A102EB8 instances in a SerializedFile and read their display names.
    /// </summary>
    public static IReadOnlyList<SceneNamedLocation> ReadAll(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);
        var hierarchy = SceneHierarchy.Build(sf);
        var result = new List<SceneNamedLocation>();

        foreach (var (obj, _) in sf.EnumerateByClassId(114))
        {
            if (!CelestialBodyReader.MatchesScript(sf, obj, FacilityScriptIds.NamedLocation))
                continue;

            var objBytes = sf.ReadObjectBytes(obj);
            var mbBase = CelestialBodyReader.ParseMonoBehaviourBase(objBytes, 0, objBytes.Length);
            if (mbBase == null) continue;

            var ownerGo = hierarchy.GetGameObjectOfComponent(obj.PathId);
            string goName = ownerGo?.Name ?? "";

            // Read the two aligned strings after the MonoBehaviour base
            int pos = mbBase.Value.CustomDataStart;
            string displayName = "";
            string locKey = "";

            if (pos < objBytes.Length)
            {
                var le = new LittleEndianReader(objBytes, pos);
                try
                {
                    displayName = le.ReadAlignedString(objBytes.Length);
                    locKey = le.ReadAlignedString(objBytes.Length);
                }
                catch
                {
                    // If reading fails, leave strings empty
                }
            }

            result.Add(new SceneNamedLocation
            {
                GameObjectName = goName,
                GameObjectPathId = hierarchy.GetGameObjectPathIdOfComponent(obj.PathId) ?? 0,
                DisplayName = displayName,
                LocalizationKey = locKey,
            });
        }

        return result;
    }
}
