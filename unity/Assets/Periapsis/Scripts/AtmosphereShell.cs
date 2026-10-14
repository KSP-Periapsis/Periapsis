// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

using UnityEngine;
using UnityEngine.Rendering;
using Periapsis.Data.Geometry;
using Periapsis.Sim.Bodies;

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
        public const float InnerRadiusLocal = 0.5f;

        private readonly Transform _spin;
        private readonly GameObject _go;
        private readonly Renderer _renderer;
        private readonly Material _material;
        private readonly ScatterSettings _settings;
        private bool _disposed;

        private AtmosphereShell(Transform spin, BodyAtmosphereVisual visual, double radiusMetres, Shader shader)
        {
            Visual = visual;
            _spin = spin;

            // Outer radius in body-local units: the spin-local radius of the top of the atmosphere.
            var ratio = (radiusMetres + visual.OuterAltitudeMetres) / radiusMetres;
            var outerLocal = (float)(InnerRadiusLocal * ratio);
            _settings = ScatterSettings.From(visual, outerLocal);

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

        private static Color SunlightColour(Vector3 cameraLocal, Vector3 sunDirLocal, ScatterSettings s)
        {
            if (cameraLocal.sqrMagnitude >= s.OuterR * s.OuterR) return Color.white;
            var extinction = s.InvWavelength4 * s.Kr4PI + Vector3.one * s.Km4PI;
            var t = ExpComponents(-SunDepth(cameraLocal, sunDirLocal, s) * extinction);
            var max = Mathf.Max(t.x, Mathf.Max(t.y, t.z));
            return max > 1e-6f ? new Color(t.x / max, t.y / max, t.z / max) : Color.black;
        }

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
            _material.SetFloat(InnerRadiusId, _settings.InnerR);
            _material.SetFloat(OuterRadiusId, _settings.OuterR);
            _material.SetVector(InvWavelength4Id, _settings.InvWavelength4);
            _material.SetFloat(KrESunId, _settings.KrESun);
            _material.SetFloat(KmESunId, _settings.KmESun);
            _material.SetFloat(Kr4PIId, _settings.Kr4PI);
            _material.SetFloat(Km4PIId, _settings.Km4PI);
            _material.SetFloat(ScaleDepthId, _settings.ScaleDepth);
            _material.SetFloat(GId, _settings.G);
            _material.SetFloat(SamplesId, _settings.Samples);
            _material.SetFloat(ExposureId, _settings.Exposure);
            _material.SetFloat(ViewExtinctionId, ScatterSettings.ViewExtinction);
            _material.SetFloat(ViewExtinctionLowId, ScatterSettings.ViewExtinctionLow);
            _material.SetFloat(SunHaloIntensityId, ScatterSettings.SunHaloIntensity);
            _material.SetFloat(SunHaloSharpnessId, ScatterSettings.SunHaloSharpness);

            LastZenithBrightness = ZenithBrightness(cameraLocal, sunLocal, _settings);
            LastSunlight = SunlightColour(cameraLocal, sunLocal, _settings);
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
            bodyMaterial.SetFloat(AtmoInnerRadiusId, s.InnerR);
            bodyMaterial.SetFloat(AtmoOuterRadiusId, s.OuterR);
            bodyMaterial.SetVector(AtmoInvWavelength4Id, s.InvWavelength4);
            bodyMaterial.SetFloat(AtmoKrESunId, s.KrESun * s.Exposure); // the haze tone map has no exposure term; in-scatter is linear in ESun
            bodyMaterial.SetFloat(AtmoKmESunId, s.KmESun * s.Exposure);
            bodyMaterial.SetFloat(AtmoViewExtinctionId, ScatterSettings.ViewExtinction);
            bodyMaterial.SetFloat(AtmoViewExtinctionLowId, ScatterSettings.ViewExtinctionLow);
            bodyMaterial.SetFloat(AtmoKr4PIId, s.Kr4PI);
            bodyMaterial.SetFloat(AtmoKm4PIId, s.Km4PI);
            bodyMaterial.SetFloat(AtmoScaleDepthId, s.ScaleDepth);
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

        /// <summary>
        /// CPU port of the shader's sky integral (AtmSkyRadiance, straight up from the camera), tone-mapped the same way
        /// (1 - exp(-c)), averaged over the three channels. Input and output are body-local (see the class remarks).
        /// </summary>
        public static float ZenithBrightness(Vector3 cameraLocal, Vector3 sunDirLocal, ScatterSettings s)
        {
            var camDistance = cameraLocal.magnitude;
            if (camDistance < 1e-6f) return 0f;
            var dir = cameraLocal / camDistance;

            if (!RaySphere(cameraLocal, dir, s.OuterR, out var outerNear, out var outerFar)) return 0f;
            var tStart = Mathf.Max(outerNear, 0f);
            var tEnd = outerFar;
            // Straight up never meets the surface, but keep the clip to match the shader.
            if (RaySphere(cameraLocal, dir, s.InnerR, out var innerNear, out _) && innerNear > tStart)
                tEnd = Mathf.Min(tEnd, innerNear);
            if (tEnd <= tStart) return 0f;

            var c = InScatter(cameraLocal, dir, tStart, tEnd, sunDirLocal, s);
            var r = 1f - Mathf.Exp(-s.Exposure * c.x);
            var g = 1f - Mathf.Exp(-s.Exposure * c.y);
            var b = 1f - Mathf.Exp(-s.Exposure * c.z);
            return Mathf.Clamp01((r + g + b) / 3f);
        }

        private static Vector3 InScatter(Vector3 origin, Vector3 dir, float tStart, float tEnd, Vector3 sunDir, ScatterSettings s)
        {
            // Mirrors AtmInScatterT in AtmosphereScatter.cginc: running view optical depth, scale() only towards the sun.
            var n = System.Math.Max(s.Samples, 1);
            var stepLength = (tEnd - tStart) / n;
            var thickness = s.OuterR - s.InnerR;
            var scaledStep = stepLength / thickness;
            var extinction = s.InvWavelength4 * s.Kr4PI + Vector3.one * s.Km4PI;

            var samplePoint = origin + dir * (tStart + stepLength * 0.5f);
            var stepRay = dir * stepLength;
            var frontColor = Vector3.zero;
            var viewDepth = 0f;
            // Mirrors AtmEffectiveViewExtinction in AtmosphereScatter.cginc.
            var sinElevation = Vector3.Dot((origin + dir * tStart).normalized, sunDir);
            var viewExtinction = Mathf.Lerp(ScatterSettings.ViewExtinctionLow, ScatterSettings.ViewExtinction,
                Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(sinElevation / 0.26f)));

            for (var i = 0; i < n; i++)
            {
                var height = samplePoint.magnitude;
                var density = Density(height, s);
                viewDepth += density * scaledStep * 0.5f;
                var shadowed = RaySphere(samplePoint, sunDir, s.InnerR, out _, out var s1) && s1 > 0f;
                if (!shadowed)
                {
                    var sunDepth = SunDepth(samplePoint, sunDir, s);
                    var attenuate = ExpComponents(-(sunDepth + viewDepth * viewExtinction) * extinction);
                    frontColor += attenuate * (density * scaledStep);
                }
                viewDepth += density * scaledStep * 0.5f;
                samplePoint += stepRay;
            }

            var cosTheta = Vector3.Dot(sunDir, -dir);
            var rayleighPhase = 0.75f * (1f + cosTheta * cosTheta);
            var miePhase = MiePhase(cosTheta, s.G);
            var phase = s.InvWavelength4 * (s.KrESun * rayleighPhase) + Vector3.one * (s.KmESun * miePhase);
            return Vector3.Scale(frontColor, phase);
        }

        private static bool RaySphere(Vector3 ro, Vector3 rd, float radius, out float t0, out float t1)
        {
            var b = Vector3.Dot(ro, rd);
            var c = Vector3.Dot(ro, ro) - radius * radius;
            var disc = b * b - c;
            if (disc < 0f)
            {
                t0 = 0f;
                t1 = 0f;
                return false;
            }
            var s = Mathf.Sqrt(disc);
            t0 = -b - s;
            t1 = -b + s;
            return true;
        }

        /// <summary>Mirrors AtmSunDepth in AtmosphereScatter.cginc: a 4-step march to the top of the atmosphere.</summary>
        private static float SunDepth(Vector3 pos, Vector3 sunDir, ScatterSettings s)
        {
            if (!RaySphere(pos, sunDir, s.OuterR, out _, out var t1) || t1 <= 0f) return 0f;
            const int n = 4;
            var stepLength = t1 / n;
            var depth = 0f;
            for (var j = 0; j < n; j++)
                depth += Density((pos + sunDir * (stepLength * (j + 0.5f))).magnitude, s);
            return depth * stepLength / (s.OuterR - s.InnerR);
        }

        private static float Density(float height, ScatterSettings s)
        {
            var thickness = s.OuterR - s.InnerR;
            return Mathf.Exp(-(height - s.InnerR) / (s.ScaleDepth * thickness));
        }

        private static float MiePhase(float cosTheta, float g)
        {
            var g2 = g * g;
            var denom = Mathf.Max(1f + g2 - 2f * g * cosTheta, 1e-4f);
            return 1.5f * ((1f - g2) / (2f + g2)) * (1f + cosTheta * cosTheta) / Mathf.Pow(denom, 1.5f);
        }

        private static Vector3 ExpComponents(Vector3 v)
        {
            return new Vector3(Mathf.Exp(v.x), Mathf.Exp(v.y), Mathf.Exp(v.z));
        }

        /// <summary>
        /// The constants the shader uses, converted once from a <see cref="BodyAtmosphereVisual"/>. Public only so the
        /// CPU port can take it; not for callers outside this class.
        /// </summary>
        public readonly struct ScatterSettings
        {
            public readonly float InnerR;
            public readonly float OuterR;
            public readonly Vector3 InvWavelength4;
            public readonly float KrESun;
            public readonly float KmESun;
            public readonly float Kr4PI;
            public readonly float Km4PI;
            public readonly float ScaleDepth;
            public readonly float G;
            public readonly int Samples;
            public readonly float Exposure;

            private ScatterSettings(float innerR, float outerR, Vector3 invWavelength4, float krESun, float kmESun,
                float kr4PI, float km4PI, float scaleDepth, float g, int samples, float exposure)
            {
                InnerR = innerR;
                OuterR = outerR;
                InvWavelength4 = invWavelength4;
                KrESun = krESun;
                KmESun = kmESun;
                Kr4PI = kr4PI;
                Km4PI = km4PI;
                ScaleDepth = scaleDepth;
                G = g;
                Samples = samples;
                Exposure = exposure;
            }

            /// <summary>Builds the settings. Wavelengths are µm; 1/λ⁴ per channel as in O'Neil.</summary>
            /// <summary>Tone-map exposure for the sky and the haze. Project choice, see <see cref="From"/>.</summary>
            public const float SkyExposure = 1.2f;

            /// <summary>
            /// Multiplier on extinction along the view path only (the sun path keeps full extinction). Project choice, a
            /// stand-in for multiple scattering: see AtmInScatterT in AtmosphereScatter.cginc.
            /// </summary>
            public const float ViewExtinction = 0.3f;

            /// <summary>
            /// View-path extinction multiplier with the sun at or below the camera's horizon; blends to
            /// <see cref="ViewExtinction"/> by about 15 degrees of sun elevation (AtmEffectiveViewExtinction). Project choice:
            /// at sunset the weakened extinction left the sky opposite the sun too bright (owner review).
            /// </summary>
            public const float ViewExtinctionLow = 2.0f;

            /// <summary>Sun halo strength and core sharpness (cosine power); see AtmSunHalo. Project choices (owner review).</summary>
            public const float SunHaloIntensity = 6f, SunHaloSharpness = 600f;

            public static ScatterSettings From(BodyAtmosphereVisual v, float outerLocal)
            {
                var invWl = new Vector3(
                    (float)(1.0 / System.Math.Pow(v.WavelengthRMicrometres, 4)),
                    (float)(1.0 / System.Math.Pow(v.WavelengthGMicrometres, 4)),
                    (float)(1.0 / System.Math.Pow(v.WavelengthBMicrometres, 4)));
                // DensityScale: thin and dense atmospheres scatter less and more than the home body (plan 240 review).
                var kr = (float)(v.Kr * v.DensityScale);
                var km = (float)(v.Km * v.DensityScale);
                var eSun = (float)v.ESun;
                return new ScatterSettings(
                    innerR: InnerRadiusLocal,
                    outerR: outerLocal,
                    invWavelength4: invWl,
                    krESun: kr * eSun,
                    kmESun: km * eSun,
                    kr4PI: kr * 4f * Mathf.PI,
                    km4PI: km * 4f * Mathf.PI,
                    scaleDepth: (float)v.ScaleDepthFraction,
                    g: (float)v.SkyPhaseG,
                    samples: v.Samples,
                    // Project choice (plan 240 tuning, against noon and sunset captures together): 1.2 with Kr 0.02,
                    // scale depth 0.12 and ViewExtinction 0.3. Earlier values (exposure 4 with the published Kr, then 2
                    // with Kr 0.005) gave a good noon but a blue-grey sunset.
                    exposure: SkyExposure);
            }
        }
    }
}
