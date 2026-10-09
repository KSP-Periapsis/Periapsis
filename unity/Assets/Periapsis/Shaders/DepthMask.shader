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
