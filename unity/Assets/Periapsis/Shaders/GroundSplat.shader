// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// Ground splat for the space centre's ground surfaces (plan 036f).
//
// The ground planes under the facilities and the paved connectors between them do not use a
// simple main-texture shader; their materials carry a blend mask plus three detail textures
// (near grass, far grass, tarmac) and no _MainTex at all. Binding those onto Standard (the
// 036e answer for buildings) falls back to a flat tint, which is the symptom this shader fixes.
//
// Provenance: the mask splits tarmac from grass, so this is this project's own arithmetic over
// the decoded data — a small Lambert splat, written from the property set, not a reconstruction
// of any shader from the reference (ADR-010). Deliberately so: the material also carries a
// family of planet-terrain scalars (_deepStart, _snowStart, _steepPow, ...) that have no
// read on a flat ground plane; this shader reads nothing it cannot use.
//
// Lighting deliberately mirrors BodyLOD.shader's ForwardBase `frag`: the same
// saturate(dot(normal, lightDir)) with the same `diff * 0.7 + 0.3` ambient floor, so the
// ground stays in step with the terrain and buildings around it.
//
// Receives the main directional light's shadow (plan 113) and has a shadow-caster pass.
//
// Plan 224: the tarmac and both grass textures tile per metre in the site's horizontal plane
// (global matrix _PeriapsisSiteWorldToLocal, published by SpaceCenterController), not per mesh UV0:
// UV0 density differs ~40x between ground meshes (runway 0.5 texels/m, pad ground 19). Confidence [P]: a
// consistency argument over measured densities, not an observation of the reference's shader.
// The blend mask stays on UV1.
//
// Plan 124: a ForwardAdd pass adds the diffuse term of each extra light (a vehicle's spot and point
// lights) with the same albedo as the base pass. The original "no second light" reasoning held until parts
// carried lights of their own.
Shader "Periapsis/GroundSplat"
{
    Properties
    {
        _BlendMaskTexture ("Blend Mask", 2D) = "white" {}
        _NearGrassTexture ("Near Grass", 2D) = "white" {}
        _FarGrassTexture ("Far Grass", 2D) = "white" {}
        _TarmacTexture ("Tarmac", 2D) = "white" {}
        // Which mask channel drives the tarmac/grass split: 0 = R, 1 = G, 2 = B, 3 = A.
        // The mask is crunched data that cannot be inspected on the data side, so the channel
        // is a tunable, not an assumption — if the first choice reads inverted (field as tarmac,
        // runway as grass), change this in the Inspector rather than editing the shader.
        _MaskChannel ("Mask Channel (0=R,1=G,2=B,3=A)", Float) = 0
        _Cutoff ("Tarmac/Grass Cutoff", Float) = 0.5
        // Distance at which near grass has fully ramped into far grass, in world units.
        _FarGrassBlendDistance ("Far Grass Blend Distance", Float) = 125
        // Per-layer tiling in repeats per metre of the site plane (plan 224; the material's own
        // _Tiling/_NearGrassTiling/_FarGrassTiling scalars bind here; the texenv scale is deliberately
        // not threaded through, per 036f).
        _Tiling ("Tarmac Tiling", Float) = 1
        _NearGrassTiling ("Near Grass Tiling", Float) = 1
        _FarGrassTiling ("Far Grass Tiling", Float) = 1
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _GrassColor ("Grass Tint", Color) = (1, 1, 1, 1)
        _TarmacColor ("Tarmac Tint", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 100

        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            // Sun shadow receiving (plan 113).
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
                float3 worldPos : TEXCOORD3;
                // Named `pos` because the AutoLight shadow macros read it.
                float4 pos : SV_POSITION;
                SHADOW_COORDS(4)
                // Plan 224: position in the site's horizontal metre plane.
                float2 sitePos : TEXCOORD5;
            };

            sampler2D _BlendMaskTexture;
            sampler2D _NearGrassTexture;
            sampler2D _FarGrassTexture;
            sampler2D _TarmacTexture;
            half _MaskChannel;
            half _Cutoff;
            half _FarGrassBlendDistance;
            half _Tiling;
            half _NearGrassTiling;
            half _FarGrassTiling;
            fixed4 _Color;
            fixed4 _GrassColor;
            fixed4 _TarmacColor;
            float4x4 _PeriapsisSiteWorldToLocal;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.sitePos = mul(_PeriapsisSiteWorldToLocal, float4(o.worldPos, 1.0)).xz;
                o.uv = v.uv;
                o.uv1 = v.uv1;
                TRANSFER_SHADOW(o)
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // The mask is an aerial site plan (docs/14 §7.18) and is sampled in the ground
                // meshes' UV1 — a dedicated whole-site channel spanning ~[0,1] per mesh — so the
                // plan lands once across each surface. Sampling it in UV0 (the dense tiling UV)
                // tiles the entire site every ~1-2 m, which reads as heavy repeating (036f).
                fixed4 mask = tex2D(_BlendMaskTexture, i.uv1);
                half maskValue;
                if (_MaskChannel < 0.5) maskValue = mask.r;
                else if (_MaskChannel < 1.5) maskValue = mask.g;
                else if (_MaskChannel < 2.5) maskValue = mask.b;
                else maskValue = mask.a;

                // Soft tarmac/grass split so the boundary is not aliased. The default "white"
                // mask (no texture bound) is fully tarmac, tinted, never magenta or black.
                const half kSoftEdge = 0.05;
                half split = smoothstep(_Cutoff - kSoftEdge, _Cutoff + kSoftEdge, maskValue);

                // Plan 224: the three detail textures tile per metre in the site plane, not per mesh UV0.
                half4 tarmac = tex2D(_TarmacTexture, i.sitePos * _Tiling);
                half4 nearGrass = tex2D(_NearGrassTexture, i.sitePos * _NearGrassTiling);
                half4 farGrass = tex2D(_FarGrassTexture, i.sitePos * _FarGrassTiling);

                // Near grass fades into far grass with view distance (an invented behaviour
                // from _FarGrassBlendDistance, per 036f — the 2048 near detail reads as itself
                // up close and settles to the far texture at range). Epsilon-guard the divisor.
                half farWeight = saturate(
                    distance(_WorldSpaceCameraPos, i.worldPos) / max(_FarGrassBlendDistance, 1e-3));
                half4 grass = lerp(nearGrass, farGrass, farWeight);

                // Plan 182: _Color is the terrain tint (stock ground materials carry ~(0.64, 0.73, 0.17)); it
                // tints the grass only. Multiplied over the tarmac too, it turned the asphalt olive.
                fixed3 albedo = lerp(grass.rgb * _GrassColor.rgb * _Color.rgb, tarmac.rgb * _TarmacColor.rgb, split);

                float3 norm = normalize(i.worldNormal);
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                // Shadow scales the direct 0.7 term only; the 0.3 ambient floor stays.
                float diffuse = saturate(dot(norm, lightDir)) * SHADOW_ATTENUATION(i) * 0.7 + 0.3;

                return fixed4(albedo * diffuse, 1.0);
            }
            ENDCG
        }

        // Plan 124: extra lights (spot and point lights on vehicle parts). Diffuse only: albedo (identical to the
        // base pass) x light colour x N.L x attenuation. No ambient floor here; that belongs to ForwardBase.
        Pass
        {
            Tags { "LightMode"="ForwardAdd" }
            Blend One One
            ZWrite Off
            CGPROGRAM
            #pragma vertex vertAdd
            #pragma fragment fragAdd
            #pragma multi_compile_fwdadd
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"
            #include "AutoLight.cginc"

            struct appdataAdd
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
            };

            struct v2fAdd
            {
                float2 uv : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
                float3 worldPos : TEXCOORD3;
                // Named `pos` because the AutoLight macros read it.
                float4 pos : SV_POSITION;
                SHADOW_COORDS(4)
                float2 sitePos : TEXCOORD5;
            };

            sampler2D _BlendMaskTexture;
            sampler2D _NearGrassTexture;
            sampler2D _FarGrassTexture;
            sampler2D _TarmacTexture;
            half _MaskChannel;
            half _Cutoff;
            half _FarGrassBlendDistance;
            half _Tiling;
            half _NearGrassTiling;
            half _FarGrassTiling;
            fixed4 _Color;
            fixed4 _GrassColor;
            fixed4 _TarmacColor;
            float4x4 _PeriapsisSiteWorldToLocal;

            v2fAdd vertAdd(appdataAdd v)
            {
                v2fAdd o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.sitePos = mul(_PeriapsisSiteWorldToLocal, float4(o.worldPos, 1.0)).xz;
                o.uv = v.uv;
                o.uv1 = v.uv1;
                TRANSFER_SHADOW(o)
                return o;
            }

            fixed4 fragAdd(v2fAdd i) : SV_Target
            {
                // Albedo: the base pass's arithmetic, line for line.
                fixed4 mask = tex2D(_BlendMaskTexture, i.uv1);
                half maskValue;
                if (_MaskChannel < 0.5) maskValue = mask.r;
                else if (_MaskChannel < 1.5) maskValue = mask.g;
                else if (_MaskChannel < 2.5) maskValue = mask.b;
                else maskValue = mask.a;

                const half kSoftEdge = 0.05;
                half split = smoothstep(_Cutoff - kSoftEdge, _Cutoff + kSoftEdge, maskValue);

                half4 tarmac = tex2D(_TarmacTexture, i.sitePos * _Tiling);
                half4 nearGrass = tex2D(_NearGrassTexture, i.sitePos * _NearGrassTiling);
                half4 farGrass = tex2D(_FarGrassTexture, i.sitePos * _FarGrassTiling);
                half farWeight = saturate(
                    distance(_WorldSpaceCameraPos, i.worldPos) / max(_FarGrassBlendDistance, 1e-3));
                half4 grass = lerp(nearGrass, farGrass, farWeight);
                // Plan 182: _Color is the terrain tint (stock ground materials carry ~(0.64, 0.73, 0.17)); it
                // tints the grass only. Multiplied over the tarmac too, it turned the asphalt olive.
                fixed3 albedo = lerp(grass.rgb * _GrassColor.rgb * _Color.rgb, tarmac.rgb * _TarmacColor.rgb, split);

                float3 norm = normalize(i.worldNormal);
#ifndef USING_DIRECTIONAL_LIGHT
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz - i.worldPos);
#else
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
#endif
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                float ndl = saturate(dot(norm, lightDir));
                return fixed4(albedo * _LightColor0.rgb * (ndl * atten), 1.0);
            }
            ENDCG
        }

        // Shadow caster (plan 113). The ground is not displaced in this shader, so the stock caster
        // is exact. Also puts it into the camera depth texture, which the forward directional-light
        // shadow collection needs.
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"

            struct v2fShadow
            {
                V2F_SHADOW_CASTER;
            };

            v2fShadow vertShadow(appdata_base v)
            {
                v2fShadow o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }

            float4 fragShadow(v2fShadow i) : SV_Target
            {
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
}