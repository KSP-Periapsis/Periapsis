// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Math;
using Periapsis.UnityIntegration.Ui;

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
        /// <b>Default is identity, and the reason is the mesh, not taste.</b> The
        /// <c>NavBall</c> prop's sphere is authored with its texture <b>poles on local ±Z</b> — the
        /// sky pole at <c>+Z</c>, the ground pole at <c>−Z</c> — while every frame this component
        /// derives (<c>NavReference</c>, <see cref="SimToUnityDir"/>, the marker placement) assumes
        /// the conventional up of <c>+Y</c>. Left uncorrected, the ball presents its ground pole
        /// straight at the camera: the instrument reads almost entirely brown with a thin blue band,
        /// which is what "the navball is orange side towards screen" was.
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
        /// <b>Corrected again, 2026-09-03 (plan 023f), from <c>(−90, 0, 0)</c> back to identity —
        /// and the evidence was already recorded here.</b> Read the capture note above again: it was
        /// taken with the craft <i>nose-up on the pad</i>. So "at <c>(−90, 0, 0)</c> it shows
        /// +10..+60 above the horizon and −10..−50 below" describes a horizon across the middle of
        /// the disc — the <b>side-on view of a plane in level flight</b>, at an attitude where a
        /// rocket should be looking down onto the sky pole. And "at identity the ball shows a pole
        /// dead centre" is the correct answer. What the earlier note adopted as the fix was the
        /// fault, and its own measurement said so; nobody re-read it because level flight looked
        /// right. The player's report — "we're viewing it from the side, that works if you are
        /// flying a plane, but a rocket we need to see it from top down" — and that capture agree.
        /// </para>
        /// <para>
        /// <b>Do not re-tune this in a single attitude.</b> One view can be satisfied by a wrong
        /// axis, which is exactly how <c>(−90, 0, 0)</c> survived. A candidate must hold for BOTH:
        /// nose at zenith → sky fills the disc and the painted horizon is a ring near the rim; nose
        /// on the horizon → the painted horizon runs straight across the middle. If the cardinal
        /// markings ever read <i>mirrored</i>, the fault is the sim→Unity axis conversion or the
        /// handedness of the <c>LookRotation</c> basis, and no value of this euler will fix it.
        /// </para>
        /// <para>
        /// This composes on the RIGHT of the display rotation
        /// (<c>displayRotation * Euler(correction)</c>) precisely because it is a mesh-axis remap: it
        /// converts mesh axes into the frame's axes before the display rotation applies.
        /// </para>
        /// <para>
        /// <b>It is NOT where a display-convention error belongs.</b> The 180-degree yaw added on
        /// 2026-09-04 sits in <c>displayRotation</c> instead, because the markers share that and must
        /// not receive this euler — see <c>RotateBallFromAttitude</c>. If the ball ever looks 180
        /// degrees out again, check there first: a value stuffed in here would fix the painted map
        /// and leave every marker on the opposite hemisphere.
        /// </para>
        [Header("Tuning: adjust after a Play Mode visual check")]
        [SerializeField]
        private Vector3 ballLocalCorrectionEulerDegrees = Vector3.zero;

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
        /// Whether to draw the six direction markers (prograde, retrograde, radial in/out,
        /// normal/anti-normal).
        /// <para>
        /// <b>Corrected 2026-09-03 (plan 023f): this was switched off on a misdiagnosis.</b> The
        /// markers were described as "loose dots beside the ball" cluttering the view, and read as a
        /// taste preference. They were in fact in the <i>wrong frame</i> — placed from inertial
        /// vectors interpreted as display-space directions, and hung off the non-rotating anchor, so
        /// they did not move when the craft rotated and drifted only as the orbit evolved. The
        /// player's own words were that they "were flying far from the orb". Reading a rendering
        /// defect as clutter and hiding it behind a boolean is the mistake worth recording here.
        /// Default is now true; the field stays so it remains a one-flag revert.
        /// </para>
        /// </summary>
        [SerializeField]
        private bool showDirectionMarkers = true;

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
        private Transform _targetMarker;
        private Transform _manoeuvreMarker;
        /// <summary>
        /// Last non-degenerate DISPLAY rotation. A degenerate snapshot must hold the ball
        /// AND the markers where they were: this method does not write the ball's rotation in that
        /// case, so returning identity for the markers would move one and not the other.
        /// </summary>
        private Quaternion _lastVesselInFrame = Quaternion.identity;

        /// <summary>Shared quad for every marker — one mesh, six renderers.</summary>
        private Mesh _markerQuad;

        /// <summary>
        /// The ball's ACTUAL visible radius, taken from the mesh bounds after it is built.
        /// <para>
        /// <b>Not <see cref="ballRadius"/>, and that distinction was a visible bug.</b> The ball's
        /// transform is never scaled, so its on-screen size is whatever the install's <c>NavSphere</c>
        /// mesh happens to be — while markers were being seated at <c>1.01 x ballRadius</c>, a
        /// serialized 0.5 that describes nothing the renderer uses. The markers ended up roughly half
        /// a radius off the surface, floating around the ball instead of sitting on it. Measuring the
        /// mesh makes the placement correct for whatever mesh is loaded, including the builtin sphere
        /// fallback.
        /// </para>
        /// </summary>
        private float _ballVisualRadius;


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

            // Also hide the gauge/reticle canvas — it's separate from _root.
            if (_gaugeCanvasGo != null && _gaugeCanvasGo.activeSelf != visible)
                _gaugeCanvasGo.SetActive(visible);

            // Explicit per the task: the overlay camera itself must not render while hidden,
            // not just have its GameObject deactivated (SetActive already achieves that, but
            // this makes the intent unambiguous and is cheap either way).
            if (_overlayCamera != null)
                _overlayCamera.enabled = visible;
        }

        private void UpdateFromSnapshot(FlightHudSnapshot snapshot)
        {
            var frame = snapshot.NavReference;

            var displayRotation = RotateBallFromAttitude(snapshot.VesselForwardInFrame, snapshot.VesselUpInFrame);
            PositionMarkers(frame, displayRotation);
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
        private Quaternion RotateBallFromAttitude(Vec3 vesselForwardInFrame, Vec3 vesselUpInFrame)
        {
            var forwardUnity = SimToUnityDir(vesselForwardInFrame);
            var upUnity = SimToUnityDir(vesselUpInFrame);

            // Degenerate snapshot (zero vectors, or forward parallel to up) would make LookRotation
            // emit an identity-with-warning; hold the previous orientation instead of jittering.
            //
            // Returning Quaternion.identity here is NOT the same thing, and the difference is a
            // desync: the ball keeps its previous orientation because this method simply does not
            // write to it, while the markers are placed from the RETURNED value and would jump to
            // wherever identity puts them. Ball and markers have to hold together.
            if (forwardUnity.sqrMagnitude < 1e-12f || upUnity.sqrMagnitude < 1e-12f)
                return _lastVesselInFrame;
            if (Vector3.Cross(forwardUnity, upUnity).sqrMagnitude < 1e-12f)
                return _lastVesselInFrame;

            var vesselInFrame = Quaternion.LookRotation(forwardUnity, upUnity);

            // THE DISPLAY ROTATION, and the 180-degree yaw in it is the fix for a real defect.
            //
            // `vesselInFrame` maps BODY axes to FRAME axes, so its inverse maps a frame direction
            // into body axes — and body +Z is the nose, which in this overlay points AWAY from the
            // camera (the camera sits at the anchor's parent origin looking along +Z at a ball 10
            // units in front). So `Inverse(vesselInFrame)` alone sends the direction the craft is
            // pointing to the FAR side of the ball, and shows the viewer the antipode of where the
            // nose is aimed.
            //
            // Measured in a paused session, holding prograde converged to 0.06 degrees — so the nose
            // was on prograde and the prograde marker had to be the one facing the viewer:
            //
            //     anchor yaw 0    MarkerPrograde camZ 10.510 (far)   MarkerRetrograde 9.490 (near)
            //     anchor yaw 180  MarkerPrograde camZ  9.490 (near)  MarkerRetrograde 10.510 (far)
            //
            // and the painted heading ribbon read 270 at the nose before the yaw and 90 after it, on
            // an eastward orbit where prograde is due east. Both say the same thing: 180 degrees out.
            // The player saw it as "orange side up" (nose-up shows the antipode, which is ground) and
            // as the marker glyphs disagreeing with the buttons, since the near-side marker was
            // always the opposite one.
            //
            // Yaw, not pitch: Ry(180) maps (0,0,1) to (0,0,-1) while leaving +Y alone, so sky stays
            // up. Rx(180) would fix the near/far error and invert the horizon with it.
            //
            // It lives HERE, in the rotation the ball and the markers share, and deliberately not in
            // ballLocalCorrectionEulerDegrees: that euler is a mesh-axis remap describing how the
            // install's own sphere happens to be built, and the markers must not receive it. This is
            // a property of the display convention instead, so both must.
            var displayRotation = Quaternion.Euler(0f, 180f, 0f) * Quaternion.Inverse(vesselInFrame);

            if (_ballTransform != null)
            {
                _ballTransform.localRotation =
                    displayRotation * Quaternion.Euler(ballLocalCorrectionEulerDegrees);
            }

            _lastVesselInFrame = displayRotation;
            return displayRotation;
        }

        // ------------------------------------------------------------------
        // Markers
        // ------------------------------------------------------------------

        private void PositionMarkers(NavReferenceFrame frame, Quaternion displayRotation)
        {
            PlaceMarker(_progradeMarker, frame.Prograde, frame, displayRotation);
            PlaceMarker(_retrogradeMarker, frame.Retrograde, frame, displayRotation);
            PlaceMarker(_radialOutMarker, frame.RadialOut, frame, displayRotation);
            PlaceMarker(_radialInMarker, frame.RadialIn, frame, displayRotation);
            PlaceMarker(_normalMarker, frame.Normal, frame, displayRotation);
            PlaceMarker(_antiNormalMarker, frame.AntiNormal, frame, displayRotation);

            // The vessel-forward marker is DELETED (023f), not merely unplaced: the ball is
            // counter-rotated so the craft's nose is always at the centre of the visible face, which
            // makes a marker for it permanently dead centre and carrying no information. A fixed
            // screen-space reticle does that job instead - see BuildNoseReticle.

            if (frame.TargetDirection.HasValue && _targetMarker != null)
            {
                _targetMarker.gameObject.SetActive(true);
                PlaceMarker(_targetMarker, frame.TargetDirection.Value, frame, displayRotation);
            }
            else if (_targetMarker != null)
            {
                _targetMarker.gameObject.SetActive(false);
            }

            if (frame.ManoeuvreDirection.HasValue && _manoeuvreMarker != null)
            {
                _manoeuvreMarker.gameObject.SetActive(true);
                PlaceMarker(_manoeuvreMarker, frame.ManoeuvreDirection.Value, frame, displayRotation);
            }
            else if (_manoeuvreMarker != null)
            {
                _manoeuvreMarker.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// Place one marker on the ball's surface along its direction vector.
        /// <para>
        /// <b>Corrected 2026-09-03 (plan 023f). The previous version was in the wrong frame.</b> It
        /// took <c>frame.Prograde</c> and treated it as a direction in the ball's <i>display</i>
        /// space. It is not: every vector on <see cref="NavReferenceFrame"/> - <c>Right</c>,
        /// <c>Up</c> and <c>Forward</c> included - is expressed in the <b>inertial</b> frame, while
        /// the display space is frame-local and then counter-rotated by
        /// <c>Inverse(vesselInFrame)</c>. So each marker's angular position was an inertial
        /// direction read as a display direction, unrelated to where that direction actually appears
        /// on the ball - and because markers hang off the non-rotating <see cref="_ballAnchor"/>,
        /// they did not move when the craft rotated at all, drifting only as the orbit evolved.
        /// </para>
        /// <para>
        /// The conversion that was needed already existed and went unused:
        /// <see cref="NavReference.ToFrameLocal"/>. Markers are rotated by the same
        /// <c>displayRotation</c> the ball uses, and deliberately <b>not</b> by
        /// <see cref="ballLocalCorrectionEulerDegrees"/> - that euler is a <i>mesh-axis</i> remap
        /// describing how the install's ball asset happens to be built, and project-authored markers
        /// have no such quirk. Parenting them under the ball transform would be the obvious shortcut
        /// and would silently apply the fudge, putting every marker 90 degrees off the painted
        /// feature it belongs beside, where both are wrong together and one view looks plausible.
        /// </para>
        /// </summary>
        private void PlaceMarker(Transform marker, Vec3 direction, NavReferenceFrame frame, Quaternion displayRotation)
        {
            if (marker == null)
                return;

            // Inertial direction -> frame-local, via the frame's own axes.
            var directionFrameLocal = NavReference.ToFrameLocal(direction, frame.Right, frame.Up, frame.Forward);

            // Frame-local -> Unity axes -> the ball's own counter-rotation. Seated just off the
            // surface so the ball itself occludes the markers on the far side.
            var dirUnity = SimToUnityDir(directionFrameLocal);
            marker.localPosition = (displayRotation * dirUnity) * (_ballVisualRadius * 1.02f);

            // Orientation is a CONSTANT, and deliberately not a function of where the marker sits.
            // Aiming each quad radially outward from the ball's centre is not billboarding: a marker
            // near the silhouette is then viewed edge-on and reads as an invisible sliver, exactly
            // where the player most needs to see it. Using Vector3.up as that aim's up hint is worse
            // - it is degenerate for a marker at the top or bottom of the ball, which (with the ball's
            // orientation corrected) is precisely where prograde sits on the pad, so LookRotation
            // would warn and return something arbitrary at the one attitude the instrument is read in
            // most.
            //
            // The overlay camera is orthographic, sits at the anchor's parent origin with identity
            // rotation, and looks along +Z. The marker quad's own normal is -Z (see BuildMarkerQuad's
            // winding), so it faces the camera at identity rotation from every position on the ball.
            // There is nothing to compute.
            marker.localRotation = Quaternion.identity;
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
            BuildNoseReticle();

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

            // The ball's visible radius after scaling. ScaleToRadius normalises whatever mesh
            // arrives to exactly ballRadius, so this is ballRadius by construction — but it is kept
            // as a named field because the previous version of this code measured the mesh's own
            // UNSCALED radius here and seated the markers off that, which put them inside the ball.
            // Marker placement must use the post-scale figure, and this says which that is.
            _ballVisualRadius = ballRadius;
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
                // MAX EXTENT, not extents.magnitude. ScaleToRadius divides ballRadius by whatever
                // it is handed, so it must be handed the mesh's RADIUS. `extents.magnitude` is the
                // diagonal of the extents vector — for a sphere of radius r that is r*sqrt(3) — so
                // passing it scaled the ball down by a further factor of 1.73 and the instrument has
                // been rendering at 0.5/sqrt(3) = 0.289 instead of 0.5 ever since.
                //
                // Two visible symptoms, one cause: the markers (seated off ballRadius) floated about
                // three quarters of a radius clear of a ball that was too small, and the ball itself
                // was 42 per cent under the size FitOrthographicSize assumes, so the whole
                // instrument was smaller on screen than the viewport arithmetic intended. The
                // builtin-sphere fallback below passes 0.5f — the true radius of a Unity primitive
                // sphere — and was right all along, which is what pins the contract.
                ScaleToRadius(ballGo.transform, MeshRadius(mesh));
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
        /// <summary>
        /// A mesh's radius: the largest half-extent of its bounds. For the sphere meshes this
        /// component handles, all three are equal; taking the max keeps it correct for a mesh that
        /// is not perfectly round rather than silently under-reporting.
        /// </summary>
        private static float MeshRadius(Mesh mesh)
        {
            var e = mesh.bounds.extents;
            return Mathf.Max(e.x, Mathf.Max(e.y, e.z));
        }

        private void ScaleToRadius(Transform t, float meshRadius)
        {
            if (meshRadius < 1e-6f)
                meshRadius = 0.5f;
            var scale = ballRadius / meshRadius;
            t.localScale = new Vector3(scale, scale, scale);
        }

        /// <summary>
        /// Build the six direction markers as flat symbol quads (plan 023f).
        /// <para>
        /// Symbol set, per the player's instruction ("a circle for prograde and X for retrograde,
        /// make up two symbols for the other directions") - read as two symbol <i>families</i> for
        /// the four remaining directions, each with a direction and an anti-direction variant.
        /// Triangles for the out-of-plane pair, because apex-up and apex-down read themselves;
        /// diamonds for the radial pair, solid meaning away from the body. Every pair is also
        /// separated by brightness in 023a's tints, so shape and colour reinforce each other rather
        /// than either carrying the distinction alone.
        /// </para>
        /// </summary>
        private void BuildMarkers()
        {
            _progradeMarker = CreateMarker("MarkerPrograde", NavballSymbols.Get(NavballSymbols.Symbol.Prograde));
            _retrogradeMarker = CreateMarker("MarkerRetrograde", NavballSymbols.Get(NavballSymbols.Symbol.Retrograde));
            _radialOutMarker = CreateMarker("MarkerRadialOut", NavballSymbols.Get(NavballSymbols.Symbol.RadialOut));
            _radialInMarker = CreateMarker("MarkerRadialIn", NavballSymbols.Get(NavballSymbols.Symbol.RadialIn));
            _normalMarker = CreateMarker("MarkerNormal", NavballSymbols.Get(NavballSymbols.Symbol.Normal));
            _antiNormalMarker = CreateMarker("MarkerAntiNormal", NavballSymbols.Get(NavballSymbols.Symbol.AntiNormal));
            _targetMarker = CreateMarker("MarkerTarget", NavballSymbols.Get(NavballSymbols.Symbol.Target));
            _targetMarker.gameObject.SetActive(false);
            _manoeuvreMarker = CreateMarker("MarkerManoeuvre", NavballSymbols.Get(NavballSymbols.Symbol.Manoeuvre));
            _manoeuvreMarker.gameObject.SetActive(false);
            // Draw the manoeuvre ring on top of every other marker so it stays visible
            // when it overlaps prograde/retrograde at the burn point.
            var mnRenderer = _manoeuvreMarker.GetComponent<MeshRenderer>();
            if (mnRenderer != null && mnRenderer.sharedMaterial != null)
                mnRenderer.sharedMaterial.renderQueue = 3010;

            // No vessel-forward marker: see PositionMarkers. The nose is always dead centre.
        }

        /// <summary>
        /// Generate the six symbol textures once, tint baked in. Shared by nothing - each symbol is
        /// its own shape and its own colour - but built here so the whole set is in one place.
        /// </summary>
        private Transform CreateMarker(string name, Texture2D symbolTexture)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_ballAnchor, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            var markerScale = _ballVisualRadius * 0.22f;
            go.transform.localScale = new Vector3(markerScale, markerScale, markerScale);

            var meshFilter = go.AddComponent<MeshFilter>();
            meshFilter.sharedMesh = _markerQuad != null ? _markerQuad : (_markerQuad = BuildMarkerQuad());

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            // Transparent, so the symbol's anti-aliased edges and the space around it let the ball
            // through. Depth testing still applies against the opaque ball, which is what hides the
            // markers on the far side.
            var shader = Shader.Find("Unlit/Transparent") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
            var mat = new Material(shader);
            if (symbolTexture != null)
                mat.mainTexture = symbolTexture;
            renderer.sharedMaterial = mat;

            return go.transform;
        }

        /// <summary>
        /// Unit quad in the XY plane, centred on the origin. Shared by every marker.
        /// <para>
        /// The winding gives the quad a <b>-Z</b> normal, which is what makes
        /// <see cref="PlaceMarker"/>'s constant identity rotation face the camera: the overlay camera
        /// looks along +Z, so the front face is the one pointing back at it.
        /// </para>
        /// </summary>
        private static Mesh BuildMarkerQuad()
        {
            var mesh = new Mesh();
            mesh.name = "NavballMarkerQuad";
            const float s = 0.5f;

            mesh.vertices = new Vector3[]
            {
                new Vector3(-s, -s, 0f),
                new Vector3(s, -s, 0f),
                new Vector3(s, s, 0f),
                new Vector3(-s, s, 0f)
            };
            mesh.uv = new Vector2[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            mesh.triangles = new int[] { 0, 2, 1, 0, 3, 2 };

            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Fixed nose reticle in SCREEN space, over the centre of the ball (plan 023f).
        /// <para>
        /// This replaces the deleted vessel-forward marker. The ball is counter-rotated so the
        /// craft's nose is always at the centre of the visible face, which made a 3D marker for it
        /// permanently dead centre and informationless; a static crosshair says the same thing
        /// without pretending to be an object on the ball.
        /// </para>
        /// </summary>
        private void BuildNoseReticle()
        {
            // Reuse the gauge canvas when the install supplied a gauge, otherwise make one. Either
            // way there is NO GraphicRaycaster: the reticle is decoration and must never absorb a
            // click meant for the hold-mode selector panel or the world behind it.
            var canvasGo = _gaugeCanvasGo;
            if (canvasGo == null)
            {
                canvasGo = new GameObject("NavballReticleCanvas");
                canvasGo.transform.SetParent(transform, false);
                var canvas = canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                // Below FlightHud (30) so the selector panel and readouts draw over it.
                canvas.sortingOrder = UiLayers.Navball;
                var scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.matchWidthOrHeight = 0.5f;
                _gaugeCanvasGo = canvasGo;
            }

            var reticleGo = new GameObject("NoseReticle");
            reticleGo.transform.SetParent(canvasGo.transform, false);
            var rect = reticleGo.AddComponent<RectTransform>();

            // Ball centre in normalised screen coordinates.
            //
            // Two things here are easy to get wrong, and the first cut of 023f got both:
            //
            // 1. The rect MUST be the camera's actual rect, not the serialised `viewportRect` field.
            //    ApplyBottomCrop returns a SHORTENED rect — with the defaults, height 0.56 becomes
            //    0.56 * 0.685 = 0.384 — and the camera is built with that. Measuring against the
            //    field's 0.56 inflates every offset below it.
            // 2. Vertically the ball is NOT at the rect's centre. The bottom crop is implemented by
            //    sliding the ball DOWN inside the view (`_ballYOffset` on `_ballAnchor`), because
            //    Unity clamps a camera rect to the screen and a negative rect y would just be undone.
            //    So the ball's centre sits `_ballYOffset` world units below the camera centre, which
            //    is `_ballYOffset / (2 * orthographicSize)` of the rect's height.
            //
            // Getting (1) wrong put the reticle about 0.048 of screen height above the nose — some
            // 50 px at 1080p — which is exactly how it was reported.
            var cameraRect = _overlayCamera != null ? _overlayCamera.rect : viewportRect;
            var centreX = cameraRect.x + cameraRect.width * 0.5f;
            var centreY = cameraRect.y + cameraRect.height * 0.5f;

            if (_overlayCamera != null && _overlayCamera.orthographicSize > 0f)
                centreY += cameraRect.height * (_ballYOffset / (2f * _overlayCamera.orthographicSize));

            rect.anchorMin = new Vector2(centreX, centreY);
            rect.anchorMax = new Vector2(centreX, centreY);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(42f, 42f);

            // The crosshair is the two bars and NOTHING else - no Image on this container, which
            // would draw a translucent square over the middle of the instrument. It is a layout
            // parent, not a graphic.
            CreateReticleBar(rect, new Vector2(42f, 3f));
            CreateReticleBar(rect, new Vector2(3f, 42f));
        }

        /// <summary>One bar of the nose reticle, centred on its parent.</summary>
        private static void CreateReticleBar(RectTransform parent, Vector2 size)
        {
            var go = new GameObject("Bar");
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;

            var image = go.AddComponent<Image>();
            image.color = new Color(1f, 0.85f, 0.1f, 0.85f);
            image.raycastTarget = false;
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
            canvas.sortingOrder = UiLayers.Navball + 1;
            var scaler = _gaugeCanvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            _gaugeCanvasGo.AddComponent<GraphicRaycaster>();

            var gaugeGo = new GameObject("ThrottleGauge");
            gaugeGo.transform.SetParent(_gaugeCanvasGo.transform, false);
            var rect = gaugeGo.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(-240f, 30f);
            rect.sizeDelta = new Vector2(36f, 225f);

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
