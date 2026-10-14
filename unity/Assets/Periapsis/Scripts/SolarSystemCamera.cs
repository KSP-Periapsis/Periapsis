// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Free-flying solar system camera with body focus selection.
    /// Orbits around a focused body, with adaptive speed based on distance.
    /// Zoom lives in sim metres (<see cref="orbitMetres"/>); display
    /// <see cref="distance"/> is derived after this camera writes
    /// <see cref="WorldScale.Factor"/> (plan 013).
    /// Controls: right-click-drag to orbit, scroll to zoom.
    /// Tab / Shift+Tab cycle bodies then crafts then none (plan 010 S3).
    /// [ / ] cycle crafts only. Backspace clears focus (keeps last body as origin).
    /// 0 focuses the primary craft. Double-click a body or craft to focus it.
    /// M lerps to map / orbit framing and back. V cycles the view mode (Surface / Orbit / Docking).
    /// Exposes <see cref="CameraOriginInertial"/> for the presentation adapter.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    [DefaultExecutionOrder(-100)]
    public class SolarSystemCamera : MonoBehaviour
    {
        private DemoFreePlayHost _host;
        private Camera _camera;

        [Header("Orbit")]
        [Tooltip("Orbit distance from the focus in sim metres. Scroll and M multiply/lerp this.")]
        public double orbitMetres;

        [Tooltip("Derived display distance (orbitMetres × Factor). Other systems read this.")]
        public float distance = 20f;

        [Tooltip("Pitch angle (degrees).")]
        public float pitch = 20f;

        [Tooltip("Yaw angle (degrees).")]
        public float yaw = 0f;

        [Header("Focus")]
        [Tooltip("Body id to focus on. Ignored while focusVesselIndex >= 0. -1 = no body focus.")]
        public int focusBodyId = -1;

        [Tooltip("Craft index to focus on, or -1 if focus is a body / none.")]
        public int focusVesselIndex = -1;

        /// <summary>True when the camera is focused on a craft (burns are allowed once S7 wires them).</summary>
        public bool HasCraftFocus => focusVesselIndex >= 0;

        /// <summary>True after M until M again. Independent of Factor (flight is always 1:1).</summary>
        public bool IsMapView => _mapView;

        /// <summary>M-key map / system view only. Hub and flight stay at Factor = 1.</summary>
        public const float MapDisplayFactor = 1e-6f;

        /// <summary>Scene camera this rig drives. Body span-cull reads the far clip.</summary>
        public Camera UnityCamera => _camera;

        /// <summary>Body used for LOD tiers when a craft is focused (its dominant attractor).</summary>
        public int LodFocusBodyId { get; private set; } = -1;

        int _lastBodyId = 1;

        // #region 022a Hub (Space Center) override — skip craft-focus logic entirely
        /// <summary>
        /// When true, <c>UpdateOrigin</c> and <c>CloseUpFactor</c> use the nearby body
        /// (not a vessel dominant body), Factor is forced to ceiling. Set by
        /// <see cref="DemoFreePlayHost.EnterSpaceCenterMode"/> via <c>SetHubFocus</c>.
        /// HubCameraOrbit drives Camera.main.transform directly — this component only
        /// computes Factor for body renderers.
        /// </summary>
        internal bool HubMode;

        /// <summary>Seed LOD/hub focus onto the pad body.</summary>
        internal void SetHubFocus(int padBodyId)
        {
            _lastBodyId = padBodyId;
            LodFocusBodyId = padBodyId;
        }

        /// <summary>
        /// Pin Factor, origin, and LOD focus to the pad immediately — do not wait for
        /// LateUpdate. Frozen hub <c>CaptureFrame</c> runs in Update, before this
        /// component's LateUpdate; using a leftover (or default-zero / Sun) origin at
        /// Factor 1 places the home body at ~1.36e10 display units and the globe
        /// vanishes while KSC cubes, parented to the mesh, still show.
        /// </summary>
        internal void ApplyHubOrigin()
        {
            HubMode = true;
            _mapView = false;
            CancelMapLerp();
            WorldScale.Factor = 1f;
            if (_host?.Session?.World == null)
                return;
            var padBodyId = _host.Session.PadBodyId;
            SetHubFocus(padBodyId);
            CameraOriginInertial = DisplayScale.ResolveBodyInertial(padBodyId, _host.Session.World)
                                   + _host.Session.CurrentPadInertialPosition;
        }
        // #endregion

        [Header("Input")]
        public float rotateSpeed = 3f;
        public float zoomSpeed = 150f;

        [Tooltip("Keyboard look-around speed (degrees/sec) for arrow keys / WASD.")]
        public float moveSpeed = 60f;

        [Tooltip("Keyboard zoom speed (fraction of current orbit metres per second) for Page Up/Down.")]
        public float keyboardZoomSpeed = 2.5f;

        [Tooltip("Seconds for the M map/flight orbit lerp.")]
        public float mapLerpDuration = 0.6f;

        [Header("Double-click focus")]
        [Tooltip("Max seconds between clicks to count as a double-click.")]
        public float doubleClickMaxInterval = 0.35f;

        [Tooltip("Max screen-pixel drift between clicks to still count as a double-click.")]
        public float doubleClickMaxPixelDrift = 12f;

        [Tooltip("Max screen-pixel distance from the click for a focus target to count as hit.")]
        public float focusClickPixelTolerance = 40f;

        [Header("Camera Settings")]
        [Tooltip("Far clip — must clear the sun (~1.5e5 display units from a Kerbin-local origin).")]
        public float cameraFarClipPlane = 500000f;

        private float _lastLeftClickTime = -10f;
        private Vector2 _lastLeftClickPos;

        /// <summary>
        /// Minimum zoom in metres. On a body, stay outside the surface. On a craft, the attractor's
        /// radius must not be the floor — that sat above the 200 km orbit and blocked
        /// scroll-in (and the close-range scroll curve then made every notch a no-op).
        /// </summary>
        const float CraftMinZoomMetres = 5f;
        const float CraftNearClipMetres = 0.5f;
        const double OrbitMaxMetres = 1e12;

        /// <summary>
        /// Display-unit min zoom: metre floor × current Factor. Derived every read;
        /// zoom itself clamps <see cref="orbitMetres"/>.
        /// </summary>
        float MinDistance => (float)(OrbitMinMetres(NearbyBodyRadiusMetres()) * WorldScale.Factor);

        bool _mapView;
        bool _mapLerpActive;
        double _mapLerpFrom;
        double _mapLerpTo;
        float _mapLerpElapsed;
        float _factorLerpFrom = 1f;
        float _factorLerpTo = 1f;
        double? _savedOrbitMetres;
        int _savedVesselIndex = -1;

        /// <summary>Camera origin in sim inertial space. Read by DemoFreePlayHost each frame.</summary>
        public Vec3 CameraOriginInertial { get; private set; }

        /// <summary>
        /// Display radius of the focused body (Unity units). Computed from the body's real
        /// radius via <see cref="DisplayScale.ComputeDisplayRadius"/>. Returns 0 when no body
        /// is focused (follow-vessel mode) or the body has no known radius.
        /// </summary>
        public float FocusedBodyDisplayRadius
        {
            get
            {
                if (LodFocusBodyId < 0 || _host?.Session?.World == null)
                    return 0f;
                foreach (var b in _host.Session.World.Bodies)
                {
                    if (b.Id == LodFocusBodyId)
                    {
                        var r = (float)(b.EquatorialRadius ?? 0);
                        return r > 0 ? DisplayScale.ComputeDisplayRadius(r) : 0f;
                    }
                }
                return 0f;
            }
        }

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
            LodFocusBodyId = focusBodyId >= 0 ? focusBodyId : _lastBodyId;
            _camera = Camera.main;
            if (_camera != null)
                _camera.farClipPlane = cameraFarClipPlane;

            // Seed metres from the Inspector display default so the first frame
            // matches today's 28-unit view at the static 1e-6 Factor.
            if (WorldScale.Factor > 0f)
                orbitMetres = distance / WorldScale.Factor;

            // Factor must be written before BodyRenderer (−10). The look-at point
            // must be the posed craft, which Placeholder/PartVessel write at +10.
            // One DefaultExecutionOrder cannot be both, so a late rig applies the
            // camera transform after vessels (plan 013 close-up jitter).
            var rig = GetComponent<SolarSystemCameraLateRig>();
            if (rig == null)
                rig = gameObject.AddComponent<SolarSystemCameraLateRig>();
            rig.Bind(this);
        }

        void LateUpdate()
        {
            if (_host?.Session?.World == null) return;

            HandleInput();

            var nearbyRadiusMetres = NearbyBodyRadiusMetres();
            TickMapLerp();

            if (HubMode)
            {
                // Hub and flight are 1:1. Only M-key map view compresses the system.
                WorldScale.Factor = 1f;
            }
            else
            {
                if (!_mapLerpActive)
                    ClampOrbitMetres(nearbyRadiusMetres);

                if (_mapLerpActive)
                {
                    var duration = mapLerpDuration > 0f ? mapLerpDuration : 0.6f;
                    var t = Mathf.Clamp01(_mapLerpElapsed / duration);
                    WorldScale.Factor = Mathf.Lerp(_factorLerpFrom, _factorLerpTo, t);
                }
                else
                {
                    WorldScale.Factor = _mapView ? MapDisplayFactor : 1f;
                }

                distance = (float)(orbitMetres * WorldScale.Factor);
            }

            UpdateOrigin();
        }

        /// <summary>
        /// Called by <see cref="SolarSystemCameraLateRig"/> after vessel pose.
        /// At Factor ≈ 1 a landed craft is <c>TransformPoint</c> on a planet-scale
        /// mesh; looking at Unity 0 (sim origin) while the mesh swims in float32
        /// is the close-up jitter. Orbit the posed craft instead.
        /// </summary>
        internal void ApplyRigLate()
        {
            if (_host?.Session?.World == null) return;
            ApplyTransform(NearbyBodyRadiusMetres());
        }

        /// <summary>True while a right-drag that started off UI is held.</summary>
        private bool _orbitDragActive;

        private void HandleInput()
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;

            if (mouse != null)
            {
                // Right-click drag to orbit.
                // Suppress if a node drag or Δv-panel drag is in progress (map view only).
                var dragSuppressed = IsMapView && ManoeuvreDragInProgress();

                // The drag may only START off UI; once started it survives the pointer
                // crossing a panel, otherwise the view stalls mid-drag.
                if (mouse.rightButton.wasPressedThisFrame)
                    _orbitDragActive = UiInput.WorldClickAllowed();
                else if (!mouse.rightButton.isPressed)
                    _orbitDragActive = false;

                if (mouse.rightButton.isPressed && !dragSuppressed && _orbitDragActive)
                {
                    yaw += mouse.delta.x.ReadValue() * 0.1f * rotateSpeed;
                    pitch -= mouse.delta.y.ReadValue() * 0.1f * rotateSpeed;
                    pitch = Mathf.Clamp(pitch, -85f, 85f);
                }

                // Scroll to zoom. Fractional step on orbit metres so a notch is
                // the same in sim space regardless of this frame's Factor.
                var scroll = mouse.scroll.y.ReadValue();
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    // Body/system view: ~2% per tick, scaled down when already very close
                    // (heightmap work). Craft focus uses a flat fraction so close-in
                    // scroll does not die as display distance shrinks.
                    var stepFrac = HasCraftFocus
                        ? 0.12f
                        : 0.02f * Mathf.Clamp(distance, 0.01f, 10f) / 10f;
                    // Sign only: Input System wheel ticks are often ±120, and
                    // scroll * Sign(scroll) is |scroll| — both directions zoomed in.
                    ApplyZoomMultiplier(1.0 - stepFrac * Mathf.Sign(scroll));
                }

                // Double-click a body or the vessel to focus it directly.
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    var pos = mouse.position.ReadValue();
                    var now = Time.time;
                    if (now - _lastLeftClickTime <= doubleClickMaxInterval &&
                        (pos - _lastLeftClickPos).magnitude <= doubleClickMaxPixelDrift)
                    {
                        TryFocusAt(pos);
                        _lastLeftClickTime = -10f; // consumed — a third click starts a fresh pair
                    }
                    else
                    {
                        _lastLeftClickTime = now;
                        _lastLeftClickPos = pos;
                    }
                }
            }

            if (keyboard != null)
            {
                // Tab / Shift+Tab: bodies, then crafts, then none (plan 010 S3).
                // [ / ]: crafts only. Backspace: clear. 0: primary craft.
                if (keyboard[InputBindings.Camera.CycleFocus].wasPressedThisFrame)
                    CycleFocusAll(keyboard.shiftKey.isPressed ? -1 : +1);
                if (keyboard[InputBindings.Camera.CycleCraftNext].wasPressedThisFrame)
                    CycleFocusVessel(+1);
                if (keyboard[InputBindings.Camera.CycleCraftPrevious].wasPressedThisFrame)
                    CycleFocusVessel(-1);
                if (keyboard[InputBindings.Camera.ClearFocus].wasPressedThisFrame)
                    ClearFocus();
                if (keyboard[InputBindings.Camera.FocusPrimaryCraft].wasPressedThisFrame)
                    FocusVessel(0);
                // V: Surface / Orbit / Docking (plan 010 reserved this key).
                // Map view is always orbit framing — don't let V switch it mid-map.
                if (keyboard[InputBindings.Camera.CycleViewMode].wasPressedThisFrame && _host.Session != null && !_mapView)
                    _host.Session.CycleViewMode(keyboard.shiftKey.isPressed ? -1 : +1);

                // M: map / orbit framing lerp (plan 013). Do not touch V.
                if (keyboard[InputBindings.Camera.ToggleMap].wasPressedThisFrame && !HubMode)
                    ToggleMapView();

                // Look/zoom keys that collided with flight binds are gone (plan 010 S7).
                // Right-drag still orbits; scroll still zooms. Page Up/Down remain zoom.
                var zoomDir = 0f;
                if (keyboard[InputBindings.Camera.ZoomIn].isPressed) zoomDir -= 1f;
                if (keyboard[InputBindings.Camera.ZoomOut].isPressed) zoomDir += 1f;
                if (zoomDir != 0f)
                {
                    var rate = HasCraftFocus ? 1f : Mathf.Min(distance / 5f, 1f);
                    var factor = 1f + zoomDir * keyboardZoomSpeed * Time.deltaTime * rate;
                    ApplyZoomMultiplier(factor);
                }
            }
        }

        /// <summary>
        /// Finds whichever <see cref="FocusTarget"/>'s screen-projected position is closest to
        /// the click, within <see cref="focusClickPixelTolerance"/>, and switches focus to it
        /// — same effect as cycling with Tab/[/]. A 3D raycast against each
        /// target's collider would need the Moon (a handful of pixels across from the default
        /// view) to be hit almost exactly; comparing screen positions is forgiving regardless
        /// of how small or far away the target currently looks.
        /// </summary>
        private void TryFocusAt(Vector2 screenPos)
        {
            if (_camera == null) return;

            var targets = FindObjectsByType<FocusTarget>(FindObjectsSortMode.None);
            FocusTarget best = null;
            var bestSqrDist = float.MaxValue;

            foreach (var target in targets)
            {
                var screenPoint = _camera.WorldToScreenPoint(target.transform.position);
                if (screenPoint.z <= 0f) continue; // behind the camera

                var sqrDist = ((Vector2)screenPoint - screenPos).sqrMagnitude;
                if (sqrDist < bestSqrDist)
                {
                    bestSqrDist = sqrDist;
                    best = target;
                }
            }

            if (best != null && bestSqrDist <= focusClickPixelTolerance * focusClickPixelTolerance)
            {
                if (best.vesselIndex >= 0)
                    FocusVessel(best.vesselIndex);
                else
                    FocusBody(best.bodyId);
            }
        }

        /// <summary>
        /// Walk bodies, then crafts, then a none slot. direction: +1 next, -1 previous.
        /// </summary>
        private void CycleFocusAll(int direction)
        {
            var world = _host.Session?.World;
            if (world == null) return;

            var bodies = world.Bodies;
            var nBody = bodies.Count;
            var nCraft = world.Vessels.Count;
            var n = nBody + nCraft + 1; // last slot = no focus
            if (n <= 0) return;

            var current = CurrentFocusSlot(nBody, nCraft);
            var next = (current + direction) % n;
            if (next < 0) next += n;

            if (next < nBody)
                FocusBody(bodies[next].Id);
            else if (next < nBody + nCraft)
                FocusVessel(next - nBody);
            else
                ClearFocus();
        }

        /// <summary>Cycle crafts only (original [ / ] vessel switch).</summary>
        private void CycleFocusVessel(int direction)
        {
            var world = _host.Session?.World;
            if (world == null || world.Vessels.Count == 0) return;

            var n = world.Vessels.Count;
            var current = focusVesselIndex >= 0 ? focusVesselIndex : (direction > 0 ? -1 : 0);
            var next = (current + direction) % n;
            if (next < 0) next += n;
            FocusVessel(next);
        }

        private int CurrentFocusSlot(int nBody, int nCraft)
        {
            if (focusVesselIndex >= 0)
                return nBody + Mathf.Clamp(focusVesselIndex, 0, Mathf.Max(0, nCraft - 1));
            if (focusBodyId >= 0)
            {
                var bodies = _host.Session.World.Bodies;
                for (var i = 0; i < bodies.Count; i++)
                {
                    if (bodies[i].Id == focusBodyId)
                        return i;
                }
            }
            return nBody + nCraft; // none
        }

        private void FocusBody(int bodyId)
        {
            CancelMapLerp();
            // Remember the craft so M can return to it. Do not enter Surface view
            // or clamp onto the body's crust — we don't fly a planet without a vessel.
            if (focusVesselIndex >= 0)
            {
                _savedVesselIndex = focusVesselIndex;
                _savedOrbitMetres = orbitMetres;
            }
            focusVesselIndex = -1;
            focusBodyId = bodyId;
            if (bodyId >= 0)
                _lastBodyId = bodyId;

            var world = _host.Session?.World;
            var r = EquatorialRadiusMetres(world, bodyId);
            if (r > 0.0 && !_mapView)
                orbitMetres = CloseUpFactor.MapOrbitMetres(r);
        }

        public void FocusVessel(int index)
        {
            FocusVessel(index, keepOrbitDistance: false);
        }

        public const double PadLaunchOrbitMetres = 100.0;

        /// <summary>Flight 1:1 — do not zoom out past this (metres from focus).</summary>
        public const double FlightMaxOrbitMetres = 30_000.0;

        /// <summary>Map view — do not zoom in closer than this (metres from focus).</summary>
        public const double MapMinOrbitMetres = 700_000.0;

        /// <param name="keepOrbitDistance">
        /// When true, only switch focus — do not recompute <see cref="orbitMetres"/>.
        /// </param>
        public void FocusVessel(int index, bool keepOrbitDistance)
        {
            var world = _host.Session?.World;
            if (world == null || index < 0 || index >= world.Vessels.Count) return;
            CancelMapLerp();
            focusVesselIndex = index;
            focusBodyId = -1;
            if (keepOrbitDistance)
                return;

            var vessel = world.Vessels[index].Vessel;
            var inertial = SimPresentationAdapter.VesselInertialPosition(world, vessel);
            if (!world.BodyPositions.TryGetValue(vessel.DominantBodyId, out var bodyPos))
                return;

            var sepMetres = (inertial - bodyPos).Magnitude;
            if (sepMetres <= 0.0) return;

            var r = EquatorialRadiusMetres(world, vessel.DominantBodyId);
            // On the pad / surface, sepMetres is the body radius (~600 km). The old
            // 0.35×sep pull-in is for circular-orbit spawn; here it frames at ~210 km.
            // 100 m is below 2% of radius, so that path thought the camera was inside
            // the planet and yanked it back out.
            var altitude = r > 0.0 ? sepMetres - r : sepMetres;
            if (r > 0.0 && altitude < r * 0.05)
            {
                orbitMetres = PadLaunchOrbitMetres;
                distance = (float)(orbitMetres * WorldScale.Factor);
                return;
            }

            if (orbitMetres <= sepMetres && orbitMetres >= sepMetres * 0.02)
                return;

            var lo = CloseUpFactor.NearMetresDefault;
            var hi = r > 0.0 ? 2.0 * r : OrbitMaxMetres;
            orbitMetres = ClampMetres(sepMetres * 0.35, lo, hi);
        }

        /// <summary>Drop craft/body focus. Origin stays on the last body (not the vessel).</summary>
        public void ClearFocus()
        {
            CancelMapLerp();
            focusVesselIndex = -1;
            focusBodyId = -1;
        }

        private void UpdateOrigin()
        {
            var world = _host.Session.World;

            // #region 022a Hub mode: never track vessels or interpolated origins.
            // The origin must still be ASSIGNED, not merely left alone. Every other return
            // path in this method sets CameraOriginInertial; an early return that skips it
            // leaves the field at its default Vec3.Zero, and (0,0,0) is not "nowhere" — it is
            // the exact inertial position of the root body, the Sun. The symptom is the whole
            // scene rendering from inside the Sun with the home body a full orbital radius
            // away, which only becomes obvious on zooming out.
            //
            // The hub origin is the pad site itself, computed by resolving the home body's
            // inertial position and adding the pad's CURRENT inertial offset (the same inline
            // pad computation EnterSpaceCenterMode uses). CurrentPadInertialPosition (not
            // PadBodyFixedPosition) is the one that tracks the body's rotation, so the origin
            // stays on the pad as the body spins.
            if (HubMode)
            {
                var padBodyId = _host.Session.PadBodyId;
                CameraOriginInertial = DisplayScale.ResolveBodyInertial(padBodyId, world)
                                       + _host.Session.CurrentPadInertialPosition;
                LodFocusBodyId = padBodyId;
                _lastBodyId = padBodyId;
                return;
            }
            // #endregion

            // Prefer the interpolated snapshot Host.Update just built. Using the
            // post-step vessel while bodies are mixed (or last-frame origin while
            // the craft is current) is the 1× craft-jitter: camera looks at 0,
            // craft is drawn one step ahead.
            if (DisplayScale.InterpolatedOrigin.HasValue)
            {
                CameraOriginInertial = DisplayScale.InterpolatedOrigin.Value;
                if (focusVesselIndex >= 0 && focusVesselIndex < world.Vessels.Count)
                    LodFocusBodyId = world.Vessels[focusVesselIndex].Vessel.DominantBodyId;
                else
                {
                    var id = focusBodyId >= 0 ? focusBodyId : _lastBodyId;
                    LodFocusBodyId = id;
                    if (focusBodyId >= 0)
                        _lastBodyId = focusBodyId;
                }
                return;
            }

            if (focusVesselIndex >= 0 && focusVesselIndex < world.Vessels.Count)
            {
                var vessel = world.Vessels[focusVesselIndex].Vessel;
                CameraOriginInertial = SimPresentationAdapter.VesselInertialPosition(world, vessel);
                LodFocusBodyId = vessel.DominantBodyId;
                return;
            }

            var bodyId = focusBodyId >= 0 ? focusBodyId : _lastBodyId;
            if (bodyId >= 0 && world.BodyPositions.TryGetValue(bodyId, out var bodyPos))
            {
                CameraOriginInertial = bodyPos;
                LodFocusBodyId = bodyId;
                if (focusBodyId >= 0)
                    _lastBodyId = focusBodyId;
                return;
            }

            CameraOriginInertial = Vec3.Zero;
            LodFocusBodyId = bodyId;
        }

        private void ApplyTransform(double nearbyRadiusMetres)
        {
            if (_camera == null) return;

            // Position the actual Camera in Unity world relative to the origin. The origin
            // is at the sim inertial position; Unity renders camera-local, so the camera
            // sits at a local offset from the origin. This component lives on SimHost (for
            // DemoFreePlayHost access), so "this.transform" is SimHost, not the camera —
            // moving that instead would drag the whole scene (every body sphere and orbit
            // line, all parented under SimHost) around a stationary camera, which looks
            // identical for foreground objects but leaves the skybox — which only ever
            // depends on the camera's own rotation — frozen in place.
            Vector3 cameraUp;
            Vector3 offset;
            if (!TryDockingCameraOffset(out offset, out cameraUp))
            {
                cameraUp = Vector3.up;
                if (TryRadialCameraUp(out var radialUp))
                    cameraUp = radialUp;

                // Default orbit is built around world +Y. Map that sphere onto the
                // local radial so pad / suborbital views orbit "away from the ground"
                // instead of around inertial north. Identity when cameraUp is +Y.
                var basis = Quaternion.FromToRotation(Vector3.up, cameraUp);
                var rot = basis * Quaternion.Euler(pitch, yaw, 0f);
                offset = rot * new Vector3(0f, 0f, -distance);
            }

            // HubCameraOrbit drives Camera.main.transform directly in hub mode.
            // In non-hub mode, this component positions the camera normally.
            if (!HubMode)
            {
                var look = FocusedCraftDisplayPosition();
                _camera.transform.position = look + offset;
                _camera.transform.LookAt(look, cameraUp);
            }

            var far = cameraFarClipPlane;
            if (nearbyRadiusMetres > 0.0)
            {
                var grown = 2.2f * (float)nearbyRadiusMetres * WorldScale.Factor;
                if (grown > far) far = grown;
            }
            // Zoom-out at Factor 1/6000 puts the camera tens of millions of
            // display units away; keep the clip ahead of the frustum.
            var zoomFar = 3f * distance;
            if (zoomFar > far) far = zoomFar;

            // Hub mode: use fixed clip planes matching the removed surface mode's approach —
            // Surface mode works because it doesn't recalculate clips per frame. Static
            // values keep depth buffer sane while still allowing metre-scale visibility.
            if (HubMode)
            {
                _camera.nearClipPlane = 0.3f;
                _camera.farClipPlane = 20000f;
            }
            else
            {
                _camera.farClipPlane = far;

                // Body/system view keeps a 0.001 floor (1 km at Factor 1e-6). That floor
                // is also the craft MinDistance, so the vessel sat on the near plane and
                // vanished inside ~1000 m. Craft focus: near clip in metres, always
                // well inside the camera-to-origin gap. Meaningful once Factor rises.
                if (HasCraftFocus)
                {
                    var near = Mathf.Max(distance * 0.05f, CraftNearClipMetres * WorldScale.Factor);
                    _camera.nearClipPlane = Mathf.Min(near, distance * 0.25f);
                }
                else
                {
                    _camera.nearClipPlane = Mathf.Clamp(distance * 0.01f, 0.001f, 10f);
                }
            }
        }

        /// <summary>
        /// Radial-out from the attractor through the focused craft, in display
        /// space (Y↔Z already applied). False when focus is a body, the view is
        /// locked to Orbit/Docking, or Auto has already picked Orbit.
        /// <para>
        /// CORRECTION: was Surface-only, which excluded Rover — a grounded, wheeled vessel is just
        /// as much "standing on the ground" as a walking Surface-mode one, and every other place
        /// that branches on view mode (<c>FlightHud</c>'s altitude/speed labelling) already treats
        /// the two alike. Excluding Rover here left a rover launched straight onto the runway with
        /// the ORBIT camera instead — world-up rather than radial-out — since nothing else in this
        /// class gives Rover its own camera treatment.
        /// </para>
        /// </summary>
        bool TryRadialCameraUp(out Vector3 radialUp)
        {
            radialUp = Vector3.up;
            if (!HasCraftFocus)
                return false;

            var session = _host.Session;
            var world = session != null ? session.World : null;
            if (session == null || world == null)
                return false;
            if (_mapView)
                return false;
            if (session.EffectiveViewMode != FlightViewMode.Surface
                && session.EffectiveViewMode != FlightViewMode.Rover)
                return false;
            if (focusVesselIndex < 0 || focusVesselIndex >= world.Vessels.Count)
                return false;

            StateVector rel;
            BodyRecord body;
            var landed = false;
            if (focusVesselIndex == DemoFreePlaySession.PrimaryVesselIndex)
            {
                if (!session.TryGetPrimaryRelativeState(out rel, out body))
                    return false;
                landed = session.IsLanded || session.IsCrashed;
            }
            else
            {
                var vessel = world.Vessels[focusVesselIndex].Vessel;
                body = default;
                var found = false;
                foreach (var b in world.Bodies)
                {
                    if (b.Id != vessel.DominantBodyId) continue;
                    body = b;
                    found = true;
                    break;
                }
                if (!found) return false;
                rel = vessel.RelativeState(body.Mu);
            }

            // Locked Surface skips the Auto periapsis test; Auto already resolved
            // to Surface via EffectiveViewMode.
            if (session.ViewMode == FlightViewMode.Auto &&
                !SpaceBoundary.UseRadialCameraUp(body, rel, landed))
                return false;

            // Surface/rover display is ground-locked (bodies and vessels go through the body's inverse
            // rotation), so "up" must be taken in that frame too, or it drifts against the ground as
            // the planet turns (playtest 2026-09-29, visible under rails warp on the pad).
            var cache = new Dictionary<int, Vector3>(1);
            var bodyDisp = DisplayScale.GetBodyDisplayPosition(
                body.Id, world, CameraOriginInertial, cache, body.RotationAngleAt(session.UniversalTime));
            var fromBody = -bodyDisp;
            if (fromBody.sqrMagnitude < 1e-20f)
                return false;
            radialUp = fromBody.normalized;
            return true;
        }

        /// <summary>
        /// Docking view: sit behind the nose and look forward, craft-up as camera up.
        /// Only the primary vessel has a live attitude today.
        /// </summary>
        bool TryDockingCameraOffset(out Vector3 offset, out Vector3 cameraUp)
        {
            offset = Vector3.zero;
            cameraUp = Vector3.up;
            if (!HasCraftFocus)
                return false;
            var session = _host.Session;
            if (session == null || _mapView || session.EffectiveViewMode != FlightViewMode.Docking)
                return false;
            if (focusVesselIndex != DemoFreePlaySession.PrimaryVesselIndex)
                return false;

            var forward = SimToUnityDir(session.CurrentControls.Forward);
            var up = SimToUnityDir(session.CurrentControls.Up);
            if (forward.sqrMagnitude < 1e-12f)
                return false;
            if (up.sqrMagnitude < 1e-12f)
                up = Vector3.up;

            var basis = Quaternion.LookRotation(forward, up);
            offset = basis * Quaternion.Euler(pitch, yaw, 0f) * new Vector3(0f, 0f, -distance);
            cameraUp = up;
            return true;
        }

        static Vector3 SimToUnityDir(Vec3 v)
        {
            var u = new Vector3((float)v.X, (float)v.Z, (float)v.Y);
            return u.sqrMagnitude > 1e-12f ? u.normalized : Vector3.zero;
        }

        int NearbyBodyId()
        {
            var world = _host?.Session?.World;
            if (world != null && HasCraftFocus && focusVesselIndex < world.Vessels.Count)
                return world.Vessels[focusVesselIndex].Vessel.DominantBodyId;
            return focusBodyId >= 0 ? focusBodyId : _lastBodyId;
        }

        double NearbyBodyRadiusMetres()
        {
            var world = _host?.Session?.World;
            if (world == null) return 0.0;
            return EquatorialRadiusMetres(world, NearbyBodyId());
        }

        static double EquatorialRadiusMetres(Sim.World.World world, int bodyId)
        {
            if (world == null) return 0.0;
            foreach (var b in world.Bodies)
            {
                if (b.Id == bodyId)
                    return b.EquatorialRadius ?? 0.0;
            }
            return 0.0;
        }

        double OrbitMinMetres(double nearbyRadiusMetres)
        {
            if (_mapView)
                return MapMinOrbitMetres;
            if (HasCraftFocus)
                return CraftMinZoomMetres;
            // Body inspect: stay in orbit around the body, never 0.95×R (the crust).
            if (nearbyRadiusMetres > 0.0)
                return nearbyRadiusMetres * 1.2;
            return 1.0;
        }

        double OrbitMaxMetresForMode()
        {
            if (_mapView || !HasCraftFocus)
                return OrbitMaxMetres;
            return FlightMaxOrbitMetres;
        }

        void ClampOrbitMetres(double nearbyRadiusMetres)
        {
            var min = OrbitMinMetres(nearbyRadiusMetres);
            var max = OrbitMaxMetresForMode();
            if (double.IsNaN(orbitMetres) || double.IsInfinity(orbitMetres))
                orbitMetres = min;
            else
                orbitMetres = ClampMetres(orbitMetres, min, max);
        }

        void ApplyZoomMultiplier(double multiplier)
        {
            CancelMapLerp();
            orbitMetres *= multiplier;
        }

        public void ToggleMapView()
        {
            // Looking at a body with no craft: M returns to the active vessel,
            // not the body's surface and not a map of that body.
            if (!HasCraftFocus)
            {
                ReturnToActiveVessel();
                return;
            }

            if (!_mapView)
                EnterMapView();
            else
            {
                _mapView = false;
                var back = _savedOrbitMetres ?? PadLaunchOrbitMetres;
                _savedOrbitMetres = null;
                StartMapLerp(back, 1f);
            }
        }

        /// <summary>
        /// Enter map view over the current focus, matching the <see cref="ToggleMapView"/>
        /// entering branch exactly (same saves, same lerp). Used by the tracking-station
        /// click path (plan 037) — same framing as pressing M in flight, without the toggle.
        /// </summary>
        internal void EnterMapView()
        {
            if (!HasCraftFocus)
                return;
            var r = NearbyBodyRadiusMetres();
            _mapView = true;
            _savedOrbitMetres = orbitMetres;
            _savedVesselIndex = focusVesselIndex;
            StartMapLerp(CloseUpFactor.MapOrbitMetres(r), MapDisplayFactor);
        }

        void ReturnToActiveVessel()
        {
            var world = _host.Session?.World;
            if (world == null || world.Vessels.Count == 0)
                return;

            var idx = _savedVesselIndex;
            if (idx < 0 || idx >= world.Vessels.Count)
                idx = DemoFreePlaySession.PrimaryVesselIndex;
            if (idx < 0 || idx >= world.Vessels.Count)
                idx = 0;

            _mapView = false;
            CancelMapLerp();
            WorldScale.Factor = 1f;
            orbitMetres = _savedOrbitMetres ?? PadLaunchOrbitMetres;
            distance = (float)(orbitMetres * WorldScale.Factor);
            _savedOrbitMetres = null;
            _savedVesselIndex = -1;
            FocusVessel(idx, keepOrbitDistance: true);
        }

        void StartMapLerp(double toMetres, float factorTo)
        {
            var r = NearbyBodyRadiusMetres();
            _mapLerpFrom = orbitMetres;
            _mapLerpTo = ClampMetres(toMetres, OrbitMinMetres(r), OrbitMaxMetresForMode());
            _factorLerpFrom = WorldScale.Factor;
            _factorLerpTo = factorTo;
            _mapLerpElapsed = 0f;
            _mapLerpActive = true;
        }

        void TickMapLerp()
        {
            if (!_mapLerpActive) return;

            var duration = mapLerpDuration > 0f ? mapLerpDuration : 0.6f;
            _mapLerpElapsed += Time.deltaTime;
            var t = _mapLerpElapsed / duration;
            if (t >= 1f)
            {
                orbitMetres = _mapLerpTo;
                _mapLerpActive = false;
            }
            else
            {
                orbitMetres = _mapLerpFrom + (_mapLerpTo - _mapLerpFrom) * t;
            }
        }

        void CancelMapLerp()
        {
            _mapLerpActive = false;
        }

        /// <summary>Leave map compression when returning to 1:1 flight from the hub.</summary>
        // Cached manoeuvre collaborators. Resolved lazily and re-attempted while still null,
        // mirroring PlacementController.PreviewRenderer: MonoBehaviour Start order across scene
        // objects is unspecified, so the first successful lookup wins regardless of ordering.
        // Cached rather than looked up per frame — FindFirstObjectByType scans the scene, and
        // this runs in Update.
        private ManoeuvreNodeInteraction _nodeInteraction;
        private ManoeuvreDeltaVPanel _deltaVPanel;

        /// <summary>
        /// True while the player is dragging a manoeuvre node or a Δv control, during which the
        /// map camera must hold still rather than orbiting under the gesture.
        /// </summary>
        private bool ManoeuvreDragInProgress()
        {
            if (_nodeInteraction == null)
                _nodeInteraction = FindFirstObjectByType<ManoeuvreNodeInteraction>();
            if (_deltaVPanel == null)
                _deltaVPanel = FindFirstObjectByType<ManoeuvreDeltaVPanel>();

            return (_nodeInteraction != null && _nodeInteraction.IsDragging)
                || (_deltaVPanel != null && _deltaVPanel.IsDragging);
        }

        internal void CancelMapViewForFlight()
        {
            _mapView = false;
            CancelMapLerp();
            WorldScale.Factor = 1f;
        }

        static double ClampMetres(double value, double a, double b)
        {
            var lo = a <= b ? a : b;
            var hi = a <= b ? b : a;
            if (value < lo) return lo;
            if (value > hi) return hi;
            return value;
        }

        /// <summary>
        /// World position of the focused craft after this frame's pose. Zero when
        /// focus is a body, or the vessel has not been posed yet (first frame).
        /// </summary>
        Vector3 FocusedCraftDisplayPosition()
        {
            if (!HasCraftFocus)
                return Vector3.zero;

            var targets = FindObjectsByType<FocusTarget>(FindObjectsSortMode.None);
            for (var i = 0; i < targets.Length; i++)
            {
                var t = targets[i];
                if (t == null || t.vesselIndex != focusVesselIndex)
                    continue;
                if (!t.gameObject.activeInHierarchy)
                    continue;
                // The craft's focus point is a child of the vessel root, offset by the part-layout
                // centre in raw metres. The root's own position is already in display units
                // (scaled by WorldScale.Factor), so at map zoom (Factor 1e-6) an unscaled offset of
                // a metre or two becomes thousands of kilometres and the camera pivots in empty
                // space away from the craft. Scale the offset the same way as everything else.
                var parent = t.transform.parent;
                if (parent == null)
                    return t.transform.position;
                var rootPos = parent.position;
                return rootPos + (t.transform.position - rootPos) * WorldScale.Factor;
            }
            return Vector3.zero;
        }
    }
}
