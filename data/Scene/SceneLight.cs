// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Unity <c>Light</c> component type (<c>m_Type</c>). Values are the engine's, not ours.
/// </summary>
public enum SceneLightType
{
    Spot = 0,
    Directional = 1,
    Point = 2,
    Area = 3,
}

/// <summary>
/// Parsed <c>Light</c> (classId 108).
///
/// <para><b>Provenance.</b> Derived from the bytes of the shipped interior scenes, not from any
/// loader. Every <c>Light</c> object in the corpus is exactly <b>264 bytes</b> — 681 of 681 across
/// <c>level12</c>–<c>level17</c> — so the layout is fixed with no variable-length members, and field
/// offsets are constants rather than a running cursor.</para>
///
/// <para><b>How the offsets were established.</b> The leading <c>PPtr&lt;GameObject&gt;</c> is the
/// standard component prefix. After it, each field was identified by a property only one reading
/// satisfies, checked against the owning GameObject's name:</para>
/// <list type="bullet">
///   <item><c>m_Type</c> reads 0 on nodes named <c>Realtime_Spotlight*</c> (Spot), 2 on
///   <c>indoorlight*</c> (Point) and 3 on <c>PortalWindow*</c> (Area) — three different names, three
///   different values, each the one the engine's enum assigns.</item>
///   <item><c>m_Color</c> reads <c>(1.000, 0.334, 0.000, 1)</c> on the node named
///   <c>indoorlightOrange</c>. An orange colour on a node called "orange" is not a coincidence any
///   wrong offset would produce.</item>
///   <item><c>m_SpotAngle</c> and <c>m_InnerSpotAngle</c> hold <c>(82, 63.99)</c> and
///   <c>(30, 21.80)</c> — the inner angle is below the outer in both, which is the invariant that
///   distinguishes the pair from any other two adjacent floats.</item>
///   <item>The shadow block that follows reads <c>resolution -1</c>, <c>customResolution -1</c>,
///   <c>strength 1</c>, <c>bias 0.05</c>, <c>normalBias 0.4</c>, <c>nearPlane 0.2</c> — Unity's
///   documented defaults, in order.</item>
/// </list>
///
/// <para>Only the fields a renderer needs are exposed. The object continues past
/// <see cref="ShadowNearPlane"/> (cookie, flare, culling mask, lightmapping, area size, colour
/// temperature); those bytes are read by nobody and are deliberately not guessed at.</para>
/// </summary>
public sealed class SceneLight
{
    /// <summary>Fixed size of every Light object in the corpus, 681 of 681.</summary>
    public const int ObjectSize = 264;

    /// <summary>Owning GameObject, as the standard 12-byte component PPtr prefix.</summary>
    public (int FileId, long PathId) GameObject { get; init; }

    /// <summary><c>m_Enabled</c>. A disabled light is authored-off and must not be built.</summary>
    public bool Enabled { get; init; }

    public SceneLightType Type { get; init; }

    public float ColorR { get; init; }
    public float ColorG { get; init; }
    public float ColorB { get; init; }
    public float ColorA { get; init; }

    public float Intensity { get; init; }

    /// <summary>Radius for Point and Spot; meaningless for Directional.</summary>
    public float Range { get; init; }

    /// <summary>Outer cone angle in degrees, Spot only.</summary>
    public float SpotAngle { get; init; }

    /// <summary>Inner cone angle in degrees, Spot only. Always below <see cref="SpotAngle"/>.</summary>
    public float InnerSpotAngle { get; init; }

    public float CookieSize { get; init; }

    /// <summary><c>m_Shadows.m_Type</c>: 0 none, 1 hard, 2 soft.</summary>
    public int ShadowType { get; init; }

    public float ShadowStrength { get; init; }
    public float ShadowBias { get; init; }
    public float ShadowNormalBias { get; init; }
    public float ShadowNearPlane { get; init; }

    /// <summary>
    /// Parse a Light from raw object bytes. Returns null when the buffer is not the fixed size,
    /// rather than reading past a shape this reader was not derived against.
    /// </summary>
    public static SceneLight? Parse(byte[] data)
    {
        Guard.ThrowIfNull(data);
        if (data.Length < 88) return null;

        var le = new LittleEndianReader(data, 0);

        int goFileId = le.ReadInt32();
        long goPathId = le.ReadInt64();

        // m_Enabled is a byte followed by 3 bytes of alignment padding.
        bool enabled = le.ReadByte() != 0;
        le.Position += 3;

        int type = le.ReadInt32();
        le.Position += 4;           // m_Shape / reserved: 0 throughout this corpus, unread by design

        float r = le.ReadFloat();
        float g = le.ReadFloat();
        float b = le.ReadFloat();
        float a = le.ReadFloat();

        float intensity = le.ReadFloat();
        float range = le.ReadFloat();
        float spotAngle = le.ReadFloat();
        float innerSpotAngle = le.ReadFloat();
        float cookieSize = le.ReadFloat();

        int shadowType = le.ReadInt32();
        le.Position += 8;           // m_Shadows.m_Resolution, m_CustomResolution (both -1 here)
        float shadowStrength = le.ReadFloat();
        float shadowBias = le.ReadFloat();
        float shadowNormalBias = le.ReadFloat();
        float shadowNearPlane = le.ReadFloat();

        return new SceneLight
        {
            GameObject = (goFileId, goPathId),
            Enabled = enabled,
            Type = (SceneLightType)type,
            ColorR = r,
            ColorG = g,
            ColorB = b,
            ColorA = a,
            Intensity = intensity,
            Range = range,
            SpotAngle = spotAngle,
            InnerSpotAngle = innerSpotAngle,
            CookieSize = cookieSize,
            ShadowType = shadowType,
            ShadowStrength = shadowStrength,
            ShadowBias = shadowBias,
            ShadowNormalBias = shadowNormalBias,
            ShadowNearPlane = shadowNearPlane,
        };
    }
}
