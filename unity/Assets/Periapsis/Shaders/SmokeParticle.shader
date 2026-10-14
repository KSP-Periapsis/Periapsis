// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Smoke particle (plan 242). Project-authored: alpha-blended soft puff, particle vertex colour times a light colour the
// SmokeEffects script sets from the sun (so smoke greys out at dusk and goes dark at night). Texture is a puff generated
// at run time; nothing from the install.
Shader "Periapsis/SmokeParticle"
{
    Properties
    {
        _MainTex ("Puff", 2D) = "white" {}
        _LightColor ("Light colour", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Transparent+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" "ForceNoShadowCasting" = "True" }
        LOD 100

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _LightColor;

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 puff = tex2D(_MainTex, i.uv);
                fixed4 c = i.color * puff;
                c.rgb *= _LightColor.rgb;
                return c;
            }
            ENDCG
        }
    }
    FallBack Off
}
