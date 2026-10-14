// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// Hover highlight silhouette for the space centre's clickable facilities (plan 037).
//
// A depth-tested hover glow, deliberately NOT an always-on-top marker (DebugMarker is
// `ZWrite Off` AND `ZTest Always`; this shader relies on the depth test for its look).
// It draws the inflated front-face shell of the geometry as a translucent additive glow:
//   - `Cull Back` keeps the shell's own front faces (facing the camera) and discards back
//     faces, so flat surfaces (roofs, ground pads) glow from above — the primary hub camera
//     angle. Previously `Cull Front` was used for a rim-only effect, but that produces an
//     outline invisible from above because the back faces of upward-inflated shells face down.
//   - `ZTest LEqual` hides the parts of the inflated shell that sit behind the object's
//     own front faces (the shell inflated inside the silhouette loses to the front faces'
//     depth) and draws only where the shell extends beyond or in front of the geometry.
//   - `Blend SrcAlpha One` + a facing-based alpha ramp give a soft glow: the alpha fades to
//     zero where the shell turns edge-on to the camera, so there are no hard edges, and the
//     low-alpha fill keeps the building visible through the highlight.
// Subtlety broken out here so it survives review: because the base building materials write
// depth (they are opaque Geometry-queue materials) and this one is rendered `Queue Overlay`
// with ZTest LEqual, the highlight lands on surfaces facing the camera while occluded
// portions behind the geometry are correctly hidden.
//
// The extrusion is done in world space on purpose. Site children carry non-unit, per-node
// scales (FlagPole 0.15, monolith00 8), so extruding in object space would be distorted by
// the parent's scale. Computing the shell in `unity_ObjectToWorld` space keeps one serialized
// metre-wide width uniform across the whole site regardless of parent scale.
Shader "Periapsis/BuildingOutline"
{
    Properties
    {
        _OutlineColor ("Outline Colour", Color) = (0, 1, 1, 1)
        _OutlineWidth ("Outline Width (world metres)", Float) = 1.0
        _OutlineAlpha ("Outline Alpha", Float) = 0.55
    }

    SubShader
    {
        Tags { "Queue"="Overlay" "IgnoreProjector"="True" "RenderType"="Transparent" }

        Pass
        {
            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha One

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _OutlineColor;
            float _OutlineWidth;
            float _OutlineAlpha;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
            };

            v2f vert(appdata v)
            {
                v2f o;
                float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 worldNormal = mul((float3x3)unity_ObjectToWorld, v.normal);
                if (length(worldNormal) < 1e-6)
                    worldNormal = float3(0, 1, 0);
                else
                    worldNormal = normalize(worldNormal);
                float3 shellPos = worldPos + worldNormal * _OutlineWidth;
                o.pos = UnityWorldToClipPos(shellPos);
                o.worldPos = shellPos;
                o.worldNormal = worldNormal;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Soft glow, no hard edges: fade with how directly the shell surface faces
                // the camera, so it ramps to zero at the silhouette where the inflated shell
                // goes edge-on. Translucent, additively blended (SrcAlpha One) so the
                // building reads through it and it reads as a glow rather than a fill.
                float facing = saturate(dot(normalize(i.worldNormal),
                    normalize(_WorldSpaceCameraPos - i.worldPos)));
                return fixed4(_OutlineColor.rgb, _OutlineColor.a * facing * _OutlineAlpha);
            }
            ENDCG
        }
    }
}