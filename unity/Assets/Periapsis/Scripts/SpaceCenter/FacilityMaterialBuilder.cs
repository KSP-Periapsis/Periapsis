// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using UnityEngine;
using Periapsis.Data.Model;
using Periapsis.Data.Scene;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Builds Unity Materials for facility buildings (plan 036e) and ground surfaces (plan 036f).
    ///
    /// Binding contract: <see cref="SceneMaterial.ToMaterialData"/> emits texture properties first as
    /// <see cref="MaterialProperty.TextureIndex"/> = texenv ordinal (verified corpus-wide by
    /// <c>FacilityTextureDecoderTests.MaterialTextureProperties_IndexIntoEntryTexturePptrs</c>). Each
    /// <see cref="SceneMaterialEntry.TexturePPtrs"/> therefore has the same index domain, and this
    /// builder resolves index → PPtr → <see cref="FacilityModelExtractor.TextureRefKey"/> → Texture2D
    /// from <see cref="FacilityTextureLoader"/>. No texture is decoded here — the loader preheats on
    /// worker threads and applies on the main thread before this runs.
    ///
    /// Two material families, gated on the texture property set rather than anything positional:
    /// a <c>_MainTex</c>/<c>_BumpMap</c> material (buildings) maps onto Unity's Standard shader,
    /// while a <c>_BlendMaskTexture</c> material (ground planes — the splat terrain family with
    /// no <c>_MainTex</c> at all) maps onto the project's own <c>Periapsis/GroundSplat</c> shader.
    /// Tint fallback: a material with no bindable texture gets the neutral per-facility tint.
    /// </summary>
    public static class FacilityMaterialBuilder
    {
        /// <summary>
        /// Plan 218: facility materials built per path, for the harness census. Keys are
        /// <c>original:&lt;shader&gt;</c> or <c>standard:&lt;reason&gt;</c>.
        /// </summary>
        public static readonly Dictionary<string, int> Census = new Dictionary<string, int>();

        // Plan 229: original scenery shaders have no ShadowCaster pass. Materials built on them (decals excepted) need a
        // shadow proxy on the renderer; decals must not cast at all. Recorded here at build so the decision is made once.
        private static readonly HashSet<Material> NeedsProxy = new HashSet<Material>();
        private static readonly HashSet<Material> Decals = new HashSet<Material>();

        /// <summary>Plan 229: true when <paramref name="m"/> was built on an original shader and must cast through a proxy.</summary>
        public static bool NeedsShadowProxy(Material m) => m != null && NeedsProxy.Contains(m);

        /// <summary>Plan 229: true when <paramref name="m"/> is a flat decal overlay that must not cast a shadow.</summary>
        public static bool IsDecalMaterial(Material m) => m != null && Decals.Contains(m);

        private static readonly int SkipId = Shader.PropertyToID("_Skip");

        /// <summary>
        /// Plan 229: the <c>Periapsis/ShadowCasterOnly</c> material standing in for <paramref name="source"/> in a shadow
        /// proxy: carries <c>_MainTex</c>, its scale/offset and <c>_Cutoff</c> when the source is alpha-tested (an original
        /// shader with a <c>_Cutoff</c>, or Standard in cutout mode); a decal casts nothing. Null if the shader is missing.
        /// </summary>
        public static Material BuildShadowProxyMaterial(Material source)
        {
            var shader = Shader.Find("Periapsis/ShadowCasterOnly");
            if (shader == null) return null;
            var mat = new Material(shader) { name = (source != null ? source.name : "proxy") + " (shadow)" };
            if (source == null) return mat;
            // Plan 235: a see-through submesh (e.g. the runway lights' Particles/Additive glow quads sharing a renderer
            // with the opaque housing) casts nothing either.
            if (IsDecalMaterial(source) || (source.shader != null && IsSeeThrough(source.shader, source)))
            { mat.SetFloat(SkipId, 1f); return mat; }
            // Plan 257: an original shader counts as alpha-tested only when its name says so. Opaque scenery shaders
            // (e.g. the pad deck's bumped-specular) also carry a stored _Cutoff they never use; clipping the proxy on
            // that punched holes in the camera depth texture, and the screen-space shadow then fell on the ground
            // below the deck and showed through it.
            var cutout = source.HasProperty("_Cutoff")
                         && ((NeedsShadowProxy(source) && IsCutoutShaderName(source.shader))
                             || source.IsKeywordEnabled("_ALPHATEST_ON"));
            if (cutout && source.HasProperty("_MainTex"))
            {
                mat.SetTexture("_MainTex", source.GetTexture("_MainTex"));
                mat.SetTextureScale("_MainTex", source.GetTextureScale("_MainTex"));
                mat.SetTextureOffset("_MainTex", source.GetTextureOffset("_MainTex"));
                mat.SetFloat("_Cutoff", source.GetFloat("_Cutoff"));
            }
            return mat;
        }

        /// <summary>Plan 257: an original shader whose name marks it alpha-tested ("Cutoff", "Cutout").</summary>
        private static bool IsCutoutShaderName(Shader shader) =>
            shader != null
            && (shader.name.IndexOf("Cutoff", System.StringComparison.OrdinalIgnoreCase) >= 0
                || shader.name.IndexOf("Cutout", System.StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>Plan 235: a shader drawn see-through (alpha blend, additive, particles) or in the transparent queue.</summary>
        private static bool IsSeeThrough(Shader shader, Material mat)
        {
            var n = shader.name;
            return n.IndexOf("Alpha/", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Additive", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Translucent", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Particles", System.StringComparison.OrdinalIgnoreCase) >= 0
                || mat.renderQueue >= (int)UnityEngine.Rendering.RenderQueue.GeometryLast + 1;
        }

        private static void Count(string key)
        {
            Census.TryGetValue(key, out var n);
            Census[key] = n + 1;
        }

        /// <summary>
        /// Build one Unity Material per scene material entry.
        /// </summary>
        /// <param name="entries">SceneMaterialEntry[] from FacilityModelResult.MaterialsByGoName.</param>
        /// <param name="fallbackTint">Neutral tint applied when a material has no main texture.</param>
        /// <returns>Array of Unity Materials ready for MeshRenderer.sharedMaterials.</returns>
        public static Material[] BuildMaterials(SceneMaterialEntry[] entries, Color fallbackTint)
        {
            if (entries == null || entries.Length == 0)
                return new Material[0];

            var result = new Material[entries.Length];

            for (var i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (IsSplatMaterial(entry))
                {
                    result[i] = BuildSplatMaterial(entry, i, fallbackTint);
                    Count("standard:splat (project shader)");
                    continue;
                }
                result[i] = TryBuildOriginal(entry, i)
                    ?? TryBuildParticleAdditive(entry, i)
                    ?? BuildStandardMaterial(entry, i, fallbackTint);
            }

            return result;
        }

        /// <summary>
        /// The splat family (plan 036f): a material whose texture properties include
        /// <c>_BlendMaskTexture</c>. Gated on the property name only — never ordinal/position,
        /// since the name is strictly better evidence than position (plan 005's precedent).
        /// </summary>
        private static bool IsSplatMaterial(SceneMaterialEntry entry)
        {
            foreach (var p in entry.Material.Properties)
            {
                if (p.Kind == MaterialPropertyKind.Texture
                    && string.Equals(p.Name, "_BlendMaskTexture", System.StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Map a ground-plane material onto the project's own <c>Periapsis/GroundSplat</c> shader:
        /// bind the blend mask and the three detail textures by name, plus the splat scalars and
        /// tints. Falls back to the tint only when <b>all four</b> textures fail to resolve — a
        /// partially-resolved splat degrades the same way the Standard path does (missing texture
        /// → tint, never magenta).
        /// </summary>
        private static Material BuildSplatMaterial(SceneMaterialEntry entry, int index, Color fallbackTint)
        {
            var mat = new Material(Shader.Find("Periapsis/GroundSplat") ?? Shader.Find("Diffuse"));
            mat.name = entry.Material.Name ?? $"FacilitySplat_{index}";

            bool boundMask = TryBindTexture(entry, "_BlendMaskTexture", mat, (m, t) => m.SetTexture("_BlendMaskTexture", t));
            bool boundNear = TryBindTexture(entry, "_NearGrassTexture", mat, (m, t) => m.SetTexture("_NearGrassTexture", t));
            bool boundFar = TryBindTexture(entry, "_FarGrassTexture", mat, (m, t) => m.SetTexture("_FarGrassTexture", t));
            bool boundTarmac = TryBindTexture(entry, "_TarmacTexture", mat, (m, t) => m.SetTexture("_TarmacTexture", t));

            if (!(boundMask || boundNear || boundFar || boundTarmac))
                mat.color = fallbackTint;

            // Apply the splat scalars (the data's _Floats carry the tiling factors; the texenv
            // scale is deliberately not threaded through, per plan 036f's seam paragraph).
            foreach (var p in entry.Material.Properties)
            {
                if (p.Kind != MaterialPropertyKind.Scalar || p.Floats?.Length < 1)
                    continue;

                var value = p.Floats[0];
                if (string.Equals(p.Name, "_Tiling", System.StringComparison.Ordinal))
                    mat.SetFloat("_Tiling", value);
                else if (string.Equals(p.Name, "_NearGrassTiling", System.StringComparison.Ordinal))
                    mat.SetFloat("_NearGrassTiling", value);
                else if (string.Equals(p.Name, "_FarGrassTiling", System.StringComparison.Ordinal))
                    mat.SetFloat("_FarGrassTiling", value);
                else if (string.Equals(p.Name, "_Cutoff", System.StringComparison.Ordinal))
                    mat.SetFloat("_Cutoff", value);
                else if (string.Equals(p.Name, "_FarGrassBlendDistance", System.StringComparison.Ordinal))
                    mat.SetFloat("_FarGrassBlendDistance", value);
            }

            // Apply the splat tints.
            foreach (var p in entry.Material.Properties)
            {
                if (p.Kind != MaterialPropertyKind.Color || p.Floats?.Length < 4)
                    continue;

                var colour = new Color(p.Floats[0], p.Floats[1], p.Floats[2], p.Floats[3]);
                if (string.Equals(p.Name, "_Color", System.StringComparison.Ordinal))
                    mat.SetColor("_Color", colour);
                else if (string.Equals(p.Name, "_GrassColor", System.StringComparison.Ordinal))
                    mat.SetColor("_GrassColor", colour);
                else if (string.Equals(p.Name, "_TarmacColor", System.StringComparison.Ordinal))
                    mat.SetColor("_TarmacColor", colour);
            }

            return mat;
        }

        /// <summary>
        /// Plan 218 (docs/27 §4.2–§4.3): the shader the material names, from <see cref="PartShaderLibrary"/>, with every
        /// texture property bound through the same PPtr chain as <see cref="TryBindTexture"/> and every colour and scalar
        /// set. Null (and counted as <c>standard:&lt;reason&gt;</c>) when the shader is unresolved, missing or unsupported;
        /// the caller then keeps the Standard mapping.
        /// </summary>
        private static Material TryBuildOriginal(SceneMaterialEntry entry, int index)
        {
            string reason = null;
            Shader shader = null;
            if (entry.ShaderSource == null) reason = "no shader reference";
            else
            {
                var src = entry.ShaderSource.Value;
                if (!PartShaderLibrary.TryGetBySource(src.File, src.PathId, out shader))
                {
                    if (!PartShaderLibrary.IsLoaded) reason = "library not loaded";
                    else
                    {
                        var n = PartShaderLibrary.NameBySource(src.File, src.PathId);
                        reason = n == null ? "not an install shader: " + src.File + "#" + src.PathId : "unsupported: " + n;
                        if (n == null && !Census.ContainsKey("standard:" + reason))
                            Debug.Log($"[Shaders] facility material '{entry.Material.Name}' names {src.File}#{src.PathId}; properties: " +
                                      string.Join(",", System.Linq.Enumerable.Select(entry.Material.Properties, q => q.Name + ":" + q.Kind)));
                    }
                }
            }
            if (reason != null)
            {
                Count("standard:" + reason);
                return null;
            }

            var mat = new Material(shader);
            mat.name = entry.Material.Name ?? $"FacilityMaterial_{index}";
            foreach (var p in entry.Material.Properties)
            {
                var f = p.Floats;
                switch (p.Kind)
                {
                    case MaterialPropertyKind.Texture:
                        if (TryBindTexture(entry, p.Name, mat, (m, t) => m.SetTexture(p.Name, t)))
                            ApplyTiling(mat, p);
                        break;
                    case MaterialPropertyKind.Color:
                        if (f != null && f.Length >= 4)
                            mat.SetColor(p.Name, new Color(f[0], f[1], f[2], f[3]));
                        break;
                    case MaterialPropertyKind.Scalar:
                    case MaterialPropertyKind.ScalarEnum:
                        if (f != null && f.Length >= 1)
                            mat.SetFloat(p.Name, f[0]);
                        break;
                }
            }
            Count("original:" + shader.name);
            // Plan 235: decals and see-through shaders (glows, translucent and additive surfaces, transparent queue)
            // never cast; plan 229 gave the runway lights' additive glow quads shadow proxies, which threw solid bands.
            if (shader.name.IndexOf("Decal", System.StringComparison.OrdinalIgnoreCase) >= 0 || IsSeeThrough(shader, mat))
                Decals.Add(mat);
            else NeedsProxy.Add(mat);
            return mat;
        }

        /// <summary>
        /// Plan 218: a material whose shader is one of the original engine's built-ins (not in the install, so not in the
        /// shader bundle) but whose properties are the particle-additive set (<c>_TintColor</c>, as the runway light glows
        /// carry with <c>_InvFade</c>) takes the target engine's <c>Legacy Shaders/Particles/Additive</c> (always included,
        /// built-in id 200, the same id those materials name). Null for anything else.
        /// </summary>
        private static Material TryBuildParticleAdditive(SceneMaterialEntry entry, int index)
        {
            var hasTint = false;
            foreach (var p in entry.Material.Properties)
                if (p.Kind == MaterialPropertyKind.Color && p.Name == "_TintColor") hasTint = true;
            if (!hasTint) return null;
            var shader = Shader.Find("Legacy Shaders/Particles/Additive");
            if (shader == null) return null;
            var mat = new Material(shader) { name = entry.Material.Name ?? $"FacilityMaterial_{index}" };
            if (TryBindTexture(entry, "_MainTex", mat, (m, t) => m.SetTexture("_MainTex", t)))
                ApplyTiling(mat, entry, "_MainTex");
            foreach (var p in entry.Material.Properties)
                if (p.Kind == MaterialPropertyKind.Color && p.Name == "_TintColor" && p.Floats != null && p.Floats.Length >= 4)
                    mat.SetColor("_TintColor", new Color(p.Floats[0], p.Floats[1], p.Floats[2], p.Floats[3]));
            Count("builtin:Legacy Shaders/Particles/Additive");
            return mat;
        }

        /// <summary>
        /// Map a building material onto Unity's Standard shader (plan 036e): <c>_MainTex</c>,
        /// <c>_BumpMap</c>, <c>_Glossiness</c>/<c>_Metallic</c>, <c>_Color</c>. Byte-identical in
        /// behaviour to the pre-036f path — the splat branch is gated on <c>_BlendMaskTexture</c>
        /// so no <c>_MainTex</c> material is affected.
        /// </summary>
        private static Material BuildStandardMaterial(SceneMaterialEntry entry, int index, Color fallbackTint)
        {
            var mat = new Material(Shader.Find("Standard") ?? Shader.Find("Diffuse"));
            mat.name = entry.Material.Name ?? $"FacilityMaterial_{index}";

            bool boundMain = TryBindTexture(entry, "_MainTex", mat, (m, t) => m.mainTexture = t);
            if (TryBindTexture(entry, "_BumpMap", mat, (m, t) => m.SetTexture("_BumpMap", t)))
                ApplyTiling(mat, entry, "_BumpMap");
            if (boundMain) ApplyTiling(mat, entry, "_MainTex");

            // Tint fallback applies only when nothing textures the material at all.
            if (!boundMain)
                mat.color = fallbackTint;

            // Apply scalar properties
            foreach (var p in entry.Material.Properties)
            {
                if (p.Kind == MaterialPropertyKind.Scalar && p.Floats?.Length >= 1)
                {
                    var value = p.Floats[0];
                    if (string.Equals(p.Name, "_Glossiness", System.StringComparison.Ordinal))
                        mat.SetFloat("_Glossiness", value);
                    else if (string.Equals(p.Name, "_Metallic", System.StringComparison.Ordinal))
                        mat.SetFloat("_Metallic", value);
                }
            }

            // Apply colour properties
            foreach (var p in entry.Material.Properties)
            {
                if (p.Kind == MaterialPropertyKind.Color && p.Floats?.Length >= 4)
                {
                    if (string.Equals(p.Name, "_Color", System.StringComparison.Ordinal))
                        mat.SetColor("_Color", new Color(p.Floats[0], p.Floats[1], p.Floats[2], p.Floats[3]));
                }
            }

            // Plan 218: an alpha-tested material (a <c>_Cutoff</c> scalar, e.g. the launch pad grate on an engine built-in
            // shader) renders in Standard's cutout mode rather than opaque.
            foreach (var p in entry.Material.Properties)
            {
                if (p.Kind != MaterialPropertyKind.Scalar || p.Name != "_Cutoff" || p.Floats == null || p.Floats.Length < 1)
                    continue;
                mat.SetFloat("_Mode", 1f);
                mat.SetOverrideTag("RenderType", "TransparentCutout");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                mat.SetInt("_ZWrite", 1);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetFloat("_Cutoff", p.Floats[0]);
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                break;
            }

            return mat;
        }

        /// <summary>
        /// Plan 222: apply a texture property's UV scale/offset (floats = [scaleX, scaleY, offsetX, offsetY]) to the
        /// material. The splat path does not call this: <c>Periapsis/GroundSplat</c> tiles through its own scalar
        /// properties (<c>_Tiling</c> and friends).
        /// </summary>
        private static void ApplyTiling(Material mat, MaterialProperty p)
        {
            var f = p.Floats;
            if (f == null || f.Length != 4 || !mat.HasProperty(p.Name)) return;
            mat.SetTextureScale(p.Name, new Vector2(f[0], f[1]));
            mat.SetTextureOffset(p.Name, new Vector2(f[2], f[3]));
        }

        private static void ApplyTiling(Material mat, SceneMaterialEntry entry, string propertyName)
        {
            foreach (var p in entry.Material.Properties)
                if (p.Kind == MaterialPropertyKind.Texture
                    && string.Equals(p.Name, propertyName, System.StringComparison.Ordinal))
                {
                    ApplyTiling(mat, p);
                    return;
                }
        }

        /// <summary>
        /// Bind a shader texture property by resolving its texture-index → PPtr → refKey → Texture2D.
        /// Returns true when the texture was actually bound (a failure anywhere in the chain yields
        /// false, so per-material fallback behaviour stays explicit).
        /// </summary>
        private static bool TryBindTexture(
            SceneMaterialEntry entry,
            string propertyName,
            Material mat,
            System.Action<Material, Texture2D> bind)
        {
            foreach (var p in entry.Material.Properties)
            {
                if (p.Kind != MaterialPropertyKind.Texture
                    || !string.Equals(p.Name, propertyName, System.StringComparison.Ordinal))
                    continue;

                if (p.TextureIndex is not int idx) return false;
                if (idx < 0 || idx >= entry.TexturePPtrs.Count) return false;

                var (fileId, pathId) = entry.TexturePPtrs[idx];
                if (fileId == 0 && pathId == 0) return false;

                var tex = FacilityTextureLoader.GetTexture(
                    FacilityModelExtractor.TextureRefKey.For(fileId, pathId));
                if (tex == null) return false;

                bind(mat, tex);
                return true;
            }

            return false;
        }
    }
}