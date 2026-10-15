// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Procedural engine plume (plan 241). Project-authored: drawn on a flared tube along the mesh's local -Y, additive,
// with a bright core seen through the middle of the tube (view-angle falloff), a hot zone at the nozzle, an
// optional shock-diamond pattern in dense air, and scrolling value noise for the flicker. No textures, so it runs the
// same on every platform and needs nothing from the install.
Shader "Periapsis/EnginePlume"
{
    Properties
    {
        _CoreColor ("Core colour", Color) = (1, 0.9, 0.7, 1)
        _EdgeColor ("Edge colour", Color) = (1, 0.5, 0.1, 1)
        _Intensity ("Intensity", Float) = 1
        _Diamonds ("Shock diamond strength (0 in vacuum)", Float) = 0
        _DiamondCount ("Shock diamonds along the plume", Float) = 5
        _NoiseSpeed ("Noise scroll speed", Float) = 3
        _Spread ("Tail radius / nozzle radius", Float) = 1.5
    }

    SubShader
    {
        Tags { "Queue" = "Transparent+10" "RenderType" = "Transparent" "IgnoreProjector" = "True" "ForceNoShadowCasting" = "True" }
        LOD 100

        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            fixed4 _CoreColor;
            fixed4 _EdgeColor;
            float _Intensity;
            float _Diamonds;
            float _DiamondCount;
            float _NoiseSpeed;
            float _Spread;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0; // x = around (0..1), y = along (0 at the nozzle, 1 at the tail)
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float facing : TEXCOORD1; // |cos| between the surface normal and the view ray
            };

            v2f vert(appdata v)
            {
                v2f o;
                // The mesh is a unit tube along -Y; widen it towards the tail (uv.y = 1), curving out like a plume.
                float flare = lerp(1.0, _Spread, sqrt(saturate(v.uv.y)));
                // Sea-level cells (owner review): the plume leaves the nozzle under-expanded, swells, and is pinched back
                // at each shock diamond, so between diamonds it bulges into rounded cells. Diamonds sit where
                // cos(along * count * 2 pi) = 1 (the fragment's bands), so the bulge peaks halfway between them.
                float cellPhase = v.uv.y * _DiamondCount;
                float cell = sin(frac(cellPhase) * 3.14159265);
                float cellFade = saturate(1.0 - v.uv.y * 1.4);
                flare *= 1.0 + 0.4 * saturate(_Diamonds / 1.5) * cell * cell * cellFade;
                v.vertex.xz *= flare;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 worldNormal = normalize(UnityObjectToWorldNormal(v.normal));
                float3 viewDir = normalize(_WorldSpaceCameraPos - worldPos);
                o.facing = abs(dot(worldNormal, viewDir));
                return o;
            }

            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float along = saturate(i.uv.y);
                // Seen face-on the tube shows its middle: the core. Seen edge-on it shows its rim: thin and faint.
                float core = pow(saturate(i.facing), 0.6);
                // Fade along the plume, with a hot zone right at the nozzle.
                float fade = pow(saturate(1.0 - along), 1.6);
                float hot = exp(-along * 10.0);
                // Flicker: two octaves of noise scrolled downstream.
                float2 p = float2(i.uv.x * 6.0, along * 4.0 - _Time.y * _NoiseSpeed);
                float n = 0.65 + 0.35 * (0.6 * ValueNoise(p) + 0.4 * ValueNoise(p * 2.3 + 7.1));
                // Shock diamonds: bright bands that fade along the plume.
                float bands = 0.5 + 0.5 * cos(along * _DiamondCount * 6.2831853);
                float diamonds = 1.0 + _Diamonds * pow(saturate(bands), 6.0) * (1.0 - along);
                float3 colour = lerp(_EdgeColor.rgb, _CoreColor.rgb, saturate(core + hot));
                // Soft silhouette: fade to nothing where the view grazes the tube, so the plume reads as glowing gas, not a
                // lit cone (owner review of plan 241).
                float edge = smoothstep(0.0, 0.45, saturate(i.facing));
                float brightness = _Intensity * edge * (fade * (0.35 + 0.65 * core) * n * diamonds + hot * 1.5 * core);
                // Every pow() input is saturated and the output clamped: pow() of a value rounded just below zero is NaN, which
                // the blend writes as black (the dark streaks along plume edges, owner review of plan 241).
                return fixed4(max(colour * brightness, 0.0), 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
