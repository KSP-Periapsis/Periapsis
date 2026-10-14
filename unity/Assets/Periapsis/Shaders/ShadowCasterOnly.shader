// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// Periapsis/ShadowCasterOnly -- this project's own shader; no reconstruction or third-party source was consulted.
// A ShadowCaster pass plus an invisible ForwardBase pass, used on a child "shadow proxy" renderer (ShadowCastingMode.On, receiveShadows off) for meshes
// whose visible material (an original-engine scenery shader) has no caster pass of its own (plan 229).
// Optional alpha clip on _MainTex.a against _Cutoff for cutout materials; _Skip > 0.5 discards everything
// (a submesh that must not cast, e.g. a flat decal).
Shader "Periapsis/ShadowCasterOnly"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0
        _Skip ("Skip (1 = cast nothing)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        // Invisible forward pass: makes the renderer an ordinary opaque draw so it also takes part in the camera depth
        // texture (which screen-space directional shadows sample); it writes no colour and no depth.
        Pass
        {
            Name "FORWARD"
            Tags { "LightMode"="ForwardBase" }
            ColorMask 0
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 vert(float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
            fixed4 frag() : SV_Target { return 0; }
            ENDCG
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed _Cutoff;
            float _Skip;

            struct v2f
            {
                V2F_SHADOW_CASTER;
                float2 uv : TEXCOORD1;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                clip(0.5 - _Skip);
                if (_Cutoff > 0)
                    clip(tex2D(_MainTex, i.uv).a - _Cutoff);
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
}
