using UnityEngine;
using UnityEngine.InputSystem;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Free-flying solar system camera with body focus selection.
    /// Orbits around a focused body, with adaptive speed based on distance.
    /// Controls: right-click-drag or WASD/arrow keys to aim, scroll or Q/E/PageUp/PageDown
    /// to zoom, Tab/[/] to cycle focus bodies, 0 to follow the vessel, double-click a body
    /// or the vessel to focus it directly.
    /// Exposes <see cref="CameraOriginInertial"/> for the presentation adapter.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class SolarSystemCamera : MonoBehaviour
    {
        private DemoFreePlayHost _host;
        private Camera _camera;

        [Header("Orbit")]
        [Tooltip("Distance from focus body (in display units).")]
        public float distance = 28f;

        [Tooltip("Pitch angle (degrees).")]
        public float pitch = 20f;

        [Tooltip("Yaw angle (degrees).")]
        public float yaw = 0f;

        [Header("Focus")]
        [Tooltip("Body id to focus on. -1 = follow primary vessel (default camera behaviour).")]
        public int focusBodyId = -1;

        [Header("Input")]
        public float rotateSpeed = 3f;
        public float zoomSpeed = 150f;

        [Tooltip("Keyboard look-around speed (degrees/sec) for arrow keys / WASD.")]
        public float moveSpeed = 60f;

        [Tooltip("Keyboard zoom speed (fraction of current distance per second) for Page Up/Down or Q/E.")]
        public float keyboardZoomSpeed = 2.5f;

        [Header("Double-click focus")]
        [Tooltip("Max seconds between clicks to count as a double-click.")]
        public float doubleClickMaxInterval = 0.35f;

        [Tooltip("Max screen-pixel drift between clicks to still count as a double-click.")]
        public float doubleClickMaxPixelDrift = 12f;

        [Tooltip("Max screen-pixel distance from the click for a focus target to count as hit.")]
        public float focusClickPixelTolerance = 40f;

        [Header("Camera Settings")]
        [Tooltip("Far clip plane — planets beyond this distance won't render. Set high (1e5+) for full solar system view.")]
        public float cameraFarClipPlane = 100000f;
    
        private float _lastLeftClickTime = -10f;
        private Vector2 _lastLeftClickPos;

        /// <summary>Minimum zoom distance — clamped to the focused body's display radius so you can't go below the surface.</summary>
        float MinDistance => Mathf.Max(FocusedBodyDisplayRadius * 0.95f, 0.001f);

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
                if (focusBodyId < 0 || _host?.Session?.World == null)
                    return 0f;
                foreach (var b in _host.Session.World.Bodies)
                {
                    if (b.Id == focusBodyId)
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
            _camera = Camera.main;
            if (_camera != null)
                _camera.farClipPlane = cameraFarClipPlane;
        }

        void LateUpdate()
        {
            if (_host?.Session?.World == null) return;

            HandleInput();
            UpdateOrigin();
            ApplyTransform();
        }

        private void HandleInput()
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (mouse == null) return;

            // Right-click drag to orbit.
            if (mouse.rightButton.isPressed)
            {
                yaw += mouse.delta.x.ReadValue() * 0.1f * rotateSpeed;
                pitch -= mouse.delta.y.ReadValue() * 0.1f * rotateSpeed;
                pitch = Mathf.Clamp(pitch, -85f, 85f);
            }

            // Scroll to zoom. Uses fractional step relative to distance so that
            // fine-grained scrolling works down to millimetre-scale offsets.
            var scroll = mouse.scroll.y.ReadValue();
            if (Mathf.Abs(scroll) > 0.01f)
            {
                // Fractional change: always ~2% per scroll tick, scaled down at extreme range
                // for sub-millimetre precision during heightmap work.
                var stepFrac = 0.02f * Mathf.Clamp(distance, 0.01f, 10f) / 10f;
                distance *= 1f - stepFrac * scroll * Mathf.Sign(scroll);
                distance = Mathf.Clamp(distance, MinDistance, 1e6f);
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

            if (keyboard != null)
            {
                // Tab/Shift+Tab or [/] to cycle through bodies.
                if (keyboard.tabKey.wasPressedThisFrame || keyboard.rightBracketKey.wasPressedThisFrame)
                    CycleFocusBody(+1);
                if (keyboard.tabKey.wasPressedThisFrame && keyboard.shiftKey.isPressed || keyboard.leftBracketKey.wasPressedThisFrame)
                    CycleFocusBody(-1);
                if (keyboard.digit0Key.wasPressedThisFrame) focusBodyId = -1; // 0 = follow vessel

                // WASD / arrow keys to aim, as a keyboard alternative to right-click-drag.
                var lookX = 0f;
                var lookY = 0f;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) lookX -= 1f;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) lookX += 1f;
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) lookY += 1f;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) lookY -= 1f;
                if (lookX != 0f || lookY != 0f)
                {
                    yaw += lookX * moveSpeed * Time.deltaTime;
                    pitch += lookY * moveSpeed * Time.deltaTime;
                    pitch = Mathf.Clamp(pitch, -85f, 85f);
                }

                // Q/E or Page Up/Down to zoom, as a keyboard alternative to scroll.
                var zoomDir = 0f;
                if (keyboard.eKey.isPressed || keyboard.pageUpKey.isPressed) zoomDir -= 1f;
                if (keyboard.qKey.isPressed || keyboard.pageDownKey.isPressed) zoomDir += 1f;
                if (zoomDir != 0f)
                {
                    // Fractional zoom — scaled down aggressively at very close range so
                    // surface-heightmap detail work gets sub-millimetre precision.
                    var rate = Mathf.Min(distance / 5f, 1f);
                    var factor = 1f + zoomDir * keyboardZoomSpeed * Time.deltaTime * rate;
                    distance *= factor;
                    distance = Mathf.Clamp(distance, MinDistance, 1e6f);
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
                focusBodyId = best.bodyId;
        }

        /// <summary>
        /// Cycle focus to the next/previous body in the world's body list.
        /// direction: +1 for next, -1 for previous.
        /// </summary>
        private void CycleFocusBody(int direction)
        {
            var world = _host.Session?.World;
            if (world == null) return;

            var bodies = world.Bodies;
            if (bodies.Count == 0) return;

            // Find current index
            int currentIndex = -1;
            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i].Id == focusBodyId)
                {
                    currentIndex = i;
                    break;
                }
            }

            // Calculate next index
            int nextIndex;
            if (currentIndex < 0)
            {
                // No current focus, start at beginning or end
                nextIndex = direction > 0 ? 0 : bodies.Count - 1;
            }
            else
            {
                nextIndex = (currentIndex + direction + bodies.Count) % bodies.Count;
            }

            focusBodyId = bodies[nextIndex].Id;
        }

        private void UpdateOrigin()
        {
            var world = _host.Session.World;

            if (focusBodyId >= 0 && world.BodyPositions.TryGetValue(focusBodyId, out var bodyPos))
            {
                CameraOriginInertial = bodyPos;
            }
            else
            {
                // Follow primary vessel (default).
                CameraOriginInertial = SimPresentationAdapter.ResolvePrimaryVesselOrigin(world);
            }
        }

        private void ApplyTransform()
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
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            var offset = rot * new Vector3(0f, 0f, -distance);

            _camera.transform.position = offset;
            _camera.transform.LookAt(Vector3.zero);

            // Scale near clip with distance so close-up views don't clip the surface.
            _camera.nearClipPlane = Mathf.Clamp(distance * 0.01f, 0.001f, 10f);
        }
    }
}
