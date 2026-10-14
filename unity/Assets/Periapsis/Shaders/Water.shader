// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// Procedural ocean surface for the separate sea-level water sphere (plan 009 Solution B).
//
// Deliberately textureless: there is no water texture to sample, and none would be
// redistributed if there were. Everything here — the ripple, the fresnel tint blend, the
// ramp of one tint into the other — is this project's own arithmetic, a first pass meant to
// be tuned by eye from C# (BodyRenderer sets these properties per body), not a
// reconstruction of anything (see plan 009 "Provenance").
//
// Lighting deliberately mirrors BodyLOD.shader's ForwardBase `frag`: the same
// saturate(dot(normal, lightDir)) against _WorldSpaceLightPos0 with the same
// `diff * 0.7 + 0.3` ambient floor, so the water crosses the day/night terminator in step
// with the terrain it sits on rather than going pure black on its own schedule.
Shader "Periapsis/Water"
{
    Properties
    {
        _ShallowColor ("Shallow Tint", Color) = (0.06, 0.28, 0.45, 1)
        _FresnelColor ("Grazing Tint", Color) = (0.45, 0.68, 0.82, 1)
        _WaterAlpha ("Water Alpha", Range(0, 1)) = 0.65
        _FresnelPower ("Fresnel Power", Float) = 3.0
        // Ripple is a normal-only perturbation — the geometry stays a perfect sphere, so
        // amplitude is a unitless nudge to the world normal, not a displacement in metres.
        _RippleAmplitude ("Ripple Amplitude", Float) = 0.06
        // Spatial frequency in radians per metre of body-fixed position (plan 226), so the
        // wavelength (2*pi/f, ~25 m at the default) is independent of the world scale.
        _RippleFrequency ("Ripple Frequency", Float) = 0.25
        // Metres per object-space unit (= 2 x body radius; water meshes have radius 0.5).
        _MetresPerUnit ("Metres Per Unit", Float) = 1.0
        _RippleSpeed ("Ripple Speed", Float) = 0.6
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" }
        LOD 100
        // Standard alpha blend. ZWrite must stay off: this sphere is see-through, and
        // writing depth would let it occlude the terrain poking up through it.
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off

        // Single pass only — the scene has exactly one directional light
        // (BodyRenderer._sunLight), so there is no ForwardAdd case to mirror the way
        // BodyLOD.shader has to.
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float3 worldNormal : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                // Body-fixed position in metres: waves stay put on the planet (plan 226).
                float3 bodyPos : TEXCOORD2;
                float4 vertex : SV_POSITION;
            };

            fixed4 _ShallowColor;
            fixed4 _FresnelColor;
            half _WaterAlpha;
            float _FresnelPower;
            float _RippleAmplitude;
            float _RippleFrequency;
            float _RippleSpeed;
            float _MetresPerUnit;

            v2f vert(appdata v)
            {
                v2f o;
                o.bodyPos = v.vertex.xyz * _MetresPerUnit;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {

                float3 geomNormal = normalize(i.worldNormal);

                // Three overlapping sine terms on different axes, at incommensurate
                // frequencies and phases, so the pattern does not read as one flat
                // repeating wave. _Time.y is Unity's seconds-since-level-load.
                float t = _Time.y * _RippleSpeed;
                float3 p = i.bodyPos * _RippleFrequency;
                float w1 = sin(p.x + t);
                float w2 = sin(p.y * 1.3 + t * 1.7 + 2.1);
                float w3 = sin((p.z + p.x) * 0.7 + t * 0.9 + 4.2);

                // Pairwise sums so each component of the nudge is driven by two of the
                // three waves — a single wave per axis produces visible axis-aligned banding.
                // Anti-alias fade (plan 226): full amplitude below 0.25 rad/pixel of phase
                // change, zero at 1 rad/pixel and above, so distant/orbital water is smooth.
                float3 dp = max(fwidth(p), 1e-6);
                float phasePerPixel = max(dp.x, max(dp.y, dp.z));
                float fade = 1.0 - smoothstep(0.25, 1.0, phasePerPixel);

                float3 ripple = float3(w1 + w3, w2 + w1, w3 + w2) * (_RippleAmplitude * fade);

                // A second, smaller set on skewed axes at 2.7x the frequency, so the first set's
                // long parallel crests do not read as regular stripes. Fades on its own footprint.
                float3 q = float3(p.y + p.z * 0.6, p.z - p.x * 0.8, p.x + p.y * 0.5) * 2.7;
                float v1 = sin(q.x - t * 1.3 + 0.7);
                float v2 = sin(q.y * 1.1 + t * 2.1 + 3.3);
                float v3 = sin((q.z - q.y) * 0.8 + t * 1.6 + 5.1);
                float3 dq = max(fwidth(q), 1e-6);
                float fade2 = 1.0 - smoothstep(0.25, 1.0, max(dq.x, max(dq.y, dq.z)));
                ripple += float3(v2 + v3, v3 + v1, v1 + v2) * (_RippleAmplitude * 0.6 * fade2);

                // Keep the perturbation tangential: removing the component along the
                // geometric normal means amplitude only tilts the normal, it never shortens
                // or flips it, so the term stays well-behaved at any amplitude.
                ripple -= geomNormal * dot(ripple, geomNormal);
                float3 norm = normalize(geomNormal + ripple);

                // Fresnel from the perturbed normal, so the ripple shows up in the tint
                // blend as well as in the lighting.
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float ndotv = saturate(dot(norm, viewDir));
                float fresnel = pow(1.0 - ndotv, _FresnelPower);
                fixed3 tint = lerp(_ShallowColor.rgb, _FresnelColor.rgb, fresnel);

                // Same diffuse term and ambient floor as BodyLOD.shader's frag.
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                float diff = saturate(dot(norm, lightDir));
                float diffuse = diff * 0.7 + 0.3;

                return fixed4(tint * diffuse, _WaterAlpha);
            }
            ENDCG
        }
    }

    Fallback Off
}
