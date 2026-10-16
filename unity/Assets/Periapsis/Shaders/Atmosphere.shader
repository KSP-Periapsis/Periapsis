// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Atmosphere shell: additive single-scattering sky, drawn on a sphere that encloses the
// body. From orbit the rim glows; from the ground the back faces of the shell are the sky.
// The model lives in AtmosphereScatter.cginc. All positions are body-mesh-local (see that file).
Shader "Periapsis/Atmosphere"
{
    Properties
    {
        _CameraPosLocal ("Camera position (body-local)", Vector) = (0, 0, 0, 0)
        _SunDirLocal ("Sun direction (body-local, towards sun)", Vector) = (0, 1, 0, 0)
        _InnerRadius ("Inner radius (planet surface)", Float) = 0.5
        _OuterRadius ("Outer radius (top of atmosphere)", Float) = 0.6
        _InvWavelength4 ("1 / wavelength^4 (RGB)", Vector) = (5.6, 9.48, 19.7, 0)
        _KrESun ("Kr * ESun", Float) = 0.025
        _KmESun ("Km * ESun", Float) = 0.01
        _Kr4PI ("Kr * 4 * PI", Float) = 0.0314
        _Km4PI ("Km * 4 * PI", Float) = 0.01257
        _ScaleDepth ("Scale depth (fraction of shell)", Float) = 0.25
        _G ("Mie asymmetry g", Float) = -0.95
        _Samples ("In-scatter samples", Float) = 5
        _ViewExtinction ("View-path extinction multiplier, sun high", Float) = 1
        _ViewExtinctionLow ("View-path extinction multiplier, sun low", Float) = 1
        _SunHaloIntensity ("Sun halo intensity", Float) = 0
        _SunHaloSharpness ("Sun halo sharpness (cosine power)", Float) = 2000
        _Exposure ("Exposure (0 until AtmosphereShell.Refresh sets it: an unrefreshed shell draws nothing)", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "ForceNoShadowCasting" = "True"
        }
        LOD 100

        Pass
        {
            Blend One One
            ZWrite Off
            Cull Front

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "AtmosphereScatter.cginc"

            float4 _CameraPosLocal;
            float4 _SunDirLocal;
            float _InnerRadius;
            float _OuterRadius;
            float4 _InvWavelength4;
            float _KrESun;
            float _KmESun;
            float _Kr4PI;
            float _Km4PI;
            float _ScaleDepth;
            float _G;
            float _Samples;
            float _Exposure;
            float _ViewExtinction;
            float _ViewExtinctionLow;
            float _SunHaloIntensity;
            float _SunHaloSharpness;

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 bodyPos : TEXCOORD0; // body-mesh-local position of this shell point
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                // The shell mesh has radius AT_MESH_RADIUS in object space, and the shell
                // transform scales it by outer/inner relative to the body. _OuterRadius is
                // 0.5 * outer/inner, so this scale is _OuterRadius / AT_MESH_RADIUS.
                o.bodyPos = v.vertex.xyz * (_OuterRadius / AT_MESH_RADIUS);
                return o;
            }

            AtmosphereParams MakeParams()
            {
                AtmosphereParams p;
                p.cameraPos = _CameraPosLocal.xyz;
                p.sunDir = normalize(_SunDirLocal.xyz);
                p.innerR = _InnerRadius;
                p.outerR = _OuterRadius;
                p.invWavelength4 = _InvWavelength4.xyz;
                p.absorptionG = _InvWavelength4.w; // plan 305: the unused w carries the green absorption
                p.krESun = _KrESun;
                p.kmESun = _KmESun;
                p.kr4PI = _Kr4PI;
                p.km4PI = _Km4PI;
                p.scaleDepth = _ScaleDepth;
                p.g = _G;
                p.samples = (int)_Samples;
                p.viewExtinction = _ViewExtinction;
                p.viewExtinctionLow = _ViewExtinctionLow;
                return p;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                AtmosphereParams p = MakeParams();
                float3 toFragment = i.bodyPos - p.cameraPos;
                float tMax = length(toFragment);
                if (tMax < 1e-6)
                {
                    return fixed4(0, 0, 0, 1);
                }
                float3 dir = toFragment / tMax;
                float3 radiance = AtmSkyRadiance(dir, tMax, p);
                // The halo is drawn only where the view ray reaches the sky, not where it ends on the ground.
                float g0, g1;
                bool hitsGround = AtmRaySphere(p.cameraPos, dir, p.innerR, g0, g1) && g0 > 0.0;
                if (!hitsGround)
                {
                    radiance += AtmSunHalo(dir, p, _SunHaloIntensity, _SunHaloSharpness);
                }
                // Tone map: 1 - exp(-exposure * c) keeps bright limbs from clipping.
                float3 colour = 1.0 - exp(-_Exposure * radiance);
                return fixed4(colour, 1.0);
            }
            ENDCG
        }
    }
}
