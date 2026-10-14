// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;
using Periapsis.Data.Model;

namespace Periapsis.Data.Scene;

/// <summary>
/// A single entry in a <c>m_TexEnvs</c> texture-environment map (docs/14 §7.18).
/// Maps a shader property name to a texture reference and UV transform.
/// </summary>
public sealed class SceneTexEnv
{
    /// <summary>Shader property name (e.g. <c>_MainTex</c>, <c>_BumpMap</c>).</summary>
    public string PropertyName { get; init; } = "";

    /// <summary>PPtr to the texture object — may resolve to Texture2D, Texture2DArray, Cubemap, etc.</summary>
    public (int FileId, long PathId) Texture { get; init; }

    /// <summary>UV scale (<c>.x</c>, <c>.y</c>).</summary>
    public (float X, float Y) Scale { get; init; }

    /// <summary>UV offset (<c>.x</c>, <c>.y</c>).</summary>
    public (float X, float Y) Offset { get; init; }

    /// <summary>Parse one TexEnv entry from <c>m_TexEnvs</c> (docs/14 §7.18).</summary>
    internal static SceneTexEnv? Parse(ref LittleEndianReader le, int endOfData)
    {
        // string first -- property name, aligned
        if (le.Position + 4 > endOfData) return null;
        int nameLen = le.ReadInt32();
        if (nameLen < 0 || nameLen > 256 || le.Position + nameLen > endOfData) return null;
        string propertyName = Encoding.ASCII.GetString(le.ReadBytes(nameLen), 0, nameLen);
        le.Align4();

        // UnityTexEnv second:
        // PPtr<Texture> m_Texture — 12 bytes (docs/14 §7.5)
        if (le.Position + 12 > endOfData) return null;
        int texFileId = le.ReadInt32();
        long texPathId = le.ReadInt64();

        // float m_Scale.x, .y + float m_Offset.x, .y — 16 bytes
        if (le.Position + 16 > endOfData) return null;
        float scaleX = le.ReadFloat();
        float scaleY = le.ReadFloat();
        float offsetX = le.ReadFloat();
        float offsetY = le.ReadFloat();

        return new SceneTexEnv
        {
            PropertyName = propertyName,
            Texture = (texFileId, texPathId),
            Scale = (scaleX, scaleY),
            Offset = (offsetX, offsetY),
        };
    }
}

/// <summary>
/// Parsed Material (classId 21) including <c>m_SavedProperties</c> fields (docs/14 §7.18).
/// Emits <see cref="MaterialData"/> suitable for consumption by the Unity-side <c>MaterialBuilder</c>.
/// </summary>
public sealed class SceneMaterial
{
    /// <summary>Entries from <c>m_TexEnvs</c> — key shader properties like <c>_MainTex</c>.</summary>
    public IReadOnlyList<SceneTexEnv> TextureEnvironments { get; init; } = Array.Empty<SceneTexEnv>();

    /// <summary>Scalar (float) entries from <c>m_Floats</c>.</summary>
    public IReadOnlyList<(string Name, float Value)> Scalars { get; init; } = Array.Empty<(string, float)>();

    /// <summary>Colour entries from <c>m_Colors</c>.</summary>
    public IReadOnlyList<(string Name, float R, float G, float B, float A)> Colours { get; init; } =
        Array.Empty<(string Name, float R, float G, float B, float A)>();

    /// <summary>
    /// The material's <c>PPtr&lt;Shader&gt; m_Shader</c>, in the frame of the file the material lives in (plan 218).
    /// File id 0 is that file itself; N is its <c>Externals[N - 1]</c>.
    /// </summary>
    public (int FileId, long PathId) Shader { get; init; }

    /// <summary>Raw bytes of the Material object, needed to re-parse if custom fields are added later.</summary>
    public byte[]? RawBytes { get; init; }

    /// <summary>
    /// Parse a Material from raw object bytes (docs/14 §7.18).
    /// Layout starts with m_Name (aligned string), then PPtr&lt;Shader&gt; m_Shader (12 bytes),
    /// followed by the §7.18 saved-property maps.
    /// Total size varies; validated via exact-consumption slop histogram (§7.18 tests): 1,149 of 1,149 parse zero-slop.
    /// </summary>
    public static SceneMaterial? Parse(byte[] data)
    {
        Guard.ThrowIfNull(data);
        if (data.Length < 64) return null;

        var le = new LittleEndianReader(data, 0);

        // Material (classId 21) is a standalone serialized object (not MonoBehaviour-based).
        // Standard layout: string m_Name (aligned), PPtr<Shader> m_Shader (12 bytes),
        // then the §7.18 m_SavedProperties fields begin.

        // string m_Name — aligned
        if (le.Position + 4 > data.Length) return null;
        int nameLen = le.ReadInt32();
        if (nameLen < 0 || nameLen > 256 || le.Position + nameLen > data.Length) return null;
        le.Position += nameLen;
        le.Align4();

        // PPtr<Shader> m_Shader (12 bytes): int32 file id + int64 path id. Kept so the caller can name the shader.
        if (le.Position + 12 > data.Length) return null;
        int shaderFileId = le.ReadInt32();
        long shaderPathId = le.ReadInt64();

        // === §7.18 fields follow ===

        // string m_ShaderKeywords (aligned)
        if (le.Position + 4 > data.Length) return null;
        int kwLen = le.ReadInt32();
        if (kwLen < 0 || kwLen > 1024 || le.Position + kwLen > data.Length) return null;
        le.Position += kwLen;
        le.Align4();

        // uint32 m_LightmapFlags
        if (le.Position + 4 > data.Length) return null;
        le.ReadUInt32();

        // bool m_EnableInstancingVariants
        if (le.Position + 1 > data.Length) return null;
        le.ReadByte();

        // bool m_DoubleSidedGI
        if (le.Position + 1 > data.Length) return null;
        le.ReadByte();

        // align to 4
        le.Align4();

        // int32 m_CustomRenderQueue
        if (le.Position + 4 > data.Length) return null;
        le.ReadInt32();

        // int32 m_StringTagMap.size + {string, string} pairs — skip
        if (le.Position + 4 > data.Length) return null;
        int stringTagMapCount = le.ReadInt32();
        for (int i = 0; i < stringTagMapCount; i++)
        {
            if (!TryConsumeAlignedString(ref le, data.Length) || !TryConsumeAlignedString(ref le, data.Length))
                break;
        }

        // int32 m_DisabledShaderPasses.size + strings — skip
        if (le.Position + 4 > data.Length) return null;
        int disabledPassesCount = le.ReadInt32();
        for (int i = 0; i < disabledPassesCount; i++)
        {
            if (!TryConsumeAlignedString(ref le, data.Length))
                break;
        }

        // int32 m_TexEnvs.size + {string first, UnityTexEnv second} pairs
        if (le.Position + 4 > data.Length) return null;
        int texEnvCount = le.ReadInt32();
        var texEnvs = new List<SceneTexEnv>(texEnvCount);
        for (int i = 0; i < texEnvCount; i++)
        {
            var texEnv = SceneTexEnv.Parse(ref le, data.Length);
            if (texEnv == null) break;
            texEnvs.Add(texEnv);
        }

        // int32 m_Floats.size + {string first, float second} pairs
        if (le.Position + 4 > data.Length) return null;
        int floatCount = le.ReadInt32();
        var scalars = new List<(string, float)>(floatCount);
        for (int i = 0; i < floatCount; i++)
        {
            string? propName = TryReadAlignedString(ref le, data.Length);
            if (propName == null || le.Position + 4 > data.Length) break;
            float value = le.ReadFloat();
            scalars.Add((propName, value));
        }

        // int32 m_Colors.size + {string first, Color(r,g,b,a)} pairs
        if (le.Position + 4 > data.Length) return null;
        int colorCount = le.ReadInt32();
        var colours = new List<(string Name, float R, float G, float B, float A)>(colorCount);
        for (int i = 0; i < colorCount; i++)
        {
            string? propName = TryReadAlignedString(ref le, data.Length);
            if (propName == null || le.Position + 16 > data.Length) break;
            float r = le.ReadFloat();
            float g = le.ReadFloat();
            float b = le.ReadFloat();
            float a = le.ReadFloat();
            colours.Add((propName, r, g, b, a));
        }

        return new SceneMaterial
        {
            Shader = (shaderFileId, shaderPathId),
            TextureEnvironments = texEnvs,
            Scalars = scalars,
            Colours = colours,
        };
    }

    /// <summary>Convert parsed data into a <see cref="MaterialData"/> DTO.</summary>
    public MaterialData ToMaterialData(string? name)
    {
        var props = new List<MaterialProperty>();

        // Texture environment entries → Texture kind
        foreach (var texEnv in TextureEnvironments)
        {
            props.Add(new MaterialProperty(
                texEnv.PropertyName,
                MaterialPropertyKind.Texture,
                floats: new[] { texEnv.Scale.X, texEnv.Scale.Y, texEnv.Offset.X, texEnv.Offset.Y }, // plan 222: [scaleX, scaleY, offsetX, offsetY], as .mu texture properties
                textureIndex: props.Count)); // index into resolved textures list
        }

        // Scalar floats
        foreach (var (scalarName, value) in Scalars)
        {
            props.Add(new MaterialProperty(scalarName, MaterialPropertyKind.Scalar, floats: new[] { value }));
        }

        // Colours
        foreach (var (colourName, r, g, b, a) in Colours)
        {
            props.Add(new MaterialProperty(
                colourName,
                MaterialPropertyKind.Color,
                floats: new[] { r, g, b, a }));
        }

        return new MaterialData(name ?? "", null, props);
    }

    private static bool TryConsumeAlignedString(ref LittleEndianReader le, int endOfData)
    {
        if (le.Position + 4 > endOfData) return false;
        int len = le.ReadInt32();
        if (len < 0 || len > 1024 || le.Position + len > endOfData) return false;
        le.Position += len;
        le.Align4();
        return true;
    }

    private static string? TryReadAlignedString(ref LittleEndianReader le, int endOfData)
    {
        if (le.Position + 4 > endOfData) return null;
        int len = le.ReadInt32();
        if (len < 0 || len > 1024 || le.Position + len > endOfData) return null;
        string s = Encoding.ASCII.GetString(le.ReadBytes(len), 0, len);
        le.Align4();
        return s;
    }
}
