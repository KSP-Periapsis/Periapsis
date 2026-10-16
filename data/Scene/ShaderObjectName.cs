// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;

namespace Periapsis.Data.Scene;

/// <summary>
/// Reads the declared name of a compiled Shader object (<c>m_ParsedForm.m_Name</c>, docs/27 §3.5) from its bytes without a type tree (plan 320).
/// <para>
/// A scene material names its shader only by pointer. Whether a material is alpha-cut, blended or opaque is the shader's property, not the material's: the
/// install's <c>KSP/Scenery/Bumped Specular</c> material carries a <c>_Cutoff</c> value that nothing reads, and treating "has <c>_Cutoff</c>" as "is a cutout"
/// discarded most of the launch pad. The name is what the part loader already classifies by (<see cref="Model.MuMeshExtractor.FamilyFromShaderName"/>).
/// </para>
/// <para>
/// The name sits behind the sub-shaders, whose layout is long, so it is found by its tail instead. In the Unity 2019.4 layout (docs/27 §3.5) it is followed by
/// <c>m_CustomEditorName</c>, <c>m_FallbackName</c>, <c>m_Dependencies</c> (a count of <c>{from, to}</c> string pairs) and a bool, and then the object's next
/// field, <c>platforms</c>, which is the two-element array <c>{4, 15}</c> in all 243 player-file shaders. A candidate string counts as the name only when that
/// whole chain parses and ends on those twelve bytes, which random bytes do not satisfy; the last such candidate wins.
/// </para>
/// </summary>
public static class ShaderObjectName
{
    private static readonly byte[] PlatformsTail = { 2, 0, 0, 0, 4, 0, 0, 0, 15, 0, 0, 0 };

    /// <summary>The shader's declared name, or null when no candidate satisfies the tail chain.</summary>
    public static string? Read(byte[] shaderObject)
    {
        if (shaderObject is null || shaderObject.Length < 40)
            return null;
        string? found = null;
        // Names are at most a few dozen characters; the candidate's 4-byte length prefix is 4-aligned in the object.
        for (var i = 0; i + 4 <= shaderObject.Length; i += 4)
        {
            if (!TryString(shaderObject, i, out var name, out var after) || name.Length == 0)
                continue;
            if (!TryString(shaderObject, after, out _, out after)) continue;       // m_CustomEditorName
            if (!TryString(shaderObject, after, out _, out after)) continue;       // m_FallbackName
            if (after + 4 > shaderObject.Length) continue;
            var dependencies = BitConverter.ToInt32(shaderObject, after);
            after += 4;
            if (dependencies < 0 || dependencies > 64) continue;
            var ok = true;
            for (var d = 0; d < dependencies && ok; d++)
                ok = TryString(shaderObject, after, out _, out after) && TryString(shaderObject, after, out _, out after);
            if (!ok) continue;
            after = (after + 1 + 3) & ~3;                                          // m_DisableNoSubshadersMessage, then align
            if (after + PlatformsTail.Length > shaderObject.Length) continue;
            if (!shaderObject.AsSpan(after, PlatformsTail.Length).SequenceEqual(PlatformsTail)) continue;
            found = name;
        }
        return found;
    }

    /// <summary>A serialized string at <paramref name="offset"/>: int32 length, ASCII bytes, padding to 4. Printable ASCII only, at most 128 characters.</summary>
    private static bool TryString(byte[] b, int offset, out string value, out int after)
    {
        value = "";
        after = offset;
        if (offset < 0 || offset + 4 > b.Length) return false;
        var length = BitConverter.ToInt32(b, offset);
        if (length < 0 || length > 128 || offset + 4 + length > b.Length) return false;
        for (var k = 0; k < length; k++)
        {
            var c = b[offset + 4 + k];
            if (c < 32 || c > 126) return false;
        }
        value = Encoding.ASCII.GetString(b, offset + 4, length);
        after = (offset + 4 + length + 3) & ~3;
        return true;
    }
}
