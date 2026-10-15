// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Decorative rotating globe for the start menu. Displays the home body with proper lighting
    /// and rotation, falling back to a flat colour if textures are unavailable (as in demo-only mode).
    /// No simulation, no World, no complex meshes — purely presentational.
    /// </summary>
    [DefaultExecutionOrder(-9)]
    public class MenuBackdrop : MonoBehaviour
    {
        [Header("Positioning")]
        [Tooltip("World offset for the globe centre.")]
        public Vector3 offset = new Vector3(2.9f, -1.5f, 0f);

        [Tooltip("Scale multiplier for the globe.")]
        public float scale = 7f;

        [Header("Rotation")]
        [Tooltip("Rotation speed in degrees per second. Default gives a ~6 minute revolution.")]
        public float rotationRateDegPerSec = 1f;

        [Tooltip("Tilt of the rotation axis in degrees from vertical.")]
        public float axialTiltDegrees = 15f;

        [Header("Lighting")]
        [Tooltip("Brightness of the main light that casts the terminator.")]
        public float keyLightIntensity = 2.7f;

        [Tooltip("Yaw of the main light. Sets how much of the disc is sunlit - see the table in Awake. Lower than 200 moves the terminator right, higher moves it left.")]
        public float keyLightYawDegrees = 230f;

        [Tooltip("Pitch of the main light, degrees. Tilts the terminator off vertical.")]
        public float keyLightPitchDegrees = -8f;

        [Tooltip("Dim opposing light so the unlit limb reads as a sphere, not a void.")]
        public float fillLightIntensity = 0.2f;

        [Tooltip("Flat ambient level. Lifts the night side; 0 makes it pure black.")]
        public float ambientLevel = 0.07f;

        [Header("Colour grading")]
        // Saturation and brightness interact: raising keyLightIntensity amplifies PERCEIVED
        // saturation, so these two are tuned together and neither reads correctly in isolation.
        // The progression this went through is the useful part — at key 1.35 a saturation of 1.55
        // looked right; at 1.65 that same 1.55 pushed the land into a vivid yellow-green and wanted
        // 1.4; at the current key of 2.7 it wants only 1.1. Brighter light needs LESS saturation,
        // not more. Expect to retrim this whenever the key intensity moves.
        [Tooltip("Albedo saturation. 1 = the shipped texture untouched; above 1 pushes colours away from grey.")]
        public float saturation = 1.1f;

        [Tooltip("Albedo contrast, pivoted on mid-grey. 1 = untouched.")]
        public float contrast = 1.16f;

        [Tooltip("Overall albedo tint, applied before grading. Darkens the globe as a whole.")]
        public Color albedoTint = new Color(0.80f, 0.85f, 0.92f, 1f);

        /// <summary>Longitude divisions of the generated globe mesh. See <see cref="Awake"/>.</summary>
        private const int LonSegments = 192;

        /// <summary>Latitude divisions of the generated globe mesh.</summary>
        private const int LatSegments = 96;

        /// <summary>
        /// Width of the mipmapped albedo copy the globe actually samples; height is half, since the
        /// source is equirectangular. See <see cref="BuildMippedAlbedo"/> for why this exists and
        /// why it is far smaller than the shipped texture.
        /// </summary>
        private const int AlbedoCopyWidth = 2048;

        /// <summary>The mipmapped albedo copy, released in OnDestroy so scene reloads do not leak it.</summary>
        private RenderTexture _mippedAlbedo;

        private Light _keyLight;
        private Light _fillLight;

        private Renderer _sphereRenderer;
        private Transform _sphereTransform;

        /// <summary>
        /// Accumulated spin about the tilted polar axis, in degrees. Kept as state rather than
        /// read back off the transform so that pose is recomposed from scratch each frame — see
        /// <see cref="Update"/> for why that matters.
        /// </summary>
        private float _spinDegrees;

        void Awake()
        {
            // A generated UV sphere, NOT GameObject.CreatePrimitive(PrimitiveType.Sphere).
            //
            // Unity's primitive sphere is 768 triangles (measured, not estimated). At the size this
            // globe fills the frame that is visibly faceted along the limb — the silhouette reads as
            // a polygon. This mesh is 36,864 triangles, which costs nothing on a static menu and
            // makes the limb smooth. It also gives clean equirectangular UVs, which is the mapping
            // the shipped scaled-space texture expects. Tangents are generated too — currently
            // unused, since the normal map is deliberately not bound (see ApplyTexturedMaterial),
            // but they cost nothing and are what any future normal-mapped path would need.
            var sphere = new GameObject("BackdropSphere");
            sphere.AddComponent<MeshFilter>().mesh = BuildUvSphere(LonSegments, LatSegments, 0.5f);
            sphere.AddComponent<MeshRenderer>();

            _sphereTransform = sphere.transform;
            _sphereTransform.SetParent(transform);
            _sphereTransform.localPosition = offset;
            _sphereTransform.localScale = Vector3.one * scale;

            _sphereRenderer = sphere.GetComponent<Renderer>();

            // Key light, casting the terminator across the visible face.
            //
            // keyLightYawDegrees sets how much of the visible disc is sunlit.
            //
            // Measured at the default framing by sampling 20,000 sphere points and counting those
            // both camera-facing and light-facing ("geo"), and separately those lit beyond
            // N.L > 0.25 ("vis") — the two differ a lot, because a point just inside the terminator
            // counts as lit while rendering nearly black, and "vis" is the one that matches what a
            // viewer would call sunlit:
            //
            //     yaw   160   180   200   220   230   240   260
            //     geo   80%   91%   96%   87%   ~80%  76%   65%
            //     vis   66%   74%   75%   72%   ~67%  62%   52%
            //
            // The default 230 puts two thirds of the planet in visible sunlight with the terminator
            // on the left limb. The curve peaks near 200 and crosses two thirds on both sides, so
            // 160 is an equally valid two-thirds answer with the dark limb on the right instead.
            //
            // The sign here cost real time, so it is worth stating plainly: the lit hemisphere is
            // the one satisfying dot(surfaceNormal, light.transform.forward) > 0. An earlier version
            // of this sampler used -forward, which inverted the whole relationship and produced a
            // table that disagreed with every capture — the numbers said the disc was 83% lit while
            // the render showed a thin crescent. If these figures are ever re-derived, verify the
            // sign against an actual capture before trusting them.
            //
            // These figures depend on offset/scale and the camera, so re-measure if those move.
            var keyGo = new GameObject("BackdropKeyLight");
            keyGo.transform.SetParent(transform);
            _keyLight = keyGo.AddComponent<Light>();
            _keyLight.type = LightType.Directional;
            _keyLight.shadows = LightShadows.None;

            // Fill light from roughly the opposite side, an order of magnitude dimmer than the key.
            // It keeps the night side from being a flat black cut-out so the limb still reads as
            // curvature.
            //
            // fillLightIntensity and ambientLevel together set how dark the night side goes, and
            // the tuned values are a deliberate compromise rather than the darkest possible: an
            // earlier revision drove both near zero for an almost-black night side, and the globe
            // as a whole then read as too dim. Raising them trades some terminator definition for
            // overall brightness. This is a menu backdrop, not a physically-honest render —
            // BodyRenderer owns that for the world scene.
            var fillGo = new GameObject("BackdropFillLight");
            fillGo.transform.SetParent(transform);
            _fillLight = fillGo.AddComponent<Light>();
            _fillLight.type = LightType.Directional;
            _fillLight.shadows = LightShadows.None;

            // Disable any directional light this component did not create — the scene template
            // ships one ("Directional Light") and a third light from an unknown direction makes
            // the terminator unpredictable and the tweakable fields above a lie. Disabled rather
            // than destroyed, so nothing else in the scene loses a reference it holds.
            foreach (var foreign in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (foreign == _keyLight || foreign == _fillLight) continue;
                if (foreign.type != LightType.Directional) continue;
                foreign.enabled = false;
            }

            ApplyLighting();

            // Add starfield skybox so the globe is not on flat grey
            var starfieldGo = new GameObject("Starfield");
            starfieldGo.transform.SetParent(transform);
            starfieldGo.AddComponent<StarfieldSkybox>();

            // Attempt to load and apply textures
            LoadTextures();
        }

        void Update()
        {
            if (_sphereTransform == null) return;

            _spinDegrees += rotationRateDegPerSec * Time.deltaTime;
            // Wrap so the accumulator does not lose precision over a long session on the menu.
            if (_spinDegrees >= 360f || _spinDegrees <= -360f)
                _spinDegrees %= 360f;

            // Framing is recomposed every frame, not just set in Awake, so that offset/scale can be
            // nudged live in the Inspector while the menu is playing — which is the entire reason
            // they are serialised fields rather than constants.
            _sphereTransform.localPosition = offset;
            _sphereTransform.localScale = Vector3.one * scale;

            // Tilt the BODY, then spin it about its own (now tilted) polar axis. Composing it the
            // other way round — rotating about a tilted axis vector while leaving the sphere
            // upright — leaves the texture's poles sweeping a cone of the tilt angle instead of
            // sitting on the spin axis, which reads as a wobble rather than as a rotating planet.
            // Tilt is about Z so the lean is visible in the screen plane rather than pointing at
            // the camera.
            _sphereTransform.localRotation =
                Quaternion.AngleAxis(axialTiltDegrees, Vector3.forward) *
                Quaternion.AngleAxis(_spinDegrees, Vector3.up);

            // Re-applied each frame for the same reason the framing is: so the lighting and the
            // grading can both be dialled in live in the Inspector instead of by recompiling.
            ApplyLighting();
            if (_sphereRenderer != null)
                ApplyGrading(_sphereRenderer.material);
        }

        /// <summary>
        /// Return a downsampled, MIPMAPPED copy of the shipped albedo for the globe to sample.
        /// </summary>
        /// <remarks>
        /// This fixes shoreline shimmer, and it is worth being precise about why, because the
        /// instinctive fix — anti-aliasing — does not work here.
        ///
        /// The shipped texture is 8192x4096 and, being built at runtime with <c>new Texture2D</c>,
        /// has <c>mipmapCount == 1</c>: no mip chain at all. The globe covers roughly 600 screen
        /// pixels, so one pixel spans about thirteen texels at the equator and far more toward the
        /// limb. Bilinear filtering samples four of those thirteen, so as the globe rotates the set
        /// of texels that happen to be sampled changes discontinuously and high-contrast boundaries
        /// crawl. That is minification aliasing. MSAA (already enabled at 2x in this project)
        /// anti-aliases polygon EDGES and does nothing for texture interiors, which is exactly why
        /// turning it up would not have helped.
        ///
        /// The fix is a mip chain plus trilinear and anisotropic filtering, so each pixel reads a
        /// pre-averaged level sized to its actual footprint. A RenderTexture is used because the
        /// source cannot be re-uploaded with mips: its pixels are not readable from script (the
        /// runtime-created texture has no importer settings), so Texture2D.Apply cannot regenerate
        /// it — but a GPU blit needs no CPU access.
        ///
        /// Downsampling to <see cref="AlbedoCopyWidth"/> is deliberate and does double duty: 8192
        /// is absurd overkill for a 600-pixel globe, the box-filtered downsample removes most of
        /// the aliasing before mipping even starts, and it cuts this copy from ~134 MB to ~11 MB
        /// including its mip chain. Raise the constant if the globe is ever framed much larger.
        /// </remarks>
        private Texture BuildMippedAlbedo(Texture2D source)
        {
            if (source == null) return null;

            if (_mippedAlbedo != null)
            {
                _mippedAlbedo.Release();
                _mippedAlbedo = null;
            }

            var rt = new RenderTexture(
                AlbedoCopyWidth,
                AlbedoCopyWidth / 2,
                0,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Default);
            rt.name = "BackdropAlbedoMipped";
            // useMipMap must be set BEFORE Create(), and autoGenerateMips off because the content is
            // written once by the blit below rather than every frame.
            rt.useMipMap = true;
            rt.autoGenerateMips = false;
            rt.filterMode = FilterMode.Trilinear;
            rt.anisoLevel = 9;
            // U repeats because the map wraps in longitude; V clamps so the poles do not bleed
            // across to the opposite hemisphere.
            rt.wrapModeU = TextureWrapMode.Repeat;
            rt.wrapModeV = TextureWrapMode.Clamp;
            rt.Create();

            Graphics.Blit(source, rt);
            rt.GenerateMips();

            _mippedAlbedo = rt;
            return rt;
        }

        void OnDestroy()
        {
            if (_mippedAlbedo != null)
            {
                _mippedAlbedo.Release();
                _mippedAlbedo = null;
            }
        }

        /// <summary>
        /// Build an equirectangular UV sphere: <paramref name="lonSegments"/> divisions of longitude
        /// by <paramref name="latSegments"/> of latitude, radius <paramref name="radius"/>. Radius is
        /// 0.5 so that <see cref="scale"/> keeps the diameter-equals-scale meaning it had with
        /// Unity's primitive sphere, and existing framing values stay valid.
        /// </summary>
        private static Mesh BuildUvSphere(int lonSegments, int latSegments, float radius)
        {
            var verts = new Vector3[(lonSegments + 1) * (latSegments + 1)];
            var norms = new Vector3[verts.Length];
            var uvs = new Vector2[verts.Length];

            int v = 0;
            for (int lat = 0; lat <= latSegments; lat++)
            {
                float vFrac = (float)lat / latSegments;
                float polar = vFrac * Mathf.PI;
                float sinP = Mathf.Sin(polar);
                float cosP = Mathf.Cos(polar);
                for (int lon = 0; lon <= lonSegments; lon++)
                {
                    float uFrac = (float)lon / lonSegments;
                    float azim = uFrac * Mathf.PI * 2f;
                    // Duplicated seam column (lon == lonSegments repeats lon == 0) so the wrap has
                    // u=1 on one side and u=0 on the other. Sharing those vertices would make the
                    // whole texture compress back across the final column.
                    var n = new Vector3(sinP * Mathf.Cos(azim), cosP, sinP * Mathf.Sin(azim));
                    norms[v] = n;
                    verts[v] = n * radius;
                    uvs[v] = new Vector2(uFrac, 1f - vFrac);
                    v++;
                }
            }

            var tris = new int[lonSegments * latSegments * 6];
            int t = 0;
            for (int lat = 0; lat < latSegments; lat++)
            {
                for (int lon = 0; lon < lonSegments; lon++)
                {
                    int a = lat * (lonSegments + 1) + lon;
                    int b = a + lonSegments + 1;
                    tris[t++] = a; tris[t++] = b; tris[t++] = a + 1;
                    tris[t++] = a + 1; tris[t++] = b; tris[t++] = b + 1;
                }
            }

            var mesh = new Mesh();
            mesh.name = "BackdropUvSphere";
            // 18,721 vertices exceeds the 65,535 ceiling of the default 16-bit index format only
            // at higher segment counts, but declaring 32-bit here means raising the constants above
            // cannot silently corrupt the mesh.
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            // Standard's normal-map path needs tangents; without these the bump map is ignored.
            mesh.RecalculateTangents();
            return mesh;
        }

        /// <summary>
        /// Push the serialised grading values onto a MenuGlobe material. Every set is guarded by
        /// HasProperty so the Standard fallback path does not warn about properties it never
        /// declares.
        /// </summary>
        private void ApplyGrading(Material mat)
        {
            if (mat == null) return;
            mat.SetColor("_Color", albedoTint);
            if (mat.HasProperty("_Saturation")) mat.SetFloat("_Saturation", saturation);
            if (mat.HasProperty("_Contrast")) mat.SetFloat("_Contrast", contrast);
            if (mat.HasProperty("_AmbientFloor")) mat.SetFloat("_AmbientFloor", 0.015f);
        }

        /// <summary>
        /// Push the serialised lighting values onto the two lights and the scene's ambient. Called
        /// from Awake and again each frame so Inspector edits take effect while playing.
        /// </summary>
        private void ApplyLighting()
        {
            if (_keyLight != null)
            {
                _keyLight.intensity = keyLightIntensity;
                _keyLight.transform.rotation =
                    Quaternion.Euler(keyLightPitchDegrees, keyLightYawDegrees, 0f);
            }

            if (_fillLight != null)
            {
                _fillLight.intensity = fillLightIntensity;
                _fillLight.transform.rotation =
                    Quaternion.Euler(-keyLightPitchDegrees, keyLightYawDegrees + 180f, 0f);
            }

            // Flat ambient rather than skybox-derived: StarfieldSkybox installs a near-black
            // cubemap, so ambient sampled from it is effectively zero. RenderSettings is per-scene,
            // so this affects the menu only.
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(ambientLevel, ambientLevel, ambientLevel * 1.05f);

            // Kill environment reflections. This one line is what actually made the globe look
            // washed out, and it is not obvious: the scene defaults to
            // defaultReflectionMode = Skybox with reflectionIntensity = 1, and Standard is a PBR
            // shader, so it samples that reflection cubemap for AMBIENT SPECULAR. At the low
            // smoothness a planet wants, that term is broad and almost directionless, so it lifted
            // the entire sphere — night side included — by a flat amount. The symptoms were a
            // grey rather than black dark limb and a generally bland, low-contrast globe, and no
            // amount of tuning ambientLevel or the two lights could remove it, because it came
            // from neither. Zero here, not a small value: a decorative globe wants no environment
            // reflection at all.
            RenderSettings.reflectionIntensity = 0f;
        }

        private void LoadTextures()
        {
            try
            {
                // Ensure content service is initialized
                var contentService = FindFirstObjectByType<ContentRootService>();
                if (contentService == null)
                {
                    Debug.LogWarning("[Periapsis] MenuBackdrop: ContentRootService not found");
                    ApplyFallbackMaterial();
                    return;
                }

                contentService.EnsureInitialized();
                var installRoot = contentService.Roots?.InstallRoot;

                if (string.IsNullOrEmpty(installRoot))
                {
                    Debug.LogWarning("[Periapsis] MenuBackdrop: No install root available");
                    ApplyFallbackMaterial();
                    return;
                }

                // Ensure texture catalog is built
                BodyTextureLoader.EnsureCatalog(installRoot);

                // Get texture names for the home body (body ID 5)
                if (!BodyTextureNames.TryGet(5, out var textureNames))
                {
                    Debug.LogWarning("[Periapsis] MenuBackdrop: No texture names for home body (id=5)");
                    ApplyFallbackMaterial();
                    return;
                }

                // Try to load diffuse texture
                var diffuseTexture = BodyTextureLoader.TryLoadFirst(textureNames.Diffuse);

                if (diffuseTexture == null)
                {
                    // Log warning naming every candidate texture tried
                    var attemptedNames = string.Join(", ", textureNames.Diffuse);
                    Debug.LogWarning(
                        $"[Periapsis] MenuBackdrop: Failed to load home body diffuse texture. " +
                        $"Tried: {attemptedNames} from install root: {installRoot}");
                    ApplyFallbackMaterial();
                    return;
                }

                // Try to load normal map if available
                Texture2D normalTexture = null;
                if (textureNames.Normal.Count > 0)
                {
                    normalTexture = BodyTextureLoader.TryLoadFirst(textureNames.Normal);
                }

                ApplyTexturedMaterial(diffuseTexture, normalTexture);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] MenuBackdrop: Texture load exception: {ex.Message}");
                ApplyFallbackMaterial();
            }
        }

        private void ApplyTexturedMaterial(Texture2D diffuse, Texture2D normal)
        {
            if (_sphereRenderer == null) return;

            // Periapsis/MenuGlobe - a purpose-built lit-and-graded shader. Its header explains why
            // neither Standard nor BodyLOD is used; the short version is that Standard's ambient
            // specular washed the globe out, and BodyLOD needs quadsphere data a plain sphere has
            // not got. MenuGlobe has no specular term, so that wash cannot return.
            var shader = Shader.Find("Periapsis/MenuGlobe");
            if (shader == null)
            {
                Debug.LogWarning(
                    "[Periapsis] MenuBackdrop: Periapsis/MenuGlobe not found - falling back to " +
                    "Standard, which renders flatter and washed out by comparison.");
                shader = Shader.Find("Standard");
            }
            if (shader == null)
            {
                Debug.LogWarning("[Periapsis] MenuBackdrop: no usable shader found.");
                ApplyFallbackMaterial();
                return;
            }

            var mat = new Material(shader);
            mat.SetTexture("_MainTex", BuildMippedAlbedo(diffuse));
            // Grading parameters are pushed by ApplyGrading, which also runs each frame so the
            // saturation / contrast / tint fields can be dialled live in the Inspector.
            ApplyGrading(mat);

            // The shipped normal map is deliberately NOT bound, even though it loads fine.
            //
            // Standard unpacks a normal map assuming Unity's own encoding, which is applied by the
            // texture importer. This texture is built at runtime with `new Texture2D`, so it carries
            // no importer settings and is not flagged as a normal map at all — Standard therefore
            // reads its channels as if they were Unity's, which they are not. BodyLOD decodes the
            // same texture with an explicit custom swizzle (it samples .ga and reconstructs the
            // remaining component) precisely because the shipped layout differs; that is the tell.
            //
            // Binding it anyway produced visible but wrong relief. A smooth shaded globe from the
            // albedo alone is both correct and better-looking here, so the normal map stays out
            // until something decodes it properly. The parameter is kept so the caller's contract
            // and the diagnostic log below still report what was found.
            _sphereRenderer.material = mat;

            // Report what actually bound. On success this is the only line MenuBackdrop logs, and
            // it exists because "the globe is the wrong colour" is not diagnosable without knowing
            // whether a real texture arrived and how big it is — a decode that yields a blank
            // texture and an assignment that never happened look identical on screen.
            Debug.Log(
                "[Periapsis] MenuBackdrop: albedo " + diffuse.width + "x" + diffuse.height +
                " " + diffuse.format + " mips=" + diffuse.mipmapCount +
                " -> sampled via " + AlbedoCopyWidth + "x" + (AlbedoCopyWidth / 2) +
                " mipped copy (" + (_mippedAlbedo != null ? _mippedAlbedo.mipmapCount : 0) + " levels)" +
                ", normal " + (normal != null ? normal.width + "x" + normal.height : "(none)") +
                ", shader " + shader.name);
        }

        private void ApplyFallbackMaterial()
        {
            if (_sphereRenderer == null) return;

            // Same shader as the textured path. MenuGlobe's _MainTex defaults to white, so leaving
            // it unset turns _Color into a flat lit body colour - one shader covers both paths, and
            // the fallback globe therefore gets identical lighting and terminator behaviour.
            var shader = Shader.Find("Periapsis/MenuGlobe");
            if (shader == null)
                shader = Shader.Find("Standard");
            if (shader == null)
            {
                Debug.LogWarning("[Periapsis] MenuBackdrop: no usable shader for the fallback globe.");
                return;
            }

            var mat = new Material(shader);

            // Use the flat colour for the home body from BodyRenderer
            var fallbackColor = BodyRenderer.BodyColors.TryGetValue(5, out var color)
                ? color
                : new Color(0.27f, 0.53f, 0.80f);  // Blue-green fallback

            mat.SetColor("_Color", fallbackColor);
            // Saturating a single uniform colour achieves nothing, so the grading defaults are not
            // applied here - only the ambient floor, so the night limb matches the textured path.
            if (mat.HasProperty("_AmbientFloor"))
                mat.SetFloat("_AmbientFloor", 0.015f);
            _sphereRenderer.material = mat;
        }
    }
}
