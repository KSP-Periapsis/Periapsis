// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
Shader "Periapsis/BodyLOD"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _NormalStrength ("Normal Strength", Range(0, 2)) = 1.0
        _HeightMap ("Elevation Map", 2D) = "black" {}
        _HeightGradientScale ("Height Gradient Scale", Float) = 0
        _FlatColor ("Flat Color", Color) = (0.5, 0.5, 0.5, 1)
        _LodBlend ("Lod Blend (0=textured, 1=flat)", Range(0, 1)) = 0
        // Brightness of the side facing away from the sun ([H] our choice). The day side keeps the
        // old 0.3 ambient floor; it used to apply to the night side too, which read as lit.
        _NightFloor ("Night-side floor", Range(0, 0.3)) = 0.05

        // Elevation-driven terrain ramp (plan 009 Solution A). Four band tints keyed to three
        // metre-valued thresholds, read per-vertex from the mesh's second UV channel. Original
        // colour design, tuned by eye against the elevation range plan 006 §4 established for the
        // home body (roughly -1,500 m to +3,500 m) — not derived from anything decoded.
        // Only consumed when the TERRAIN_COLOR keyword is on; these defaults stand alone so the
        // shader renders sensibly before BodyRenderer sets anything per-body, exactly as
        // _HeightMap's "black" and _HeightGradientScale's 0 do for the elevation-map path.
        _ShoreColor ("Terrain Shore/Seafloor Color", Color) = (0.72, 0.66, 0.52, 1)
        _LowlandColor ("Terrain Lowland Color", Color) = (0.28, 0.44, 0.22, 1)
        _HighlandColor ("Terrain Highland Color", Color) = (0.44, 0.40, 0.34, 1)
        _SnowColor ("Terrain Snow Color", Color) = (0.94, 0.95, 0.96, 1)
        // Each threshold is the elevation in metres at which the band it names is fully reached;
        // the band below fades into it linearly from the previous threshold (0 m — sea level — is
        // the implicit anchor of the shore tint, matching the sea-level radius plan 009 Solution B
        // puts the water surface at). Must be strictly increasing; equal or inverted values are
        // clamped harmlessly by the epsilon in TerrainRampAlbedo rather than dividing by zero.
        _LowlandHeight ("Terrain Lowland Height (m)", Float) = 50
        _HighlandHeight ("Terrain Highland Height (m)", Float) = 800
        _SnowHeight ("Terrain Snow Height (m)", Float) = 2000

        [Toggle(UNITY_PASS_BODYLOD_FLAT)] _ShowFlat("Show Flat (hold V)", Float) = 0
        [Toggle(HEIGHT_DEBUG)] _HeightDebug("Height Debug (greyscale)", Float) = 0
        // Plan 240 block 4: aerial-perspective haze. 0 unless AtmosphereShell.ApplyHaze sets it (the other
        // _Atmo* uniforms are set from script; see the forward-base pass).
        _AtmoEnabled ("Atmosphere haze on (set by script)", Float) = 0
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
            #pragma multi_compile _ UNITY_PASS_BODYLOD_FLAT
            #pragma multi_compile _ HEIGHT_DEBUG
            #pragma multi_compile _ TERRAIN_COLOR
            // Sun shadow receiving (plan 113). Adds the SHADOWS_SCREEN / cascade variants; a renderer
            // with receiveShadows off (the planet spheres) compiles to the no-shadow variant, so
            // SHADOW_ATTENUATION is 1 for it and the planet look is unchanged.
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"
            #include "AutoLight.cginc"
            #include "AtmosphereScatter.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                // Second UV channel. Unity binds a mesh's uv2 to TEXCOORD1 by its own convention;
                // QuadsphereMeshBuilder writes the raw, un-exaggerated per-vertex elevation in
                // metres into .x there (plan 009 Solution A). Zero on any mesh that doesn't set
                // uv2, which lands the ramp on its shore tint rather than misbehaving.
                float2 uv2 : TEXCOORD1;
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                float3 worldTangent : TEXCOORD3;
                float3 worldBitangent : TEXCOORD4;
                // Interpolated per-vertex elevation in metres; consumed only under TERRAIN_COLOR.
                float elevation : TEXCOORD5;
                // Named `pos` because the AutoLight shadow macros read it.
                float4 pos : SV_POSITION;
                SHADOW_COORDS(6)
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            sampler2D _BumpMap;
            float4 _BumpMap_ST;
            half _NormalStrength;
            fixed4 _FlatColor;
            half _LodBlend;
            half _NightFloor;
            // Single-channel elevation map (plan 006 M1). _TexelSize is supplied by Unity for any
            // texture property; defaults to "black", which makes every gradient sample equal and
            // the perturbation below exactly zero.
            sampler2D _HeightMap;
            float4 _HeightMap_TexelSize;
            float _HeightGradientScale;
            // Terrain ramp (plan 009 Solution A) — see the Properties block for the contract.
            fixed4 _ShoreColor;
            fixed4 _LowlandColor;
            fixed4 _HighlandColor;
            fixed4 _SnowColor;
            float _LowlandHeight;
            float _HighlandHeight;
            float _SnowHeight;

            // Piecewise-linear elevation ramp, written as three sequential lerps rather than a
            // branch per band. Each lerp's parameter saturates to 1 once the elevation passes that
            // band's upper threshold, so the later lerps overwrite the earlier result exactly — the
            // sequence is equivalent to selecting the band the elevation falls in and lerping
            // between that band's two endpoint colours, with no discontinuity at any threshold.
            // Below 0 m every parameter is 0 and the result is _ShoreColor; above _SnowHeight every
            // parameter is 1 and the result is _SnowColor.
            // The epsilon keeps a mis-set (equal or inverted) pair of thresholds from dividing by
            // zero; it degrades to a hard step at the threshold instead of producing NaNs.
            fixed3 TerrainRampAlbedo(float elevationMetres)
            {
                const float kMinBandWidth = 1e-3;
                fixed3 albedo = _ShoreColor.rgb;
                albedo = lerp(albedo, _LowlandColor.rgb,
                    saturate(elevationMetres / max(_LowlandHeight, kMinBandWidth)));
                albedo = lerp(albedo, _HighlandColor.rgb,
                    saturate((elevationMetres - _LowlandHeight) / max(_HighlandHeight - _LowlandHeight, kMinBandWidth)));
                albedo = lerp(albedo, _SnowColor.rgb,
                    saturate((elevationMetres - _HighlandHeight) / max(_SnowHeight - _HighlandHeight, kMinBandWidth)));
                return albedo;
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                // Raw metres — deliberately not run through TRANSFORM_TEX, which is a texture
                // tiling/offset transform and has nothing to do with this channel.
                o.elevation = v.uv2.x;

                float3 worldTangent = UnityObjectToWorldDir(v.tangent.xyz);
                float tangentSign = v.tangent.w * unity_WorldTransformParams.w;
                o.worldTangent = worldTangent;
                o.worldBitangent = cross(o.worldNormal, worldTangent) * tangentSign;
                TRANSFER_SHADOW(o)
                return o;
            }

            // Aerial-perspective haze (plan 240 block 4). AtmosphereShell.ApplyHaze sets these per body material;
            // the material is shared with the quadtree chunks, so the terrain gets the same haze. The positions are
            // in body-local space (radius 0.5), via _AtmoWorldToBody, so chunks parented under the spin work too.
            float _AtmoEnabled;
            float4x4 _AtmoWorldToBody;
            float4 _AtmoCameraPosLocal;
            float4 _AtmoSunDirLocal;
            float _AtmoInnerRadius;
            float _AtmoOuterRadius;
            float4 _AtmoInvWavelength4;
            float _AtmoKrESun;
            float _AtmoKmESun;
            float _AtmoKr4PI;
            float _AtmoKm4PI;
            float _AtmoScaleDepth;
            float _AtmoHazeG;
            float _AtmoSamples;
            float _AtmoViewExtinction;
            float _AtmoViewExtinctionLow;

            fixed4 ApplyAtmoHaze(fixed4 c, float3 worldPos)
            {
                if (_AtmoEnabled < 0.5)
                {
                    return c;
                }
                AtmosphereParams p;
                p.cameraPos = _AtmoCameraPosLocal.xyz;
                p.sunDir = normalize(_AtmoSunDirLocal.xyz);
                p.innerR = _AtmoInnerRadius;
                p.outerR = _AtmoOuterRadius;
                p.invWavelength4 = _AtmoInvWavelength4.xyz;
                p.absorptionG = _AtmoInvWavelength4.w; // plan 305: the unused w carries the green absorption
                p.krESun = _AtmoKrESun;
                p.kmESun = _AtmoKmESun;
                p.kr4PI = _AtmoKr4PI;
                p.km4PI = _AtmoKm4PI;
                p.scaleDepth = _AtmoScaleDepth;
                p.g = _AtmoHazeG;
                p.samples = (int)_AtmoSamples;
                p.viewExtinction = _AtmoViewExtinction;
                p.viewExtinctionLow = _AtmoViewExtinctionLow;
                float3 surfacePos = mul(_AtmoWorldToBody, float4(worldPos, 1.0)).xyz;
                float3 transmittance;
                float3 inscatter = AtmAerialPerspective(p.cameraPos, surfacePos, p, transmittance);
                float3 lit = c.rgb * transmittance + (1.0 - exp(-inscatter));
                return fixed4(lit, c.a);
            }

            fixed4 frag(v2f i) : SV_Target
            {
#ifdef HEIGHT_DEBUG
                // Raw elevation map as unlit greyscale. This exists to settle row order and
                // longitude origin against the already-working diffuse texture (plan 006,
                // implementation order step 3) — it is a sanity check, not a render mode.
                fixed rawHeight = tex2D(_HeightMap, i.uv).r;
                return fixed4(rawHeight, rawHeight, rawHeight, 1.0);
#endif
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                float3 geomNormal = normalize(i.worldNormal);

                // Reconstruct world-space normal from tangent-space normal map.
                // Normal influence fades with _LodBlend so flat mode uses geometric normal.
                float normalInfluence = saturate((1.0 - _LodBlend) * _NormalStrength);

                // Default "bump" texture (0.5, 0.5, 1.0) reconstructs to flat (0,0,1),
                // so this path is safe even when no normal map is assigned.
                float4 packedNormal = tex2D(_BumpMap, i.uv);
                // DXT5nm layout: x in alpha, y in green, z reconstructed (measured on the shipped
                // scaled-space map: R = 1 everywhere, G = B, mean 0.5). CORRECTION (plan 077 review):
                // this read (reconstructed, g, a), so a flat texel decoded to (1, 0, 0) — a normal
                // lying in the surface — and the planet's lighting followed the map instead of the
                // sun: the night side lit up in map view (owner, 2026-10-08).
                float2 nxy = packedNormal.ag * 2.0 - 1.0;
                float nz = sqrt(max(0.0, 1.0 - dot(nxy, nxy)));
                float3 sampledNormal = normalize(float3(nxy.x, nxy.y, nz));

                // Blend between flat tangent normal and sampled, then transform to world
                float3 tangentNormal = lerp(float3(0, 0, 1), sampledNormal, normalInfluence);

                // Height-derived detail normal, composed on top of the shipped scaled-space normal
                // rather than replacing it — the two describe relief at different scales (plan 006 M1).
                // Central differences on the elevation map; (hL - hR) is proportional to -dh/du and
                // (hD - hU) to -dh/dv, which is the standard heightfield normal (-dh/dx, -dh/dy, 1).
                // The 2-texel sample spacing and the texel->metres factor are both folded into
                // _HeightGradientScale on the CPU (BodyRenderer.ComputeHeightGradientScale).
                // Perturbing xy and leaving z alone is the partial-derivative form of normal
                // blending; the existing normalize(mul(tangentNormal, tbn)) below renormalizes.
                // With the default "black" map every sample is 0, so the added term is exactly
                // float2(0, 0) and tangentNormal is bit-identical to the line above.
                float hL = tex2D(_HeightMap, i.uv - float2(_HeightMap_TexelSize.x, 0)).r;
                float hR = tex2D(_HeightMap, i.uv + float2(_HeightMap_TexelSize.x, 0)).r;
                float hD = tex2D(_HeightMap, i.uv - float2(0, _HeightMap_TexelSize.y)).r;
                float hU = tex2D(_HeightMap, i.uv + float2(0, _HeightMap_TexelSize.y)).r;
                // Fades with normalInfluence, so the flat distant path is untouched exactly as the
                // scaled-space normal is.
                float2 heightGradient = float2(hL - hR, hD - hU) * (_HeightGradientScale * normalInfluence);
                tangentNormal = float3(tangentNormal.xy + heightGradient, tangentNormal.z);

                float3x3 tbn;
                tbn[0] = i.worldTangent;
                tbn[1] = i.worldBitangent;
                tbn[2] = geomNormal;
                float3 norm = normalize(mul(tangentNormal, tbn));

                // Diffuse (Lambert) with an ambient floor on the DAY side only, eased across a soft
                // terminator band; the night side keeps _NightFloor. The light's intensity scales
                // everything above that floor, so a sun hidden from the craft (BodyRenderer fades
                // the light) darkens the terrain too — this shader used to read only the direction.
                // (Owner, 2026-10-08: the night side in map view looked lit.)
                // The sun's shadow scales the direct term only (not the ambient floor, not the rim).
                float shadowAtten = SHADOW_ATTENUATION(i);
                float diff = saturate(dot(norm, lightDir)) * shadowAtten;
                float dayside = smoothstep(-0.15, 0.15, dot(geomNormal, lightDir));
                float lightI = max(max(_LightColor0.r, _LightColor0.g), _LightColor0.b);
                float diffuse = _NightFloor
                    + (diff * 0.7 + lerp(_NightFloor, 0.3, dayside) - _NightFloor) * lightI;

                // Rim light uses geometric normal for consistent edge glow — on the lit side only.
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float ndotv = saturate(dot(geomNormal, viewDir));
                float rim = pow(1.0 - ndotv, 3.0) * 0.35 * dayside * lightI;

#ifdef TERRAIN_COLOR
                // Elevation ramp path (plan 009 Solution A). This takes priority over both the
                // flat and textured branches below — the ramp replaces the albedo source only, so
                // the diffuse and rim terms are applied exactly as flatLit does, and everything
                // above (HEIGHT_DEBUG early-out, height-gradient normal, TBN) is untouched.
                fixed3 rampAlbedo = TerrainRampAlbedo(i.elevation);
                // Close-range ramp is darker than the scaled-space albedo; lift the
                // ambient floor so the switch at 10 km is not a cave.
                float rampDiffuse = _NightFloor
                    + (diff * 0.55 + lerp(_NightFloor, 0.5, dayside) - _NightFloor) * lightI;
                fixed3 rampLit = rampAlbedo * rampDiffuse + rampAlbedo * rim;
                return ApplyAtmoHaze(fixed4(rampLit, 1.0), i.worldPos);
#endif

#ifdef UNITY_PASS_BODYLOD_FLAT
                // Force flat color mode — ignore texture
                fixed3 flatLit = _FlatColor.rgb * diffuse + _FlatColor.rgb * rim;
                return ApplyAtmoHaze(fixed4(flatLit, 1.0), i.worldPos);
#else
                // Textured path
                fixed4 texColor = tex2D(_MainTex, i.uv);
                fixed3 texLit = texColor.rgb * diffuse;

                // Flat color path with rim
                fixed3 flatLit = _FlatColor.rgb * diffuse + _FlatColor.rgb * rim;

                // Smooth blend between modes
                fixed3 finalColor = lerp(texLit, flatLit, _LodBlend);

                return ApplyAtmoHaze(fixed4(finalColor, 1.0), i.worldPos);
#endif
            }
            ENDCG
        }

        // Forward add pass for extra lights (plan 124: blend state, light direction, colour and attenuation
        // were missing, so no extra light ever added anything; fixed). Terrain only: the ramp path adds
        // albedo x light colour x N.L x attenuation. The planet-sphere variants add nothing.
        Pass
        {
            Tags { "LightMode"="ForwardAdd" }
            Blend One One
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragAdd
            #pragma multi_compile_fwdadd
            #pragma multi_compile _ UNITY_PASS_BODYLOD_FLAT
            #pragma multi_compile _ TERRAIN_COLOR
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"
            #include "AutoLight.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                // See the ForwardBase pass for the uv2 contract; extra lights must derive the same
                // albedo as the base pass or the ramp would only be visible under the main light.
                float2 uv2 : TEXCOORD1;
            };

            struct v2f
            {
                float3 worldNormal : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldTangent : TEXCOORD2;
                float3 worldBitangent : TEXCOORD3;
                float2 uv : TEXCOORD4;
                float elevation : TEXCOORD5;
                // Named `pos` because the AutoLight macros read it.
                float4 pos : SV_POSITION;
                SHADOW_COORDS(6)
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            sampler2D _BumpMap;
            float4 _BumpMap_ST;
            half _NormalStrength;
            fixed4 _FlatColor;
            half _LodBlend;
            // See the ForwardBase pass for the elevation-map contract; extra lights must agree
            // with the base pass's normal or relief would only appear under the main light.
            sampler2D _HeightMap;
            float4 _HeightMap_TexelSize;
            float _HeightGradientScale;
            // Terrain ramp — identical uniforms and identical ramp function to the ForwardBase
            // pass; see there for the derivation and the threshold contract.
            fixed4 _ShoreColor;
            fixed4 _LowlandColor;
            fixed4 _HighlandColor;
            fixed4 _SnowColor;
            float _LowlandHeight;
            float _HighlandHeight;
            float _SnowHeight;

            fixed3 TerrainRampAlbedo(float elevationMetres)
            {
                const float kMinBandWidth = 1e-3;
                fixed3 albedo = _ShoreColor.rgb;
                albedo = lerp(albedo, _LowlandColor.rgb,
                    saturate(elevationMetres / max(_LowlandHeight, kMinBandWidth)));
                albedo = lerp(albedo, _HighlandColor.rgb,
                    saturate((elevationMetres - _LowlandHeight) / max(_HighlandHeight - _LowlandHeight, kMinBandWidth)));
                albedo = lerp(albedo, _SnowColor.rgb,
                    saturate((elevationMetres - _HighlandHeight) / max(_SnowHeight - _HighlandHeight, kMinBandWidth)));
                return albedo;
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.elevation = v.uv2.x;

                float3 worldTangent = UnityObjectToWorldDir(v.tangent.xyz);
                float tangentSign = v.tangent.w * unity_WorldTransformParams.w;
                o.worldTangent = worldTangent;
                o.worldBitangent = cross(o.worldNormal, worldTangent) * tangentSign;
                TRANSFER_SHADOW(o)
                return o;
            }

            fixed4 fragAdd(v2f i) : SV_Target
            {
#ifndef USING_DIRECTIONAL_LIGHT
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz - i.worldPos);
#else
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
#endif
                float3 geomNormal = normalize(i.worldNormal);

                float normalInfluence = saturate((1.0 - _LodBlend) * _NormalStrength);
                float4 packedNormal = tex2D(_BumpMap, i.uv);
                // DXT5nm layout: x in alpha, y in green, z reconstructed (measured on the shipped
                // scaled-space map: R = 1 everywhere, G = B, mean 0.5). CORRECTION (plan 077 review):
                // this read (reconstructed, g, a), so a flat texel decoded to (1, 0, 0) — a normal
                // lying in the surface — and the planet's lighting followed the map instead of the
                // sun: the night side lit up in map view (owner, 2026-10-08).
                float2 nxy = packedNormal.ag * 2.0 - 1.0;
                float nz = sqrt(max(0.0, 1.0 - dot(nxy, nxy)));
                float3 sampledNormal = normalize(float3(nxy.x, nxy.y, nz));
                float3 tangentNormal = lerp(float3(0, 0, 1), sampledNormal, normalInfluence);

                // Height-derived detail normal — identical composition to the ForwardBase pass.
                float hL = tex2D(_HeightMap, i.uv - float2(_HeightMap_TexelSize.x, 0)).r;
                float hR = tex2D(_HeightMap, i.uv + float2(_HeightMap_TexelSize.x, 0)).r;
                float hD = tex2D(_HeightMap, i.uv - float2(0, _HeightMap_TexelSize.y)).r;
                float hU = tex2D(_HeightMap, i.uv + float2(0, _HeightMap_TexelSize.y)).r;
                float2 heightGradient = float2(hL - hR, hD - hU) * (_HeightGradientScale * normalInfluence);
                tangentNormal = float3(tangentNormal.xy + heightGradient, tangentNormal.z);

                float3x3 tbn;
                tbn[0] = i.worldTangent;
                tbn[1] = i.worldBitangent;
                tbn[2] = geomNormal;
                float3 norm = normalize(mul(tangentNormal, tbn));

#ifdef TERRAIN_COLOR
                // Additive contribution of this extra light against the ramp albedo (no ambient floor and
                // no rim in an additive pass; those belong to ForwardBase and would be double-counted).
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                float diff = saturate(dot(norm, lightDir)) * atten;
                return fixed4(TerrainRampAlbedo(i.elevation) * _LightColor0.rgb * diff, 1.0);
#else
                // Planet spheres: nothing to add (their look is the base pass alone).
                return fixed4(0, 0, 0, 1.0);
#endif
            }
            ENDCG
        }

        // Shadow caster (plan 113). Vertices are not displaced in this shader, so the stock
        // caster is exact. Also puts terrain chunks into the camera depth texture, which the
        // forward directional-light shadow collection needs.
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
