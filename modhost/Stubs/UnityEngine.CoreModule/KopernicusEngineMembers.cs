// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using UnityEngine;

// Plan 1887: the stand-in members and types the Kopernicus body path (Configuration, Components and the callees in Kopernicus.dll) names. Generated from
// the census (ModLoadCensusTests, PERIAPSIS_BODY_GAPS_OUT): one partial declaration per owner, neutral bodies, names and signatures as the census reads them.

namespace Unity.Jobs
{
    public partial class IJobParallelForExtensions
    {
    }

}

namespace UnityEngine
{
    public partial class Camera
    {
        public void RemoveCommandBuffer(UnityEngine.Rendering.CameraEvent p0, UnityEngine.Rendering.CommandBuffer p1) { }
        public UnityEngine.RenderTexture get_activeTexture() { return default; }
    }

    public partial struct Color
    {
        public float get_Item(int p0) { return default; }
    }

    public partial class Component
    {
    }

    public partial class GameObject
    {
    }

    public partial class GL
    {
        public static void set_wireframe(bool p0) { }
    }

    public partial class Light
    {
        public void AddCommandBuffer(UnityEngine.Rendering.LightEvent p0, UnityEngine.Rendering.CommandBuffer p1) { }
        public void RemoveCommandBuffer(UnityEngine.Rendering.LightEvent p0, UnityEngine.Rendering.CommandBuffer p1) { }
        public float get_bounceIntensity() { return default; }
        public UnityEngine.Vector4 get_boundingSphereOverride() { return default; }
        public float get_colorTemperature() { return default; }
        public float get_cookieSize() { return default; }
        public UnityEngine.Flare get_flare() { return default; }
        public float get_innerSpotAngle() { return default; }
        public float[] get_layerShadowCullDistances() { return System.Array.Empty<float>(); }
        public UnityEngine.LightShadowCasterMode get_lightShadowCasterMode() { return default; }
        public int get_renderingLayerMask() { return default; }
        public float get_shadowNearPlane() { return default; }
        public UnityEngine.Rendering.LightShadowResolution get_shadowResolution() { return default; }
        public float get_spotAngle() { return default; }
        public bool get_useBoundingSphereOverride() { return default; }
        public void set_bounceIntensity(float p0) { }
        public void set_boundingSphereOverride(UnityEngine.Vector4 p0) { }
        public void set_colorTemperature(float p0) { }
        public void set_cookieSize(float p0) { }
        public void set_flare(UnityEngine.Flare p0) { }
        public void set_innerSpotAngle(float p0) { }
        public void set_layerShadowCullDistances(float[] p0) { }
        public void set_lightShadowCasterMode(UnityEngine.LightShadowCasterMode p0) { }
        public void set_renderingLayerMask(int p0) { }
        public void set_shadowNearPlane(float p0) { }
        public void set_shadowResolution(UnityEngine.Rendering.LightShadowResolution p0) { }
        public void set_spotAngle(float p0) { }
        public void set_useBoundingSphereOverride(bool p0) { }
    }

    public enum LightShadowCasterMode { }
    public partial class Material
    {
        public Material(string p0) { }
        public void CopyPropertiesFromMaterial(UnityEngine.Material p0) { }
        public UnityEngine.Color GetColor(int p0) { return default; }
        public int GetInt(string p0) { return default; }
        public UnityEngine.Vector2 GetTextureOffset(int p0) { return default; }
        public UnityEngine.Vector2 GetTextureScale(int p0) { return default; }
        public UnityEngine.Vector4 GetVector(int p0) { return default; }
        public void SetInt(string p0, int p1) { }
        public void SetOverrideTag(string p0, string p1) { }
        public void SetVector(int p0, UnityEngine.Vector4 p1) { }
    }

    public partial class Mesh
    {
        public void Optimize() { }
        public UnityEngine.Color[] get_colors() { return System.Array.Empty<UnityEngine.Color>(); }
        public UnityEngine.Vector2[] get_uv2() { return System.Array.Empty<UnityEngine.Vector2>(); }
        public void set_colors(UnityEngine.Color[] p0) { }
        public void set_uv2(UnityEngine.Vector2[] p0) { }
    }

    public partial class Object
    {
    }

    public partial class Projector
    {
        public UnityEngine.Material get_material() { return default; }
    }

    public partial class RenderTexture
    {
        public void set_volumeDepth(int p0) { }
    }

    public partial class Shader
    {
        public int FindPropertyIndex(string p0) { return default; }
        public UnityEngine.Vector2 GetPropertyRangeLimits(int p0) { return default; }
        public UnityEngine.Rendering.TextureDimension GetPropertyTextureDimension(int p0) { return default; }
        public UnityEngine.Rendering.ShaderPropertyType GetPropertyType(int p0) { return default; }
    }

    public partial class SkinnedMeshRenderer
    {
        public UnityEngine.Transform get_rootBone() { return default; }
        public void set_rootBone(UnityEngine.Transform p0) { }
    }

    public partial class Texture
    {
        public bool ValidateFormat(UnityEngine.TextureFormat p0) { return default; }
        public void set_mipMapBias(float p0) { }
    }

    public partial class Texture2D
    {
        public Texture2D(int p0, int p1, UnityEngine.TextureFormat p2, bool p3, bool p4) { }
        public UnityEngine.Color32[] GetPixels32(int p0) { return System.Array.Empty<UnityEngine.Color32>(); }
        public static void Internal_Create(UnityEngine.Texture2D p0, int p1, int p2, int p3, UnityEngine.Experimental.Rendering.GraphicsFormat p4, UnityEngine.Experimental.Rendering.TextureCreationFlags p5, System.IntPtr p6) { }
        public void SetPixels32(UnityEngine.Color32[] p0, int p1) { }
    }

    public partial struct Vector2
    {
        public static UnityEngine.Vector2 get_right() { return default; }
        public static UnityEngine.Vector2 get_up() { return default; }
        public static UnityEngine.Vector2 op_Multiply(UnityEngine.Vector2 p0, UnityEngine.Vector2 p1) { return default; }
    }

    public partial struct Vector4
    {
        public static UnityEngine.Vector4 get_one() { return default; }
    }

    public partial class WaitForSecondsRealtime
    {
        public WaitForSecondsRealtime(float p0) { }
    }

}

namespace UnityEngine.Experimental.Rendering
{
    public partial class GraphicsFormatUtility
    {
        public static bool IsCrunchFormat(UnityEngine.TextureFormat p0) { return default; }
    }

}

namespace UnityEngine.Rendering
{
    public partial class BuiltinRenderTextureType
    {
    }

    public partial class CommandBuffer
    {
        public void Blit(UnityEngine.Rendering.RenderTargetIdentifier p0, UnityEngine.Rendering.RenderTargetIdentifier p1) { }
        public void CopyTexture(UnityEngine.Rendering.RenderTargetIdentifier p0, UnityEngine.Rendering.RenderTargetIdentifier p1) { }
        public void DisableScissorRect() { }
        public void EnableScissorRect(UnityEngine.Rect p0) { }
        public void SetGlobalTexture(int p0, UnityEngine.Rendering.RenderTargetIdentifier p1) { }
        public void SetGlobalTexture(string p0, UnityEngine.Rendering.RenderTargetIdentifier p1) { }
        public void SetShadowSamplingMode(UnityEngine.Rendering.RenderTargetIdentifier p0, UnityEngine.Rendering.ShadowSamplingMode p1) { }
    }

    public enum LightEvent { }
    public enum LightShadowResolution { }
    public partial struct RenderTargetIdentifier
    {
        public RenderTargetIdentifier(UnityEngine.Rendering.BuiltinRenderTextureType p0) { }
        public static UnityEngine.Rendering.RenderTargetIdentifier op_Implicit(UnityEngine.Rendering.BuiltinRenderTextureType p0) { return default; }
    }

    public enum ShaderPropertyType { }
    public partial class ShadowSamplingMode
    {
    }

    public enum TextureDimension { }
}

