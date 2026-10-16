// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

using UnityEngine;
using UnityEngine.Rendering;
using Periapsis.Data.Geometry;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// The sky shell for one atmosphere body (plan 240, block 3). A child sphere of the body's spin transform,
    /// scaled to the top of the atmosphere, drawn with the project's own single-scattering shader
    /// (<c>Periapsis/Atmosphere</c>, <c>Shaders/AtmosphereScatter.cginc</c>). It is a separate sphere, so the
    /// body's own mesh, LOD and quadtree are untouched.
    /// </summary>
    /// <remarks>
    /// <b>Space.</b> The spin transform's local space is body-local: the body's surface is radius 0.5 there. Its
    /// lossy scale is set by <c>BodyRenderer.UpdateBody</c> to <c>2 × exaggeratedRadius</c>, which maps the unit
    /// primitive sphere (radius 0.5) to the body radius. So <c>InverseTransformPoint</c> of a world point gives
    /// body-local units directly, and <c>InverseTransformDirection</c> of a world direction gives the body-local
    /// direction (normalised here, since the transform does not normalise it). The shell is a child with
    /// <c>localScale = outer / inner</c>, so its vertices sit at radius <c>0.5 × outer / inner</c> in spin-local units.
    /// <b>Sun.</b> The direction passed in is towards the sun in world space, the opposite of the directional
    /// light's forward vector.
    /// </remarks>
    public sealed class AtmosphereShell
    {
        // Sky and haze properties, read by Atmosphere.shader and BodyLOD.shader.
        private static readonly int CameraPosLocalId = Shader.PropertyToID("_CameraPosLocal");
        private static readonly int SunDirLocalId = Shader.PropertyToID("_SunDirLocal");
        private static readonly int InnerRadiusId = Shader.PropertyToID("_InnerRadius");
        private static readonly int OuterRadiusId = Shader.PropertyToID("_OuterRadius");
        private static readonly int InvWavelength4Id = Shader.PropertyToID("_InvWavelength4");
        private static readonly int KrESunId = Shader.PropertyToID("_KrESun");
        private static readonly int KmESunId = Shader.PropertyToID("_KmESun");
        private static readonly int Kr4PIId = Shader.PropertyToID("_Kr4PI");
        private static readonly int Km4PIId = Shader.PropertyToID("_Km4PI");
        private static readonly int ScaleDepthId = Shader.PropertyToID("_ScaleDepth");
        private static readonly int GId = Shader.PropertyToID("_G");
        private static readonly int SamplesId = Shader.PropertyToID("_Samples");
        private static readonly int ExposureId = Shader.PropertyToID("_Exposure");
        private static readonly int ViewExtinctionId = Shader.PropertyToID("_ViewExtinction");
        private static readonly int AtmoViewExtinctionId = Shader.PropertyToID("_AtmoViewExtinction");
        private static readonly int ViewExtinctionLowId = Shader.PropertyToID("_ViewExtinctionLow");
        private static readonly int AtmoViewExtinctionLowId = Shader.PropertyToID("_AtmoViewExtinctionLow");
        private static readonly int SunHaloIntensityId = Shader.PropertyToID("_SunHaloIntensity");
        private static readonly int SunHaloSharpnessId = Shader.PropertyToID("_SunHaloSharpness");

        // Haze properties on the body material (BodyLOD.shader, block 4).
        private static readonly int AtmoEnabledId = Shader.PropertyToID("_AtmoEnabled");
        private static readonly int AtmoWorldToBodyId = Shader.PropertyToID("_AtmoWorldToBody");
        private static readonly int AtmoCameraPosLocalId = Shader.PropertyToID("_AtmoCameraPosLocal");
        private static readonly int AtmoSunDirLocalId = Shader.PropertyToID("_AtmoSunDirLocal");
        private static readonly int AtmoInnerRadiusId = Shader.PropertyToID("_AtmoInnerRadius");
        private static readonly int AtmoOuterRadiusId = Shader.PropertyToID("_AtmoOuterRadius");
        private static readonly int AtmoInvWavelength4Id = Shader.PropertyToID("_AtmoInvWavelength4");
        private static readonly int AtmoKrESunId = Shader.PropertyToID("_AtmoKrESun");
        private static readonly int AtmoKmESunId = Shader.PropertyToID("_AtmoKmESun");
        private static readonly int AtmoKr4PIId = Shader.PropertyToID("_AtmoKr4PI");
        private static readonly int AtmoKm4PIId = Shader.PropertyToID("_AtmoKm4PI");
        private static readonly int AtmoScaleDepthId = Shader.PropertyToID("_AtmoScaleDepth");
        private static readonly int AtmoHazeGId = Shader.PropertyToID("_AtmoHazeG");
        private static readonly int AtmoSamplesId = Shader.PropertyToID("_AtmoSamples");

        /// <summary>Inner (surface) radius in body-local units. Fixed by the convention in AtmosphereScatter.cginc.</summary>
        public const float InnerRadiusLocal = (float)AtmosphereRules.InnerRadiusLocal;

        private readonly Transform _spin;
        private readonly GameObject _go;
        private readonly Renderer _renderer;
        private readonly Material _material;
        private readonly AtmosphereScatter _settings;
        private bool _disposed;

        private AtmosphereShell(Transform spin, BodyAtmosphereVisual visual, double radiusMetres, Shader shader)
        {
            Visual = visual;
            _spin = spin;

            // Outer radius in body-local units: the spin-local radius of the top of the atmosphere. The size and constants are the shared rules' (plan 283).
            var ratio = AtmosphereRules.ShellRatio(radiusMetres, visual.OuterAltitudeMetres);
            _settings = AtmosphereRules.Settings(visual, radiusMetres);

            _go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _go.name = "AtmosphereShell";
            _go.transform.SetParent(spin, false);
            _go.transform.localPosition = Vector3.zero;
            _go.transform.localRotation = Quaternion.identity;
            // Unit primitive has radius 0.5 in object space, so this child's vertices land on radius 0.5 × ratio
            // in spin-local units: the outer shell. The shader undoes the 0.5 with AT_MESH_RADIUS.
            _go.transform.localScale = Vector3.one * (float)ratio;
            // The primitive's 24 segments show as a polygon at the limb from low orbit (plan 240 review, 100 km
            // capture). A finer lat-long sphere, radius 0.5 like the primitive, shared by every shell.
            var filter = _go.GetComponent<MeshFilter>();
            if (filter != null && SharedShellMesh != null) filter.sharedMesh = SharedShellMesh;

            // No collider: the shell must not catch focus clicks or ray queries.
            var collider = _go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);

            _renderer = _go.GetComponent<Renderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;

            _material = new Material(shader);
            _renderer.sharedMaterial = _material;
        }

        /// <summary>Per-body visual parameters this shell was built from.</summary>
        public BodyAtmosphereVisual Visual { get; }

        /// <summary>The shell's GameObject (a child of the spin transform). Hidden with its body.</summary>
        public GameObject GameObject => _go;

        /// <summary>
        /// Sky brightness straight overhead, 0 (black) to 1 (saturated), from the last <see cref="Refresh"/>.
        /// 0 in vacuum or when the camera is above the top of the atmosphere. Drives star dimming (plan 240, block 4).
        /// </summary>
        public float LastZenithBrightness { get; private set; }

        /// <summary>
        /// Colour of direct sunlight reaching the camera through this atmosphere, normalised so the brightest channel is
        /// 1 (white when the camera is above the atmosphere), from the last <see cref="Refresh"/>. Tints the sun disc so a
        /// low sun is orange like its halo instead of a white disc inside an orange glow (plan 240 owner review).
        /// </summary>
        public Color LastSunlight { get; private set; } = Color.white;

        private static Vec3 ToVec3(Vector3 v) => new Vec3(v.x, v.y, v.z);

        private static Vector4 ToVector4(Vec3 v, float w) => new Vector4((float)v.X, (float)v.Y, (float)v.Z, w);

        private const int ShellSegments = 256, ShellRings = 128;
        private static Mesh _sharedShellMesh;

        private static Mesh SharedShellMesh
        {
            get
            {
                if (_sharedShellMesh == null)
                    _sharedShellMesh = QuadsphereMeshBuilder.Build(LatLongSphere.Generate(ShellSegments, ShellRings));
                return _sharedShellMesh;
            }
        }

        /// <summary>
        /// Creates the shell under <paramref name="spin"/>. Returns null when the shader is not in the build, or the
        /// radius is not positive. Callers must not assume the shell exists.
        /// </summary>
        public static AtmosphereShell TryCreate(Transform spin, BodyAtmosphereVisual visual, double radiusMetres)
        {
            if (spin == null || radiusMetres <= 0.0 || double.IsNaN(radiusMetres)) return null;
            var shader = Shader.Find("Periapsis/Atmosphere");
            if (shader == null) return null;
            return new AtmosphereShell(spin, visual, radiusMetres, shader);
        }

        /// <summary>
        /// Writes the camera and sun into the shell's property block, and computes <see cref="LastZenithBrightness"/>.
        /// </summary>
        /// <param name="camera">The flight camera (<c>SolarSystemCamera.UnityCamera</c>, not <c>Camera.main</c>).</param>
        /// <param name="towardsSunWorld">World-space unit direction from the body towards the sun.</param>
        public void Refresh(Camera camera, Vector3 towardsSunWorld)
        {
            if (_disposed || camera == null) return;

            var cameraLocal = _spin.InverseTransformPoint(camera.transform.position);
            var sunLocal = _spin.InverseTransformDirection(towardsSunWorld).normalized;

            // Written straight to the shell's own material (each shell owns one). The shader's default exposure is 0,
            // so a shell that has never been refreshed draws nothing rather than another body's sky.
            _material.SetVector(CameraPosLocalId, new Vector4(cameraLocal.x, cameraLocal.y, cameraLocal.z, 1f));
            _material.SetVector(SunDirLocalId, new Vector4(sunLocal.x, sunLocal.y, sunLocal.z, 0f));
            _material.SetFloat(InnerRadiusId, (float)_settings.InnerR);
            _material.SetFloat(OuterRadiusId, (float)_settings.OuterR);
            _material.SetVector(InvWavelength4Id, ToVector4(_settings.InvWavelength4, (float)_settings.Absorption.Y));
            _material.SetFloat(KrESunId, (float)_settings.KrESun);
            _material.SetFloat(KmESunId, (float)_settings.KmESun);
            _material.SetFloat(Kr4PIId, (float)_settings.Kr4PI);
            _material.SetFloat(Km4PIId, (float)_settings.Km4PI);
            _material.SetFloat(ScaleDepthId, (float)_settings.ScaleDepth);
            _material.SetFloat(GId, (float)_settings.G);
            _material.SetFloat(SamplesId, _settings.Samples);
            _material.SetFloat(ExposureId, (float)_settings.Exposure);
            _material.SetFloat(ViewExtinctionId, (float)AtmosphereRules.ViewExtinction);
            _material.SetFloat(ViewExtinctionLowId, (float)AtmosphereRules.ViewExtinctionLow);
            _material.SetFloat(SunHaloIntensityId, (float)AtmosphereRules.SunHaloIntensity);
            _material.SetFloat(SunHaloSharpnessId, (float)AtmosphereRules.SunHaloSharpness);

            // The sky brightness overhead and the colour of the sunlight come from the shared rules (plan 283).
            var cameraRule = ToVec3(cameraLocal);
            var sunRule = ToVec3(sunLocal);
            LastZenithBrightness = (float)AtmosphereRules.ZenithBrightness(cameraRule, sunRule, _settings);
            var sunlight = AtmosphereRules.SunlightColour(cameraRule, sunRule, _settings);
            LastSunlight = new Color((float)sunlight.X, (float)sunlight.Y, (float)sunlight.Z);
        }

        /// <summary>
        /// Turns on the aerial-perspective haze on a body material (BodyLOD.shader, plan 240 block 4). The material
        /// is shared with the quadtree chunks, so this covers the terrain too. Uses the camera and sun from the last
        /// <see cref="Refresh"/> call's space: spin-local, with <c>_AtmoWorldToBody</c> mapping fragments into it.
        /// </summary>
        /// <param name="bodyMaterial">The body's material.</param>
        /// <param name="camera">The flight camera.</param>
        /// <param name="towardsSunWorld">World-space unit direction from the body towards the sun.</param>
        public void ApplyHaze(Material bodyMaterial, Camera camera, Vector3 towardsSunWorld)
        {
            if (_disposed || bodyMaterial == null || camera == null) return;

            var cameraLocal = _spin.InverseTransformPoint(camera.transform.position);
            var sunLocal = _spin.InverseTransformDirection(towardsSunWorld).normalized;
            var s = _settings;

            bodyMaterial.SetFloat(AtmoEnabledId, 1f);
            bodyMaterial.SetMatrix(AtmoWorldToBodyId, _spin.worldToLocalMatrix);
            bodyMaterial.SetVector(AtmoCameraPosLocalId, new Vector4(cameraLocal.x, cameraLocal.y, cameraLocal.z, 1f));
            bodyMaterial.SetVector(AtmoSunDirLocalId, new Vector4(sunLocal.x, sunLocal.y, sunLocal.z, 0f));
            bodyMaterial.SetFloat(AtmoInnerRadiusId, (float)s.InnerR);
            bodyMaterial.SetFloat(AtmoOuterRadiusId, (float)s.OuterR);
            bodyMaterial.SetVector(AtmoInvWavelength4Id, ToVector4(s.InvWavelength4, (float)s.Absorption.Y));
            bodyMaterial.SetFloat(AtmoKrESunId, (float)(s.KrESun * s.Exposure)); // the haze tone map has no exposure term; in-scatter is linear in ESun
            bodyMaterial.SetFloat(AtmoKmESunId, (float)(s.KmESun * s.Exposure));
            bodyMaterial.SetFloat(AtmoViewExtinctionId, (float)AtmosphereRules.ViewExtinction);
            bodyMaterial.SetFloat(AtmoViewExtinctionLowId, (float)AtmosphereRules.ViewExtinctionLow);
            bodyMaterial.SetFloat(AtmoKr4PIId, (float)s.Kr4PI);
            bodyMaterial.SetFloat(AtmoKm4PIId, (float)s.Km4PI);
            bodyMaterial.SetFloat(AtmoScaleDepthId, (float)s.ScaleDepth);
            // The haze uses its own asymmetry (project choice -0.75), not the sky's -0.95.
            bodyMaterial.SetFloat(AtmoHazeGId, (float)Visual.HazePhaseG);
            bodyMaterial.SetFloat(AtmoSamplesId, s.Samples);
        }

        /// <summary>Turns the haze off on a body material (the default, <c>_AtmoEnabled</c> = 0).</summary>
        public static void ClearHaze(Material bodyMaterial)
        {
            if (bodyMaterial != null) bodyMaterial.SetFloat(AtmoEnabledId, 0f);
        }

        /// <summary>Destroys the shell's GameObject and its material. Idempotent.</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_go != null) Object.Destroy(_go);
            if (_material != null) Object.Destroy(_material);
        }
    }
}
