// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
Shader "Periapsis/DepthMask"
{
    SubShader
    {
        Tags { "Queue"="Geometry-10" "RenderType"="Opaque" "IgnoreProjector"="True" }
        Pass
        {
            ColorMask 0
            ZWrite On
            ZTest LEqual
            Cull Back
        }
    }
}
