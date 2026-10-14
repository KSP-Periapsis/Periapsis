// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// A static surface object placement (docs/17 §3.1).
/// The 0C1973EC component stores a float32 direction vector near the end of its payload.
/// </summary>
public sealed class SceneStaticObjectPlacement
{
    /// <summary>The owning GameObject's name.</summary>
    public string Name { get; init; } = "";

    /// <summary>The direction vector (float32 × 3), if found.</summary>
    public (float X, float Y, float Z)? DirectionVector { get; init; }

    /// <summary>The offset from the object's end where the vector was found (typically −256).</summary>
    public int? VectorOffsetFromEnd { get; init; }

    /// <summary>The total custom data length of this component instance.</summary>
    public int CustomDataLength { get; init; }

    /// <summary>
    /// Find all 0C1973EC instances in a SerializedFile and attempt to read their direction vectors.
    /// The vector is located at customLen − 256 from the start of the custom data (docs/17 §3.1).
    /// </summary>
    public static IReadOnlyList<SceneStaticObjectPlacement> ReadAll(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);
        var hierarchy = SceneHierarchy.Build(sf);
        var result = new List<SceneStaticObjectPlacement>();

        foreach (var (obj, _) in sf.EnumerateByClassId(114))
        {
            if (!CelestialBodyReader.MatchesScript(sf, obj, FacilityScriptIds.StaticObjectPlacement))
                continue;

            var objBytes = sf.ReadObjectBytes(obj);
            var mbBase = CelestialBodyReader.ParseMonoBehaviourBase(objBytes, 0, objBytes.Length);
            if (mbBase == null) continue;

            var ownerGo = hierarchy.GetGameObjectOfComponent(obj.PathId);
            string name = ownerGo?.Name ?? "";

            int customStart = mbBase.Value.CustomDataStart;
            int customLen = objBytes.Length - customStart;

            // Try to read the direction vector at customLen − 256
            (float X, float Y, float Z)? direction = null;
            int? vectorOffset = null;

            if (customLen >= 256 + 12)
            {
                int vectorPos = customStart + customLen - 256;
                if (vectorPos + 12 <= objBytes.Length)
                {
                    var le = new LittleEndianReader(objBytes, vectorPos);
                    float x = le.ReadFloat();
                    float y = le.ReadFloat();
                    float z = le.ReadFloat();

                    // Validate: the vector's magnitude should land in the planetary-radius band docs/17
                    // §3.1 uses as its oracle (1e4 to 1e7 metres) — this is a surface *position*, not a
                    // unit direction. KSC's own vector, (157000, -1000, -570000), has magnitude 591,227.5.
                    float mag = (float)System.Math.Sqrt(x * x + y * y + z * z);
                    if (mag >= 1e4f && mag <= 1e7f)
                    {
                        direction = (x, y, z);
                        vectorOffset = -(objBytes.Length - vectorPos);
                    }
                }
            }

            result.Add(new SceneStaticObjectPlacement
            {
                Name = name,
                DirectionVector = direction,
                VectorOffsetFromEnd = vectorOffset,
                CustomDataLength = customLen,
            });
        }

        return result;
    }
}
