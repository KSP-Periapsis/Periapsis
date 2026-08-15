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
        [Toggle(UNITY_PASS_BODYLOD_FLAT)] _ShowFlat("Show Flat (hold V)", Float) = 0
        [Toggle(HEIGHT_DEBUG)] _HeightDebug("Height Debug (greyscale)", Float) = 0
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
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                float3 worldTangent : TEXCOORD3;
                float3 worldBitangent : TEXCOORD4;
                float4 vertex : SV_POSITION;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            sampler2D _BumpMap;
            float4 _BumpMap_ST;
            half _NormalStrength;
            fixed4 _FlatColor;
            half _LodBlend;
            // Single-channel elevation map (plan 006 M1). _TexelSize is supplied by Unity for any
            // texture property; defaults to "black", which makes every gradient sample equal and
            // the perturbation below exactly zero.
            sampler2D _HeightMap;
            float4 _HeightMap_TexelSize;
            float _HeightGradientScale;

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);

                float3 worldTangent = UnityObjectToWorldDir(v.tangent.xyz);
                float tangentSign = v.tangent.w * unity_WorldTransformParams.w;
                o.worldTangent = worldTangent;
                o.worldBitangent = cross(o.worldNormal, worldTangent) * tangentSign;
                return o;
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
                float2 ny_nz = packedNormal.ga * 2.0 - 1.0;
                float nx = sqrt(max(0.0, 1.0 - dot(ny_nz, ny_nz)));
                float3 sampledNormal = normalize(float3(nx, ny_nz.x, ny_nz.y));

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

                // Diffuse (Lambert) with ambient floor
                float diff = saturate(dot(norm, lightDir));
                float diffuse = diff * 0.7 + 0.3;

                // Rim light uses geometric normal for consistent edge glow
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float ndotv = saturate(dot(geomNormal, viewDir));
                float rim = pow(1.0 - ndotv, 3.0) * 0.35;

#ifdef UNITY_PASS_BODYLOD_FLAT
                // Force flat color mode — ignore texture
                fixed3 flatLit = _FlatColor.rgb * diffuse + _FlatColor.rgb * rim;
                return fixed4(flatLit, 1.0);
#else
                // Textured path
                fixed4 texColor = tex2D(_MainTex, i.uv);
                fixed3 texLit = texColor.rgb * diffuse;

                // Flat color path with rim
                fixed3 flatLit = _FlatColor.rgb * diffuse + _FlatColor.rgb * rim;

                // Smooth blend between modes
                fixed3 finalColor = lerp(texLit, flatLit, _LodBlend);

                return fixed4(finalColor, 1.0);
#endif
            }
            ENDCG
        }

        // Forward add pass for extra lights
        Pass
        {
            Tags { "LightMode"="ForwardAdd" "Blend"="One One" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragAdd
            #pragma multi_compile _ UNITY_PASS_BODYLOD_FLAT
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float3 worldNormal : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldTangent : TEXCOORD2;
                float3 worldBitangent : TEXCOORD3;
                float2 uv : TEXCOORD4;
                float4 vertex : SV_POSITION;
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

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);

                float3 worldTangent = UnityObjectToWorldDir(v.tangent.xyz);
                float tangentSign = v.tangent.w * unity_WorldTransformParams.w;
                o.worldTangent = worldTangent;
                o.worldBitangent = cross(o.worldNormal, worldTangent) * tangentSign;
                return o;
            }

            fixed4 fragAdd(v2f i) : SV_Target
            {
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                float3 geomNormal = normalize(i.worldNormal);

                float normalInfluence = saturate((1.0 - _LodBlend) * _NormalStrength);
                float4 packedNormal = tex2D(_BumpMap, i.uv);
                float2 ny_nz = packedNormal.ga * 2.0 - 1.0;
                float nx = sqrt(max(0.0, 1.0 - dot(ny_nz, ny_nz)));
                float3 sampledNormal = normalize(float3(nx, ny_nz.x, ny_nz.y));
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

                float diff = saturate(dot(norm, lightDir));

#ifdef UNITY_PASS_BODYLOD_FLAT
                return fixed4(_FlatColor.rgb * diff, 1.0);
#else
                return fixed4(diff, 1.0);
#endif
            }
            ENDCG
        }
    }
}
