// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using UnityEngine;
using UnityEngine.InputSystem;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// The on-foot character (plan 007 §4): a <see cref="CharacterController"/> capsule that falls under
    /// the same point-mass gravity the sim uses for vessels, rests on the generated terrain collider, and
    /// walks in the tangent plane with its up axis following the local surface normal rather than world
    /// <c>+Y</c>. Spawned and owned by <see cref="SurfaceModeController"/>, which calls
    /// <see cref="Initialize"/> immediately after <c>AddComponent</c>.
    ///
    /// <b>Everything at runtime is plain Unity vector math.</b> Latitude/longitude appears exactly once
    /// in this feature — at spawn, in <see cref="SurfaceModeController"/> — and never here. The local
    /// vertical is <c>(transform.position − groundMeshTransform.position).normalized</c>, because the
    /// ground mesh's transform position <i>is</i> the body centre in this same Unity-world space; and
    /// gravity comes back from <see cref="SurfaceQuery.GravityAcceleration"/> as a vector that already
    /// points from the character toward that centre once swapped into Unity axes, so it needs no
    /// decomposition against "up" either. Avoiding a second lat/lon path is deliberate: the mesh is
    /// generated on <see cref="Periapsis.Data.Geometry.Quadsphere"/>'s own Y-up convention while the sim
    /// physics uses <see cref="Periapsis.Sim.Frames.BodyFixedFrame"/>'s Z-up one (see
    /// <see cref="SurfaceModeController"/>'s remarks), and any runtime conversion would have to pick one
    /// and be wrong against the other.
    ///
    /// <b>Movement speed, jump speed and turn rate are tuning constants, not decoded values.</b> There is
    /// nothing to decode here — this is original gameplay feel, the same status docs/10 §1.6 already
    /// gives every UI/control decision in this project.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class SurfaceCharacter : MonoBehaviour
    {
        [Header("Movement")]
        [Tooltip("Walking speed in metres/second, in the tangent plane.")]
        public float moveSpeed = 5f;

        [Tooltip("How fast the character turns to face its movement direction, degrees/second.")]
        public float turnSpeedDegreesPerSecond = 540f;

        [Tooltip("Upward speed added on jump, metres/second. Peak height is roughly v²/2g, so this is " +
                 "body-dependent by construction — the same 5 m/s clears ~1.3 m on the home body and " +
                 "much more on a small moon, which is the point of driving the fall from " +
                 "SurfaceQuery.GravityAcceleration rather than a hardcoded constant.")]
        public float jumpSpeed = 5f;

        [Tooltip("Small downward speed held while grounded so CharacterController.isGrounded stays " +
                 "true across frames instead of flickering. Standard CharacterController idiom — kept " +
                 "small deliberately (see FixedUpdate's remarks on why a larger value visibly ate into " +
                 "horizontal movement on this project's coarse, faceted terrain collider).")]
        public float groundStickSpeed = 0.3f;

        [Tooltip("Terrain slopes at or below this angle (degrees, measured against the local vertical " +
                 "— i.e. how far the actual ground surface tilts relative to \"straight down to the " +
                 "body centre\") have full grip: gravity's downhill component is cancelled each step, " +
                 "as if standing in boots rather than on ice. Above this angle the character slides. " +
                 "Distinct from CharacterController.slopeLimit (set on spawn in " +
                 "SurfaceModeController, 55°), which governs whether the controller can climb a slope " +
                 "at all — this one governs whether it stays put while standing still on one.")]
        public float grippedSlopeLimitDegrees = 45f;

        private CharacterController _controller;
        private Transform _groundMeshTransform;
        private Transform _cameraTransform;
        private BodyRecord _body;
        private Vec3 _originBodyFixed;
        private bool _initialized;

        /// <summary>Velocity due to gravity/jumping, Unity world space. Horizontal input is not stored here.</summary>
        private Vector3 _fallVelocity;

        /// <summary>
        /// Surface normal from the most recent <see cref="CharacterController"/> collision, used as the
        /// "grip" reference plane. Populated by <see cref="OnControllerColliderHit"/> — reusing the
        /// collision detection <see cref="CharacterController"/> is already doing every step, rather
        /// than a second raycast, to find out which way the ground actually tilts. Null before the
        /// first collision (spawn places the character already touching the ground, so this fills in
        /// almost immediately); falls back to the planetary <c>up</c> until then, which reads as "flat."
        /// </summary>
        private Vector3? _lastGroundNormal;

        // Input is sampled in Update (where wasPressedThisFrame is meaningful — FixedUpdate can run
        // zero or several times per input frame) and consumed in FixedUpdate.
        private Vector2 _moveInput;
        private bool _jumpQueued;

        /// <summary>Current local vertical, Unity world space. Exposed for the follow camera.</summary>
        public Vector3 LocalUp { get; private set; } = Vector3.up;

        /// <summary>
        /// Wire up everything the character would otherwise have to re-discover.
        /// </summary>
        /// <param name="body">The body being stood on — supplies μ for gravity.</param>
        /// <param name="originBodyFixed">Sim-space body-fixed position that the Unity origin represents,
        /// fixed for the whole Surface-mode session.</param>
        /// <param name="groundMeshTransform">The ground mesh's transform; its position is the body
        /// centre in Unity-world space.</param>
        public void Initialize(BodyRecord body, Vec3 originBodyFixed, Transform groundMeshTransform)
        {
            _body = body;
            _originBodyFixed = originBodyFixed;
            _groundMeshTransform = groundMeshTransform;
            _controller = GetComponent<CharacterController>();
            LocalUp = ComputeLocalUp();
            _fallVelocity = Vector3.zero;
            _initialized = _controller != null && _groundMeshTransform != null && body.Mu > 0;

            if (!_initialized)
                Debug.LogWarning("[Periapsis] SurfaceCharacter.Initialize: incomplete setup, staying inert.");
        }

        void Update()
        {
            if (!_initialized) return;

            var keyboard = Keyboard.current;
            if (keyboard == null)
            {
                _moveInput = Vector2.zero;
                return;
            }

            // Move/strafe come from the eva.* bindings (WASD by default), with no arrow-key alias.
            // SolarSystemCamera is disabled while Surface mode is active (SurfaceModeController does
            // that), so none of its camera bindings can conflict here — and it has had no WASD/arrow
            // aim keys of its own since plan 010 S7 anyway. Leaving the arrows unbound also keeps a
            // future "look around" binding available.
            var x = 0f;
            var y = 0f;
            if (keyboard[InputBindings.Eva.StrafeLeft].isPressed) x -= 1f;
            if (keyboard[InputBindings.Eva.StrafeRight].isPressed) x += 1f;
            if (keyboard[InputBindings.Eva.MoveForward].isPressed) y += 1f;
            if (keyboard[InputBindings.Eva.MoveBack].isPressed) y -= 1f;
            _moveInput = new Vector2(x, y);

            if (keyboard[InputBindings.Eva.Jump].wasPressedThisFrame)
                _jumpQueued = true;
        }

        void FixedUpdate()
        {
            if (!_initialized) return;

            var dt = Time.fixedDeltaTime;
            var up = ComputeLocalUp();
            LocalUp = up;

            // --- Orientation -------------------------------------------------------------------
            // Rotate the up axis onto the surface normal without touching yaw. Applied incrementally
            // (the delta rotation between the current and desired up), which is the standard planetary
            // character technique: it carries the existing facing along the sphere rather than
            // rebuilding the rotation from scratch and losing it.
            transform.rotation = Quaternion.FromToRotation(transform.up, up) * transform.rotation;

            // --- Gravity -----------------------------------------------------------------------
            // The character's current sim-space body-fixed position is the session origin plus its own
            // Unity displacement, swapped back to Z-up. Recomputed here rather than tracked
            // incrementally so it can never drift away from where the CharacterController actually is.
            var currentBodyFixed = _originBodyFixed + SurfaceModeController.UnityToSim(transform.position);
            var gravityUnity = SurfaceModeController.SimToUnity(
                SurfaceQuery.GravityAcceleration(_body, currentBodyFixed));

            if (_controller.isGrounded)
            {
                // Cancel accumulated fall speed while resting, then hold a small downward bias so
                // isGrounded does not flicker off on the next step and re-start the accumulation.
                if (Vector3.Dot(_fallVelocity, up) < 0f)
                    _fallVelocity = up * -groundStickSpeed;

                if (_jumpQueued)
                    _fallVelocity = up * jumpSpeed;
            }

            _jumpQueued = false;
            _fallVelocity += gravityUnity * dt;

            // --- Grip --------------------------------------------------------------------------
            // Cancel the downhill (tangential-to-ground) component of _fallVelocity when the actual
            // terrain slope is within grippedSlopeLimitDegrees. Without this, ANY non-flat facet slides
            // the character continuously: CharacterController's own collision response redirects a
            // blocked downward push along whatever surface it lands on, so even a shallow incline
            // produces a small but constant downhill drift under the ground-stick bias above, and it
            // never decays because nothing was ever counteracting it. Grip is measured against the
            // actual collision normal (which can differ noticeably from the planetary up on this
            // faceted terrain — that difference IS the slope), not against slopeLimit, which only
            // gates whether the controller can climb a slope, not whether it stays put on one.
            if (_controller.isGrounded)
            {
                var groundNormal = _lastGroundNormal ?? up;
                var slopeAngle = Vector3.Angle(groundNormal, up);
                if (slopeAngle <= grippedSlopeLimitDegrees)
                    _fallVelocity = Vector3.Project(_fallVelocity, groundNormal);
            }

            // --- Horizontal movement -----------------------------------------------------------
            var move = ComputeTangentialMove(up);

            if (move.sqrMagnitude > 1e-6f)
            {
                // Re-derive facing from the movement direction each step rather than integrating a
                // yaw angle. LookRotation(move, up) is already orthonormalised against the current
                // surface normal, so turning while walking works and no drift accumulates as the
                // tangent plane rotates underneath the character.
                var desired = Quaternion.LookRotation(move, up);
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation, desired, turnSpeedDegreesPerSecond * dt);
            }

            // Two separate Move() calls, not one combined vector. CharacterController.Move() resolves
            // its ENTIRE input vector as a single collide-and-slide budget, so folding the vertical
            // ground-stick/gravity term in with the horizontal walk direction lets the vertical
            // component's collision response (pressing into a coarse, several-kilometre-per-facet
            // terrain collider) eat into the horizontal distance actually achieved in that same call —
            // observed as "turning works, translating doesn't" on this terrain's low subdivision
            // count. This is a known CharacterController interaction (not specific to Quadsphere's
            // mesh), and separating the two axes into independent Move() calls is the standard fix:
            // each axis gets its own full collision-resolution budget instead of sharing one.
            _controller.Move(move * moveSpeed * dt);
            _controller.Move(_fallVelocity * dt);
        }

        /// <summary>
        /// Unity calls this once per collider <see cref="CharacterController"/> resolves contact with
        /// during the most recent <c>Move()</c> call, on whichever <c>Move()</c> call it happened
        /// during — so this can fire mid-<see cref="FixedUpdate"/>, between the two calls above. That's
        /// fine: it always reflects the freshest contact by the time the NEXT FixedUpdate reads
        /// <see cref="_lastGroundNormal"/> for the grip check.
        /// </summary>
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            _lastGroundNormal = hit.normal;
        }

        /// <summary>
        /// The local vertical: the direction from the body centre (the ground mesh's own transform
        /// position) to the character. Plain subtraction — see the class remarks on why this is not a
        /// spherical-coordinate computation.
        /// </summary>
        private Vector3 ComputeLocalUp()
        {
            if (_groundMeshTransform == null)
                return Vector3.up;

            var radial = transform.position - _groundMeshTransform.position;
            return radial.sqrMagnitude > 1e-6f ? radial.normalized : Vector3.up;
        }

        /// <summary>
        /// WASD in the tangent plane, relative to where the camera is looking. The camera's forward/right
        /// are projected onto the plane perpendicular to <paramref name="up"/> and renormalised, so
        /// "forward" means "along the ground where I am standing" rather than "along world Z".
        /// </summary>
        private Vector3 ComputeTangentialMove(Vector3 up)
        {
            if (_moveInput.sqrMagnitude < 1e-6f)
                return Vector3.zero;

            if (_cameraTransform == null)
            {
                var mainCamera = Camera.main;
                if (mainCamera != null)
                    _cameraTransform = mainCamera.transform;
            }

            Vector3 forward;
            if (_cameraTransform != null)
            {
                forward = Vector3.ProjectOnPlane(_cameraTransform.forward, up);
                // Looking straight down/up leaves no tangential component of forward; the camera's own
                // up axis is then the meaningful horizontal direction.
                if (forward.sqrMagnitude < 1e-6f)
                    forward = Vector3.ProjectOnPlane(_cameraTransform.up, up);
            }
            else
            {
                forward = Vector3.ProjectOnPlane(transform.forward, up);
            }

            if (forward.sqrMagnitude < 1e-6f)
                return Vector3.zero;

            forward.Normalize();
            // Unity is left-handed with the convention right = up × forward.
            var right = Vector3.Cross(up, forward);

            var move = forward * _moveInput.y + right * _moveInput.x;
            return move.sqrMagnitude > 1f ? move.normalized : move;
        }
    }
}
