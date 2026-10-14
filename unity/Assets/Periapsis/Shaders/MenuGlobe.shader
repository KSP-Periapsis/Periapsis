// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// Decorative lit globe for the start menu, with colour grading applied to the albedo.
//
// Why this exists rather than reusing something:
//
//   * Standard was the previous choice and got the colour right but not rich. It is a PBR shader,
//     so it also samples the environment reflection cubemap for ambient specular — a broad,
//     almost directionless term that lifted the whole sphere, night side included, and read as a
//     grey dark limb and a bland globe. This shader has no specular term at all, so that class of
//     wash cannot come back regardless of scene reflection settings.
//   * Periapsis/BodyLOD is the world scene's body shader and expects quadsphere meshes: elevation
//     in metres on uv2, an elevation ramp behind the TERRAIN_COLOR keyword, and _LodBlend tier
//     blending. A decorative sphere supplies none of that. (Its ForwardAdd pass also returns
//     untinted white on the textured branch, which is a bug tracked separately — the additive
//     pass below deliberately modulates by albedo, which is what that one fails to do.)
//
// Grading happens on the ALBEDO, before lighting. That ordering matters: grading the final lit
// colour would push the terminator and the night side around too, crushing the falloff that makes
// the sphere read as a sphere. Saturation and contrast belong to the surface, not to the light.
Shader "Periapsis/MenuGlobe"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)

        // 1 = untouched. The shipped scaled-space albedo is pale by design (authored to sit behind
        // an atmosphere at distance), so it wants pushing well past 1 here. This is the knob a
        // uniform _Color multiply could never provide: it moves colours away from grey instead of
        // just removing channels.
        _Saturation ("Saturation", Range(0, 3)) = 1.55

        // 1 = untouched. Pivots around mid-grey, so it deepens the darks and lifts the lights
        // without changing overall exposure much.
        _Contrast ("Contrast", Range(0.5, 2.5)) = 1.2

        // Tiny self-lit floor so the night side is almost-but-not-quite black. The scene's flat
        // ambient adds to this; both are meant to stay very low.
        _AmbientFloor ("Ambient Floor", Range(0, 0.2)) = 0.015
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }

        CGINCLUDE
        #include "UnityCG.cginc"
        #include "Lighting.cginc"

        sampler2D _MainTex;
        float4 _MainTex_ST;
        fixed4 _Color;
        half _Saturation;
        half _Contrast;
        half _AmbientFloor;

        struct appdata
        {
            float4 vertex : POSITION;
            float3 normal : NORMAL;
            float2 uv : TEXCOORD0;
        };

        struct v2f
        {
            float4 pos : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 worldNormal : TEXCOORD1;
        };

        v2f vert(appdata v)
        {
            v2f o;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.uv = TRANSFORM_TEX(v.uv, _MainTex);
            o.worldNormal = UnityObjectToWorldNormal(v.normal);
            return o;
        }

        // Rec. 709 luma, so saturation pivots on perceived brightness rather than a flat channel
        // average — a flat average desaturates blues and greens unevenly and looks wrong on a
        // mostly blue-green surface.
        fixed3 GradeAlbedo(fixed3 c)
        {
            float luma = dot(c, float3(0.2126, 0.7152, 0.0722));
            c = lerp(luma.xxx, c, _Saturation);
            c = (c - 0.5) * _Contrast + 0.5;
            // Clamp after both operations, not between them: clamping early would flatten highlights
            // that the contrast step then has nothing left to work with.
            return saturate(c);
        }

        fixed3 SampleGradedAlbedo(float2 uv)
        {
            fixed3 albedo = tex2D(_MainTex, uv).rgb * _Color.rgb;
            return GradeAlbedo(albedo);
        }
        ENDCG

        // Main light: the key. Carries the ambient floor.
        Pass
        {
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase

            fixed4 frag(v2f i) : SV_Target
            {
                fixed3 albedo = SampleGradedAlbedo(i.uv);

                float3 n = normalize(i.worldNormal);
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                float ndl = saturate(dot(n, lightDir));

                fixed3 lit = albedo * ndl * _LightColor0.rgb;
                // UNITY_LIGHTMODEL_AMBIENT is the scene's flat ambient, which MenuBackdrop drives.
                fixed3 ambient = albedo * (_AmbientFloor + UNITY_LIGHTMODEL_AMBIENT.rgb);

                return fixed4(lit + ambient, 1.0);
            }
            ENDCG
        }

        // Additional lights: the dim fill. Modulated BY ALBEDO and with no ambient term of its own —
        // an additive pass that re-applied the ambient floor would double-count it per extra light,
        // and one that ignored albedo would add flat white (see the header note on BodyLOD).
        Pass
        {
            Tags { "LightMode" = "ForwardAdd" }
            Blend One One

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdadd

            fixed4 frag(v2f i) : SV_Target
            {
                fixed3 albedo = SampleGradedAlbedo(i.uv);

                float3 n = normalize(i.worldNormal);
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                float ndl = saturate(dot(n, lightDir));

                return fixed4(albedo * ndl * _LightColor0.rgb, 1.0);
            }
            ENDCG
        }
    }

    Fallback "Diffuse"
}
