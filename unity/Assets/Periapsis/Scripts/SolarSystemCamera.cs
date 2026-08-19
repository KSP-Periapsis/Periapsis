using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;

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
    /// M lerps to map / orbit framing and back. V is camera-up (do not bind here).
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
        public float distance = 28f;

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

        /// <summary>True when Factor is at the distant / map end of the slider.</summary>
        public bool IsMapView => CloseUpFactor.IsMapScale(WorldScale.Factor);

        /// <summary>Scene camera this rig drives. Body span-cull reads the far clip.</summary>
        public Camera UnityCamera => _camera;

        /// <summary>Body used for LOD tiers when a craft is focused (its dominant attractor).</summary>
        public int LodFocusBodyId { get; private set; } = -1;

        int _lastBodyId = 1;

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

        bool _mapLerpActive;
        double _mapLerpFrom;
        double _mapLerpTo;
        float _mapLerpElapsed;
        double? _savedOrbitMetres;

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
            ClampOrbitMetres(nearbyRadiusMetres);

            WorldScale.Factor = (float)CloseUpFactor.Compute(
                orbitMetres, HasCraftFocus, nearbyRadiusMetres);
            distance = (float)(orbitMetres * WorldScale.Factor);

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

        private void HandleInput()
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;

            if (mouse != null)
            {
                // Right-click drag to orbit.
                if (mouse.rightButton.isPressed)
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
                if (keyboard.tabKey.wasPressedThisFrame)
                    CycleFocusAll(keyboard.shiftKey.isPressed ? -1 : +1);
                if (keyboard.rightBracketKey.wasPressedThisFrame)
                    CycleFocusVessel(+1);
                if (keyboard.leftBracketKey.wasPressedThisFrame)
                    CycleFocusVessel(-1);
                if (keyboard.backspaceKey.wasPressedThisFrame)
                    ClearFocus();
                if (keyboard.digit0Key.wasPressedThisFrame)
                    FocusVessel(0);
                // V: Surface / Orbit / Docking (plan 010 reserved this key).
                if (keyboard.vKey.wasPressedThisFrame && _host.Session != null)
                    _host.Session.CycleViewMode(keyboard.shiftKey.isPressed ? -1 : +1);

                // M: map / orbit framing lerp (plan 013). Do not touch V.
                if (keyboard.mKey.wasPressedThisFrame)
                    ToggleMapView();

                // Look/zoom keys that collided with flight binds are gone (plan 010 S7).
                // Right-drag still orbits; scroll still zooms. Page Up/Down remain zoom.
                var zoomDir = 0f;
                if (keyboard.pageUpKey.isPressed) zoomDir -= 1f;
                if (keyboard.pageDownKey.isPressed) zoomDir += 1f;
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
            focusVesselIndex = -1;
            focusBodyId = bodyId;
            if (bodyId >= 0)
                _lastBodyId = bodyId;
        }

        private void FocusVessel(int index)
        {
            var world = _host.Session?.World;
            if (world == null || index < 0 || index >= world.Vessels.Count) return;
            CancelMapLerp();
            focusVesselIndex = index;
            focusBodyId = -1;

            // Spawn is circular orbit (R + altitude), not the planet centre. Pull the
            // camera in so system-view metres do not keep Factor (and S5) large enough
            // to swallow the craft. Compare and clamp in inertial metres.
            var vessel = world.Vessels[index].Vessel;
            var inertial = SimPresentationAdapter.VesselInertialPosition(world, vessel);
            if (!world.BodyPositions.TryGetValue(vessel.DominantBodyId, out var bodyPos))
                return;

            var sepMetres = (inertial - bodyPos).Magnitude;
            if (sepMetres <= 0.0) return;
            if (orbitMetres <= sepMetres && orbitMetres >= sepMetres * 0.02)
                return;

            var r = EquatorialRadiusMetres(world, vessel.DominantBodyId);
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

            var look = FocusedCraftDisplayPosition();
            _camera.transform.position = look + offset;
            _camera.transform.LookAt(look, cameraUp);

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

        /// <summary>
        /// Radial-out from the attractor through the focused craft, in display
        /// space (Y↔Z already applied). False when focus is a body, the view is
        /// locked to Orbit/Docking, or Auto has already picked Orbit.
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
            if (session.EffectiveViewMode != FlightViewMode.Surface)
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

            var cache = new Dictionary<int, Vector3>(1);
            var bodyDisp = DisplayScale.GetBodyDisplayPosition(
                body.Id, world, CameraOriginInertial, cache);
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
            if (session == null || session.EffectiveViewMode != FlightViewMode.Docking)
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
            if (HasCraftFocus)
                return CraftMinZoomMetres;
            if (nearbyRadiusMetres > 0.0)
                return System.Math.Max(nearbyRadiusMetres * 0.95, 1.0);
            return 1.0;
        }

        void ClampOrbitMetres(double nearbyRadiusMetres)
        {
            var min = OrbitMinMetres(nearbyRadiusMetres);
            if (double.IsNaN(orbitMetres) || double.IsInfinity(orbitMetres))
                orbitMetres = min;
            else
                orbitMetres = ClampMetres(orbitMetres, min, OrbitMaxMetres);
        }

        void ApplyZoomMultiplier(double multiplier)
        {
            CancelMapLerp();
            orbitMetres *= multiplier;
        }

        void ToggleMapView()
        {
            var r = NearbyBodyRadiusMetres();
            if (CloseUpFactor.IsCraftScaleHalf(orbitMetres, r))
            {
                _savedOrbitMetres = orbitMetres;
                StartMapLerp(CloseUpFactor.MapOrbitMetres(r));
            }
            else if (_savedOrbitMetres.HasValue)
            {
                StartMapLerp(_savedOrbitMetres.Value);
            }
            else if (HasCraftFocus)
            {
                StartMapLerp(CloseUpFactor.NearMetresDefault);
            }
        }

        void StartMapLerp(double to)
        {
            var r = NearbyBodyRadiusMetres();
            _mapLerpFrom = orbitMetres;
            _mapLerpTo = ClampMetres(to, OrbitMinMetres(r), OrbitMaxMetres);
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
                return t.transform.position;
            }
            return Vector3.zero;
        }
    }
}
