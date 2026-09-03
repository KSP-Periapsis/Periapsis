// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Math;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// The navball (plan 023a, Block 7): an overlay camera rendering an instance of the ball
    /// mesh loaded by <see cref="NavballAssets"/> (Block 6), rotated so its painted horizon
    /// matches the active <see cref="NavReferenceFrame"/>, with project-authored marker
    /// geometry for prograde/retrograde/radial/normal/vessel-forward.
    ///
    /// Visible only in <see cref="WorldMode.Flight"/> with a live
    /// <see cref="FlightHudSnapshot"/> — same gating as <see cref="FlightHud"/> and
    /// <see cref="SpaceCenterUI"/>. Does not display heading/pitch/roll text; that is
    /// <see cref="FlightHud"/>'s numbers, one owner per plan 023a.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class Navball : MonoBehaviour
    {
        // ---- Tuning knobs (docs/plans/023a-navball-and-flight-hud.md "Visual checks") ----
        // The plan explicitly expects a human to look at this in Play mode and adjust one of
        // these two values; that is normal, not a bug. Do not "fix" these by scanning the
        // install corpus for a derived answer.

        /// <summary>
        /// Extra local rotation applied to the ball on top of the frame-derived orientation,
        /// in degrees. Use this if the painted horizon does not sit on the ball's equator, or
        /// the map is rotated relative to the frame, once the ball is visible in Play mode.
        /// </summary>
        /// <para>
        /// <b>Default is −90 degrees about X, and the reason is the mesh, not taste.</b> The
        /// <c>NavBall</c> prop's sphere is authored with its texture <b>poles on local ±Z</b> — the
        /// sky pole at <c>+Z</c>, the ground pole at <c>−Z</c> — while every frame this component
        /// derives (<c>NavReference</c>, <see cref="SimToUnityDir"/>, the marker placement) assumes
        /// the conventional up of <c>+Y</c>. Left uncorrected, the ball presents its ground pole
        /// straight at the camera: the instrument reads almost entirely brown with a thin blue band,
        /// which is what "the navball is orange side towards screen" was.
        /// <c>Rx(−90)</c> maps mesh <c>+Z → +Y</c>, which puts the horizon across the equator, blue
        /// above, brown below, and the pitch ladder upright.
        /// </para>
        /// <para>
        /// Verified by capturing the overlay camera in a paused Play session: at identity the ball
        /// shows a pole dead centre with the heading ring around it (poles on Z, confirmed
        /// directly), and at <c>(−90, 0, 0)</c> it shows +10..+60 above the horizon and −10..−50
        /// below with 135/180/225 legible along it.
        /// </para>
        /// <para>
        /// <b>Corrected, 2026-09-03.</b> This defaulted to <c>(0, 0, 180)</c> first, on the guess
        /// that "upside down" meant an in-plane roll. That was wrong and the failure was
        /// instructive: a Z roll cannot change which hemisphere faces the camera, so it inverted all
        /// the numbers while leaving the brown face pointing at the viewer. Guessing an axis is not
        /// a substitute for looking at the thing.
        /// </para>
        /// <para>
        /// This composes on the RIGHT of the frame rotation
        /// (<c>Inverse(vesselInFrame) * Euler(correction)</c>) precisely because it is a mesh-axis
        /// remap: it converts mesh axes into the frame's axes before the frame rotation applies.
        /// </para>
        [Header("Tuning: adjust after a Play Mode visual check")]
        [SerializeField]
        private Vector3 ballLocalCorrectionEulerDegrees = new Vector3(-90f, 0f, 0f);

        /// <summary>
        /// Which entry of <see cref="NavballAssets.BallTextures"/> (model000–model003) to bind
        /// as the ball's albedo. Use this if the wrong map lands as the visible face.
        /// </summary>
        [SerializeField]
        private int ballTextureIndex = -1;


        /// <summary>
        /// Render the ball with an unlit shader instead of the model's lit one.
        /// <para>
        /// Default true, and it matters: the model's own material is <c>Standard</c> (PBR), so a ball
        /// using it is lit by scene lights — it would dim and go black on a body's night side, exactly
        /// when the player most needs to read attitude. An instrument has to stay legible regardless
        /// of where the sun is, so the albedo map is shown flat. Set false to see the model's lit
        /// material as authored.
        /// </para>
        /// </summary>
        [SerializeField]
        private bool unlitBall = true;

        // ---- Overlay camera placement (not one of the two required tuning knobs above, but
        // exposed so the gap FlightHud leaves at the bottom of the screen can be matched by eye). ----
        [Header("Overlay camera placement")]
        /// <summary>
        /// Normalised screen viewport of the overlay camera (x, y, width, height), origin bottom-left.
        /// <para>
        /// <b>This is the size knob.</b> The ball's on-screen diameter is
        /// <c>0.74 x height x screenHeight</c> pixels — 0.74 because
        /// <see cref="Camera.orthographicSize"/> is set to <c>ballRadius * 1.35</c>, so the ball fills
        /// 1/1.35 of the viewport's height. Raise <c>height</c> to make the instrument bigger and keep
        /// <c>x = (1 - width) / 2</c> to stay horizontally centred.
        /// </para>
        /// <para>
        /// Default is 0.40 x 0.56, giving roughly a 450 px ball on a 1080p screen — deliberately large,
        /// because reading attitude off a small ball has no precision. The camera clears depth only, so
        /// the parts of the viewport the ball does not cover stay fully transparent and cost nothing
        /// visually; an oversized viewport is not an oversized instrument.
        /// </para>
        /// <para>
        /// <b>The ball is deliberately cropped at the bottom.</b> <c>y</c> is negative so the viewport
        /// extends below the screen edge and the bottom quarter of the sphere is clipped away, leaving
        /// the top three quarters visible. A full circle is mostly wasted area — the lower cap shows
        /// the ground hemisphere the craft is flying away from, and it costs screen exactly where the
        /// craft is. Cropping rather than shrinking keeps the ball's diameter, and with it the angular
        /// precision that made it large in the first place.
        /// </para>
        /// <para>
        /// The arithmetic, so the crop can be retuned without rederiving it: the ball's on-screen
        /// diameter is <c>0.74 x height</c> of the screen (see the size note above), so with
        /// <c>height = 0.56</c> it is <c>0.414</c>, and a quarter of that is <c>0.1035</c>. The ball is
        /// centred in the viewport, so its bottom sits at <c>y + (height - 0.414) / 2</c>. Setting
        /// <c>y = -0.177</c> puts that bottom edge at <c>-0.104</c> — one quarter of a diameter below
        /// the screen. To show more of the ball, move <c>y</c> toward zero.
        /// </para>
        /// </summary>
        [SerializeField]
        private Rect viewportRect = new Rect(0.30f, 0.02f, 0.40f, 0.56f);

        /// <summary>
        /// Fraction of the ball's height cut off the BOTTOM, so the instrument occupies less screen
        /// without the ball itself getting smaller. 0 shows the whole sphere; 0.25 shows the top
        /// three quarters.
        /// <para>
        /// <b>Why this is not just a smaller <see cref="viewportRect"/>.</b> Unity clamps a camera
        /// rect to the screen, and the ball's pixel size is
        /// <c>rect.height x screenHeight / (2 x orthographicSize)</c> — so shrinking the rect alone
        /// (or pushing it off-screen with a negative <c>y</c>, which the clamp undoes) just shrinks
        /// the ball. A crop has to move the rect height and the orthographic size together and
        /// offset the ball within the view, which is what <see cref="ApplyBottomCrop"/> does.
        /// </para>
        /// <para>
        /// The lower cap of the ball shows the ground hemisphere the craft is flying away from, so
        /// it is the cheapest quarter to give up, and cropping keeps the diameter — and with it the
        /// angular precision that made the ball large in the first place.
        /// </para>
        /// </summary>
        [SerializeField]
        [Range(0f, 0.5f)]
        private float bottomCropFraction = 0.25f;

        /// <summary>
        /// Whether to draw the seven direction markers (prograde, retrograde, radial in/out,
        /// normal/anti-normal, vessel forward). Off: they read as loose dots beside the ball and
        /// clutter the view the craft needs. The build path is kept intact because 023b's
        /// click-a-marker-to-hold-that-direction needs them back — this is a default, not a deletion.
        /// </summary>
        [SerializeField]
        private bool showDirectionMarkers;

        /// <summary>Vertical offset applied to the ball so <see cref="bottomCropFraction"/> of it falls outside the camera rect.</summary>
        private float _ballYOffset;

        [SerializeField]
        private float ballRadius = 0.5f;

        /// <summary>Preferred name for the isolation layer. Named layers cannot be created from
        /// script; if this name is not configured in Edit &gt; Project Settings &gt; Tags and
        /// Layers, <see cref="FallbackLayerIndex"/> is used instead and a warning is logged once.</summary>
        private const string NavballLayerName = "Navball";

        /// <summary>Fallback layer index used when <see cref="NavballLayerName"/> is not configured.
        /// Chosen high and away from layers already used elsewhere in this project
        /// (e.g. VesselEditor's PartPreviewRenderer uses 31).</summary>
        private const int FallbackLayerIndex = 30;

        private DemoFreePlayHost _host;
        private int _resolvedLayer = -1;
        private bool _mainCameraExcluded;
        private bool _warnedLayer;
        private bool _warnedNoAssets;
        private bool _built;

        private GameObject _root;
        private Camera _overlayCamera;
        private Transform _ballAnchor;
        private Transform _ballTransform;
        private Material _ballMaterial;

        private Transform _progradeMarker;
        private Transform _retrogradeMarker;
        private Transform _radialOutMarker;
        private Transform _radialInMarker;
        private Transform _normalMarker;
        private Transform _antiNormalMarker;
        private Transform _vesselForwardMarker;

        private GameObject _gaugeCanvasGo;
        private Image _throttleGaugeImage;

        void Start()
        {
            _host = GetComponent<DemoFreePlayHost>();

            // Load-on-first-use: the loading scene already calls this, but Play-from-scene in
            // the Editor skips LoadingScene entirely, so this must be able to fill the holder
            // itself. EnsureLoaded is idempotent (docs/plans/023a Block 6) — calling it again
            // here after LoadingScene already ran is a no-op hit, never a re-parse.
            var installRoot = ContentRootService.Instance != null ? ContentRootService.Instance.Roots?.InstallRoot : null;
            NavballAssets.EnsureLoaded(installRoot);

            EnsureBuilt();
        }

        void Update()
        {
            EnsureMainCameraExcludesNavballLayer();

            var visible = false;
            FlightHudSnapshot? snapshot = null;

            if (WorldState.CurrentMode == WorldMode.Flight && _host != null && _host.Session != null)
            {
                snapshot = _host.Session.BuildFlightHudSnapshot();
                visible = snapshot.HasValue;
            }

            SetVisible(visible);
            if (!visible)
                return;

            UpdateFromSnapshot(snapshot.Value);
        }

        private void SetVisible(bool visible)
        {
            if (_root != null && _root.activeSelf != visible)
                _root.SetActive(visible);

            // Explicit per the task: the overlay camera itself must not render while hidden,
            // not just have its GameObject deactivated (SetActive already achieves that, but
            // this makes the intent unambiguous and is cheap either way).
            if (_overlayCamera != null)
                _overlayCamera.enabled = visible;
        }

        private void UpdateFromSnapshot(FlightHudSnapshot snapshot)
        {
            var frame = snapshot.NavReference;

            RotateBallFromAttitude(snapshot.VesselForwardInFrame, snapshot.VesselUpInFrame);
            PositionMarkers(frame);
            UpdateThrottleGauge(snapshot.Throttle);
        }

        // ------------------------------------------------------------------
        // Ball orientation
        // ------------------------------------------------------------------

        /// <summary>
        /// Orient the ball to show the craft's attitude within the active frame.
        /// <para>
        /// <b>The ball counter-rotates.</b> A navball is a sphere painted with the surrounding
        /// frame's horizon, viewed from inside the craft: the point facing the camera is wherever
        /// the nose is aimed. So the ball's rotation is the <i>inverse</i> of the vessel's attitude
        /// relative to the frame, not the frame's own orientation.
        /// </para>
        /// <para>
        /// An earlier version of this method built the rotation from
        /// <see cref="NavReferenceFrame.Forward"/>/<see cref="NavReferenceFrame.Up"/> alone. That is
        /// wrong in a way worth recording: the frame triad comes from position and velocity only, so
        /// it barely moves while the craft rotates — the ball sat still and the instrument showed
        /// nothing. The attitude has to come from the snapshot's frame-local vessel axes.
        /// </para>
        /// <para>
        /// <c>VesselForwardInFrame</c>/<c>VesselUpInFrame</c> are already expressed in frame
        /// coordinates (+X right, +Y up, +Z forward), so each converts to Unity with the same
        /// per-axis Y/Z swap used for direction vectors elsewhere
        /// (<c>PartVesselRenderer.SimToUnityDir</c> / <c>PlaceholderRenderer.SimToUnityDir</c>).
        /// Converting the two vectors and letting <see cref="Quaternion.LookRotation(Vector3, Vector3)"/>
        /// derive the basis avoids transporting a quaternion across the Z-up/Y-up handedness change,
        /// which is the easy thing to get subtly wrong here.
        /// </para>
        /// </summary>
        private void RotateBallFromAttitude(Vec3 vesselForwardInFrame, Vec3 vesselUpInFrame)
        {
            if (_ballTransform == null)
                return;

            var forwardUnity = SimToUnityDir(vesselForwardInFrame);
            var upUnity = SimToUnityDir(vesselUpInFrame);

            // Degenerate snapshot (zero vectors, or forward parallel to up) would make LookRotation
            // emit an identity-with-warning; hold the previous orientation instead of jittering.
            if (forwardUnity.sqrMagnitude < 1e-12f || upUnity.sqrMagnitude < 1e-12f)
                return;
            if (Vector3.Cross(forwardUnity, upUnity).sqrMagnitude < 1e-12f)
                return;

            var vesselInFrame = Quaternion.LookRotation(forwardUnity, upUnity);

            // Inverse: the ball shows the frame as seen from the craft.
            _ballTransform.localRotation =
                Quaternion.Inverse(vesselInFrame) * Quaternion.Euler(ballLocalCorrectionEulerDegrees);
        }

        // ------------------------------------------------------------------
        // Markers
        // ------------------------------------------------------------------

        private void PositionMarkers(NavReferenceFrame frame)
        {
            PlaceMarker(_progradeMarker, frame.Prograde);
            PlaceMarker(_retrogradeMarker, frame.Retrograde);
            PlaceMarker(_radialOutMarker, frame.RadialOut);
            PlaceMarker(_radialInMarker, frame.RadialIn);
            PlaceMarker(_normalMarker, frame.Normal);
            PlaceMarker(_antiNormalMarker, frame.AntiNormal);
            PlaceMarker(_vesselForwardMarker, frame.VesselForward);

            // TargetDirection / ManoeuvreDirection are reserved for 023c/023d and always null in
            // this plan (see FlightHudSnapshot.NavReference doc comment) — not rendered here.
        }

        /// <summary>
        /// Place one marker on the ball's surface along its unit vector. Markers are children of
        /// <see cref="_ballAnchor"/> (the fixed, non-rotating parent the ball itself is also a
        /// child of), positioned with the same sim→Unity conversion used for the ball's own
        /// orientation, so a marker vector and the ball's painted horizon agree on axes.
        /// </summary>
        private void PlaceMarker(Transform marker, Vec3 direction)
        {
            if (marker == null)
                return;

            var dirUnity = SimToUnityDir(direction);
            marker.localPosition = dirUnity * (ballRadius * 1.08f);
        }

        // ------------------------------------------------------------------
        // Optional throttle gauge
        // ------------------------------------------------------------------

        private void UpdateThrottleGauge(double throttle)
        {
            if (_throttleGaugeImage == null)
                return;

            var clamped = System.Math.Max(0.0, System.Math.Min(1.0, throttle));
            _throttleGaugeImage.fillAmount = (float)clamped;
        }

        // ------------------------------------------------------------------
        // Build
        // ------------------------------------------------------------------

        private void EnsureBuilt()
        {
            if (_built)
                return;
            _built = true;

            _resolvedLayer = ResolveLayer();

            _root = new GameObject("NavballRoot");
            _root.transform.SetParent(transform, false);
            _root.transform.localPosition = Vector3.zero;
            _root.transform.localRotation = Quaternion.identity;

            BuildCamera();
            BuildBall();
            if (showDirectionMarkers)
                BuildMarkers();
            BuildOptionalGauge();

            SetLayerRecursively(_root, _resolvedLayer);
        }

        private void BuildCamera()
        {
            var cameraGo = new GameObject("NavballCamera");
            cameraGo.transform.SetParent(_root.transform, false);
            cameraGo.transform.localPosition = Vector3.zero;
            cameraGo.transform.localRotation = Quaternion.identity;

            _overlayCamera = cameraGo.AddComponent<Camera>();
            _overlayCamera.orthographic = true;
            var (croppedOrthoSize, croppedRect, ballYOffset) = ApplyBottomCrop(FitOrthographicSize());
            _overlayCamera.orthographicSize = croppedOrthoSize;
            _ballYOffset = ballYOffset;
            // Depth-clear only: this camera must not clear colour over the whole screen, or it
            // would blank out the main solar-system camera's output underneath it.
            _overlayCamera.clearFlags = CameraClearFlags.Depth;
            _overlayCamera.cullingMask = 1 << _resolvedLayer;
            _overlayCamera.rect = croppedRect;
            _overlayCamera.nearClipPlane = 0.1f;
            _overlayCamera.farClipPlane = 50f;
            // Render after the main camera (default depth 0) so the ball draws on top.
            _overlayCamera.depth = 10;
            _overlayCamera.allowHDR = false;
            _overlayCamera.useOcclusionCulling = false;

            _ballAnchor = new GameObject("NavballAnchor").transform;
            _ballAnchor.SetParent(cameraGo.transform, false);
            // A fixed point in front of the camera; the anchor itself never rotates — only the
            // ball and markers under it move, each frame, from the current NavReferenceFrame.
            _ballAnchor.localPosition = new Vector3(0f, _ballYOffset, 10f);
            _ballAnchor.localRotation = Quaternion.identity;
        }

        private void BuildBall()
        {
            var ballGo = new GameObject("NavSphere");
            ballGo.transform.SetParent(_ballAnchor, false);
            ballGo.transform.localPosition = Vector3.zero;
            _ballTransform = ballGo.transform;

            Mesh mesh = null;
            IReadOnlyDictionary<int, Texture2D> ballTextures = null;

            if (NavballAssets.IsLoaded && NavballAssets.BallMesh != null)
            {
                mesh = NavballAssets.BallMesh;
                ballTextures = NavballAssets.BallTextures;
            }
            else
            {
                WarnNoAssetsOnce();
            }

            var meshFilter = ballGo.AddComponent<MeshFilter>();
            var meshRenderer = ballGo.AddComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;

            // Build the ball material from an explicitly chosen albedo, NOT from
            // MaterialBuilder.BuildMaterials. That path is right for parts and wrong here: this
            // model's materials are the old .mu format (shader index, no named properties), so
            // MainTexIndex is null for every one of them and BuildMaterials falls back to "use the
            // first available texture" — which bound a 256x256 housing map to the ball and made it
            // look untextured. NavballAssets.BallAlbedoTextureIndex derives the right one from
            // aspect ratio instead.
            var albedo = SelectBallAlbedo(ballTextures);

            var shader = (unlitBall ? Shader.Find("Unlit/Texture") : null)
                         ?? Shader.Find("Standard")
                         ?? Shader.Find("Diffuse");
            _ballMaterial = new Material(shader);

            if (albedo != null)
            {
                _ballMaterial.mainTexture = albedo;
            }
            else
            {
                Debug.LogWarning(
                    "[Periapsis] Navball has no usable texture — the ball will render untextured. " +
                    "Check the earlier '[Periapsis] Navball: N texture(s)' line for what resolved.");
            }

            if (mesh != null)
            {
                meshFilter.sharedMesh = mesh;
                ScaleToRadius(ballGo.transform, mesh.bounds.extents.magnitude);
            }
            else
            {
                // Missing folder / demo-only install: untextured Unity primitive sphere so the
                // instrument still functions (docs/plans/023a Block 7).
                meshFilter.sharedMesh = BuiltinSphereMesh();
                ScaleToRadius(ballGo.transform, 0.5f);
            }

            meshRenderer.sharedMaterial = _ballMaterial;
        }

        /// <summary>
        /// The ball's colour map. Order of preference:
        /// <list type="number">
        /// <item><see cref="ballTextureIndex"/> when set to a non-negative value — the manual override.</item>
        /// <item><see cref="NavballAssets.BallAlbedoTextureIndex"/>, the 2:1 equirectangular map.</item>
        /// <item>any texture that resolved, so a wrong map beats a blank ball.</item>
        /// </list>
        /// Each fallback logs once, because "the ball looks wrong" is otherwise very hard to trace.
        /// </summary>
        private Texture2D SelectBallAlbedo(IReadOnlyDictionary<int, Texture2D> textures)
        {
            if (textures == null || textures.Count == 0)
                return null;

            Texture2D texture;

            if (ballTextureIndex >= 0)
            {
                if (textures.TryGetValue(ballTextureIndex, out texture) && texture != null)
                    return texture;
                Debug.LogWarning(
                    "[Periapsis] Navball ballTextureIndex " + ballTextureIndex +
                    " is not present in the model's texture table; falling back to auto-detect.");
            }

            var auto = NavballAssets.BallAlbedoTextureIndex;
            if (auto >= 0 && textures.TryGetValue(auto, out texture) && texture != null)
                return texture;

            foreach (var kv in textures)
            {
                if (kv.Value == null) continue;
                Debug.LogWarning(
                    "[Periapsis] Navball found no 2:1 equirectangular texture; using index " +
                    kv.Key + " (" + kv.Value.width + "x" + kv.Value.height + "). Set " +
                    "ballTextureIndex on the Navball component to override.");
                return kv.Value;
            }

            return null;
        }

        private static Mesh BuiltinSphereMesh()
        {
            var temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var mesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(temp);
            return mesh;
        }

        /// <summary>
        /// Orthographic half-height that keeps the whole ball visible, with a small margin.
        /// <para>
        /// An orthographic camera's <see cref="Camera.orthographicSize"/> is the <i>vertical</i>
        /// half-extent; the horizontal half-extent is that times the viewport's pixel aspect. So a
        /// viewport that is taller than it is wide crops the ball's left and right edges — the sides
        /// carrying the heading gradations. When that would happen, widen the vertical extent so the
        /// horizontal one is sufficient instead, which shrinks the ball slightly rather than clipping it.
        /// </para>
        /// </summary>
        /// <summary>
        /// Turn the uncropped fit into a cropped one: returns the orthographic size, the camera
        /// rect and the ball's vertical offset that together cut <see cref="bottomCropFraction"/>
        /// off the bottom of the ball while leaving its on-screen diameter unchanged.
        /// </summary>
        /// <remarks>
        /// The ball's pixel diameter is <c>rect.height x screenHeight / (2 x orthographicSize)</c>,
        /// so the rect height and the orthographic size have to move by the same factor — change
        /// either alone and the ball resizes instead of cropping. With the ball centred at the
        /// origin of the camera's view, the window kept is
        /// <c>[-ballRadius + 2 x ballRadius x crop, +orthoFit]</c>: the bottom edge rises past the
        /// cropped-away cap, the top edge and its margin stay put, and the ball is then pushed down
        /// by the midpoint of that window so the camera still frames it. At the default
        /// <c>crop = 0.25</c> with <c>ballRadius = 0.5</c> that is a window of 0.925 world units
        /// against 1.35 uncropped — about 31% less screen height for the same size ball.
        /// </remarks>
        private (float OrthoSize, Rect Rect, float BallYOffset) ApplyBottomCrop(float orthoFit)
        {
            if (bottomCropFraction <= 0f)
                return (orthoFit, viewportRect, 0f);

            var top = orthoFit;
            var bottom = -ballRadius + (2f * ballRadius * bottomCropFraction);
            if (bottom >= top)
                return (orthoFit, viewportRect, 0f);

            var span = top - bottom;
            var scale = span / (2f * orthoFit);

            var rect = new Rect(
                viewportRect.x,
                viewportRect.y,
                viewportRect.width,
                viewportRect.height * scale);

            // Negative: the ball moves DOWN in the view, so the part below the new bottom edge
            // falls outside the camera rect and is simply never rendered (the camera clears depth
            // only, so nothing else is disturbed).
            var ballYOffset = -(top + bottom) * 0.5f;

            return (span * 0.5f, rect, ballYOffset);
        }

        private float FitOrthographicSize()
        {
            const float Margin = 1.35f;
            var wanted = ballRadius * Margin;

            var w = viewportRect.width * Screen.width;
            var h = viewportRect.height * Screen.height;
            if (w <= 0f || h <= 0f)
                return wanted;

            var aspect = w / h;
            if (aspect >= 1f)
                return wanted;

            // Horizontal half-extent is wanted * aspect; it must still cover ballRadius.
            var needed = ballRadius * Margin / aspect;
            return Mathf.Max(wanted, needed);
        }

        /// <summary>Uniformly scale <paramref name="t"/> so a mesh whose bounding-sphere radius
        /// is <paramref name="meshRadius"/> (in its own local units) fills <see cref="ballRadius"/>.</summary>
        private void ScaleToRadius(Transform t, float meshRadius)
        {
            if (meshRadius < 1e-6f)
                meshRadius = 0.5f;
            var scale = ballRadius / meshRadius;
            t.localScale = new Vector3(scale, scale, scale);
        }

        private void BuildMarkers()
        {
            _progradeMarker = CreateMarker("MarkerPrograde", new Color(0.2f, 1f, 0.2f));
            _retrogradeMarker = CreateMarker("MarkerRetrograde", new Color(0.6f, 1f, 0.6f));
            _radialOutMarker = CreateMarker("MarkerRadialOut", new Color(1f, 0.2f, 1f));
            _radialInMarker = CreateMarker("MarkerRadialIn", new Color(0.7f, 0.2f, 0.7f));
            _normalMarker = CreateMarker("MarkerNormal", new Color(0.3f, 0.5f, 1f));
            _antiNormalMarker = CreateMarker("MarkerAntiNormal", new Color(0.15f, 0.25f, 0.5f));
            _vesselForwardMarker = CreateMarker("MarkerVesselForward", Color.white, PrimitiveType.Cube);
        }

        /// <summary>
        /// One small project-authored marker: a Unity primitive (never an install icon —
        /// docs/10-presentation-layer.md §4), tinted, unlit, collider stripped.
        /// </summary>
        private Transform CreateMarker(string name, Color color, PrimitiveType shape = PrimitiveType.Sphere)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name = name;
            go.transform.SetParent(_ballAnchor, false);

            var collider = go.GetComponent<Collider>();
            if (collider != null)
                Object.Destroy(collider);

            var markerScale = ballRadius * 0.10f;
            go.transform.localScale = new Vector3(markerScale, markerScale, markerScale);

            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                var shader = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
                var mat = new Material(shader);
                mat.color = color;
                renderer.sharedMaterial = mat;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            return go.transform;
        }

        /// <summary>
        /// Optional strip gauge (docs/plans/023a §"Navball is a 3D ball"): throttle only, driven
        /// by the snapshot's throttle via <see cref="Image.fillAmount"/> — cheap, no needle
        /// animation. The Gee gauge is deliberately left unbound: the snapshot has no real
        /// crew-G field and the plan forbids faking it from pad μ/r².
        /// </summary>
        private void BuildOptionalGauge()
        {
            if (!NavballAssets.IsLoaded || NavballAssets.GaugeThrottle == null)
                return;

            _gaugeCanvasGo = new GameObject("NavballGaugeCanvas");
            _gaugeCanvasGo.transform.SetParent(transform, false);
            var canvas = _gaugeCanvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Same layer band as FlightHud (30); this is a small decoration next to the ball,
            // not an independent instrument, so it does not need its own ordering slot.
            canvas.sortingOrder = 29;
            var scaler = _gaugeCanvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            _gaugeCanvasGo.AddComponent<GraphicRaycaster>();

            var gaugeGo = new GameObject("ThrottleGauge");
            gaugeGo.transform.SetParent(_gaugeCanvasGo.transform, false);
            var rect = gaugeGo.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(-160f, 20f);
            rect.sizeDelta = new Vector2(24f, 150f);

            _throttleGaugeImage = gaugeGo.AddComponent<Image>();
            var sprite = Sprite.Create(
                NavballAssets.GaugeThrottle,
                new Rect(0, 0, NavballAssets.GaugeThrottle.width, NavballAssets.GaugeThrottle.height),
                new Vector2(0.5f, 0.5f));
            _throttleGaugeImage.sprite = sprite;
            _throttleGaugeImage.type = Image.Type.Filled;
            _throttleGaugeImage.fillMethod = Image.FillMethod.Vertical;
            _throttleGaugeImage.fillOrigin = (int)Image.OriginVertical.Bottom;
            _throttleGaugeImage.fillAmount = 0f;
            _throttleGaugeImage.raycastTarget = false;

            // Not rendered on the isolation layer — this is a Canvas overlay, not a 3D object in
            // the overlay camera's world, so SetLayerRecursively (which only walks _root) never
            // touches it.
        }

        // ------------------------------------------------------------------
        // Layer isolation
        // ------------------------------------------------------------------

        private int ResolveLayer()
        {
            var named = LayerMask.NameToLayer(NavballLayerName);
            if (named >= 0)
                return named;

            if (!_warnedLayer)
            {
                _warnedLayer = true;
                Debug.LogWarning(
                    $"[Periapsis] No layer named '{NavballLayerName}' is configured; falling back " +
                    $"to layer index {FallbackLayerIndex}. Layers cannot be created from script — " +
                    $"add a layer named '{NavballLayerName}' in Edit > Project Settings > Tags and " +
                    "Layers for a named, unambiguous overlay layer.");
            }
            return FallbackLayerIndex;
        }

        /// <summary>
        /// The main solar-system camera must not render the navball layer, or the two cameras
        /// fight for the same pixels. Polled (cheap, idempotent) rather than done once in
        /// <see cref="EnsureBuilt"/>, because <c>Camera.main</c> may not exist yet when this
        /// component starts, depending on GameObject/script ordering in the scene.
        /// </summary>
        private void EnsureMainCameraExcludesNavballLayer()
        {
            if (_mainCameraExcluded || _resolvedLayer < 0)
                return;

            var mainCamera = Camera.main;
            if (mainCamera == null)
                return;

            mainCamera.cullingMask &= ~(1 << _resolvedLayer);
            _mainCameraExcluded = true;
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            if (go == null)
                return;
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursively(child.gameObject, layer);
        }

        private void WarnNoAssetsOnce()
        {
            if (_warnedNoAssets)
                return;
            _warnedNoAssets = true;
            Debug.LogWarning(
                "[Periapsis] Navball mesh not available (no install configured, or the prop " +
                "folder was not found); using an untextured Unity sphere.");
        }

        /// <summary>
        /// Direction-only sim→Unity conversion: Y↔Z swap (sim Z-up → Unity Y-up), normalized.
        /// Same convention as <c>PartVesselRenderer.SimToUnityDir</c> /
        /// <c>PlaceholderRenderer.SimToUnityDir</c> — reused here rather than re-derived, per
        /// the handedness caveat in docs/plans/023a-navball-and-flight-hud-task.md Block 7.
        /// </summary>
        private static Vector3 SimToUnityDir(Vec3 v)
        {
            var unity = new Vector3((float)v.X, (float)v.Z, (float)v.Y);
            return unity.sqrMagnitude > 1e-12f ? unity.normalized : Vector3.forward;
        }
    }
}
