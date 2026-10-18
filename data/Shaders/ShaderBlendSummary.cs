// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Shaders;

/// <summary>
/// What a compiled shader's first forward pass does to the pixel behind it, read from its own render state (<c>m_ParsedForm</c>, docs/27 §3.5; plan 354). Factors use the engine's
/// blend enumeration: 0 Zero, 1 One, 2 DstColor, 3 SrcColor, 5 SrcAlpha, 10 OneMinusSrcAlpha.
/// </summary>
/// <param name="SrcBlend">Source factor of the first colour target.</param>
/// <param name="DstBlend">Destination factor.</param>
/// <param name="ZWrite">Whether the pass writes depth (the engine's value: 1 on, 0 off).</param>
/// <param name="TransparentQueue">Whether the sub-shader or pass tags the render queue <c>Transparent</c>.</param>
public readonly record struct ShaderBlendSummary(int SrcBlend, int DstBlend, int ZWrite, bool TransparentQueue)
{
    /// <summary>True for alpha blending in the transparent queue: the shader is meant to be drawn over what is already there (decals, flares, panes).</summary>
    public bool IsAlphaOverlay => SrcBlend == 5 && DstBlend == 10 && TransparentQueue;

    /// <summary>True for a blend that adds to what is behind.</summary>
    public bool IsAdditive => DstBlend == 1 && (SrcBlend == 1 || SrcBlend == 5);

    /// <summary>True for a product with what is behind (Zero SrcColor, or DstColor Zero).</summary>
    public bool IsMultiply => (SrcBlend == 0 && DstBlend == 3) || (SrcBlend == 2 && DstBlend == 0);

    /// <summary>Reads the summary of the first pass of the first sub-shader (the forward base pass), or null when the shape is not the expected one.</summary>
    public static ShaderBlendSummary? Read(TypeTreeStruct parsedForm)
    {
        if (parsedForm["m_SubShaders"] is not System.Collections.IList subs || subs.Count == 0 || subs[0] is not TypeTreeStruct sub)
            return null;
        if (sub["m_Passes"] is not System.Collections.IList passes || passes.Count == 0 || passes[0] is not TypeTreeStruct pass)
            return null;
        if (pass["m_State"] is not TypeTreeStruct state || state["rtBlend0"] is not TypeTreeStruct blend)
            return null;
        var transparent = HasTransparentQueue(sub) || HasTransparentQueue(pass) || HasTransparentQueue(state);
        return new ShaderBlendSummary(Value(blend["srcBlend"]), Value(blend["destBlend"]), Value(state["zWrite"]), transparent);
    }

    private static int Value(object? v) =>
        v is TypeTreeStruct s && s["val"] is { } val ? Convert.ToInt32(val) : (v is null ? 0 : Convert.ToInt32(v));

    private static bool HasTransparentQueue(TypeTreeStruct owner)
    {
        foreach (var field in owner.Fields)
        {
            if (field.Key != "m_Tags" || field.Value is not TypeTreeStruct tags)
                continue;
            foreach (var inner in tags.Fields)
            {
                if (inner.Value is not TypeTreeMap map)
                    continue;
                foreach (var pair in map.Pairs)
                {
                    if (string.Equals(pair.Key?.ToString(), "Queue", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(pair.Value?.ToString(), "Transparent", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
        }
        return false;
    }
}
