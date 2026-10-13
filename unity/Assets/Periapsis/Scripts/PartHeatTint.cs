// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 216: reentry heating tint on one part, from the sim's temperature over the part's limit
    /// (<c>DemoFreePlaySession.ThermalReadouts</c>). Writes <c>_TemperatureColor</c> (docs/02 §9, docs/27 §6.2: the
    /// install's own part shaders add it as a heat glow) through a <see cref="MaterialPropertyBlock"/>, so the shared
    /// materials are untouched. Renderers whose shader lacks the property (the Standard fallback) are left alone.
    /// <para>
    /// The ramp is project-chosen [H]: nothing below half the limit, then a dull red rising to orange, alpha up to 0.8
    /// at the limit. It is not measured against the original's look.
    /// </para>
    /// </summary>
    public sealed class PartHeatTint : MonoBehaviour
    {
        private static readonly int TemperatureColorId = Shader.PropertyToID("_TemperatureColor");

        /// <summary>Below this fraction of the limit the part shows no tint.</summary>
        public const float ThresholdRatio = 0.5f;

        public const float MaxAlpha = 0.8f;

        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        private Color _applied = new Color(0, 0, 0, -1);

        /// <summary>The colour last written (alpha 0 when cool); for the harness.</summary>
        public Color Applied => _applied;

        /// <summary>The tint for a temperature ratio (kelvin over limit).</summary>
        public static Color TintFor(double ratio)
        {
            var t = Mathf.Clamp01((float)((ratio - ThresholdRatio) / (1.0 - ThresholdRatio)));
            if (t <= 0f) return new Color(0, 0, 0, 0);
            var dull = new Color(0.55f, 0.08f, 0.02f);
            var hot = new Color(1.0f, 0.45f, 0.10f);
            var c = Color.Lerp(dull, hot, t);
            c.a = MaxAlpha * t;
            return c;
        }

        public static PartHeatTint Attach(GameObject part)
        {
            var tint = part.GetComponent<PartHeatTint>();
            if (tint == null) tint = part.AddComponent<PartHeatTint>();
            return tint;
        }

        /// <summary>Set the tint for this frame; writes only when the colour changes.</summary>
        public void Apply(double ratio)
        {
            var c = TintFor(ratio);
            if (c == _applied) return;
            _applied = c;
            if (_renderers == null) _renderers = GetComponentsInChildren<Renderer>(true);
            if (_block == null) _block = new MaterialPropertyBlock();
            foreach (var r in _renderers)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                var has = false;
                foreach (var m in mats)
                {
                    if (m != null && m.HasProperty(TemperatureColorId)) { has = true; break; }
                }
                if (!has) continue;
                r.GetPropertyBlock(_block);
                _block.SetColor(TemperatureColorId, c);
                r.SetPropertyBlock(_block);
            }
        }
    }
}
