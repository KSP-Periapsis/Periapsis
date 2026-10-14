// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using UnityEngine;
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// A small, true-scale (Factor 1) terrain patch with a real <see cref="MeshCollider"/>, built and
    /// recentred around the active grounded-and-wheeled vessel — a contact oracle for wheel raycasts
    /// (plan 039d), never a <see cref="Rigidbody"/> host and never a general flight-physics floor.
    ///
    /// <b>Why this exists at all, and why it is not a repurposing of the existing flight terrain.</b>
    /// <see cref="BodyRenderer"/>'s close-range patches (plan 014) are render-only geometry that
    /// rescales continuously under <see cref="Periapsis.Sim.Presentation.CloseUpFactor"/> as the
    /// camera zooms, at a display-only <c>baseRadius</c> — not usable for physics as-is. This patch is
    /// a <i>separate</i> mesh, generated at true metre scale, that never rescales, so that a raycast
    /// against it always measures a real distance in real metres regardless of what the camera is
    /// doing. It carries no renderer of its own (invisible by default) — its only job is to answer
    /// <see cref="TryGetContact"/>, which is the one coupling point this plan adds between Unity and
    /// <c>sim/</c>. <c>sim/</c> itself has no reference to this type or to Unity at all (ADR-002); a
    /// future caller in Unity is expected to read this component's result and feed it into the session
    /// through whatever public seam that later wiring adds — this milestone builds the oracle, not
    /// its consumer.
    ///
    /// <b>Fixed-local-origin, but a moving one — the one way this differs from
    /// the removed debug surface mode (plan 007).</b> Surface mode fixes its origin once at
    /// spawn and holds it for a whole walking session, because <see cref="CharacterController"/> needs
    /// transform continuity. A driving rover covers real distance, so this patch recentres as the
    /// vessel approaches its edge — but the <em>GameObject's own transform never moves</em>: only the
    /// mesh's vertex data (and the bookkeeping origin, <see cref="OriginBodyFixed"/>) changes on a
    /// rebuild. Every query re-resolves itself against whatever <see cref="OriginBodyFixed"/> is
    /// current at call time, so nothing "already resting on" this collider (nothing does; it hosts no
    /// Rigidbody) can be jolted by a recentre, and there is no discontinuity for
    /// <see cref="TryGetContact"/>'s caller to feel either.
    ///
    /// <b>The patch is a tangent-plane approximation, deliberately, matching plan 039a's own
    /// finite-difference normal.</b> Vertices are placed by walking small East/North metre offsets
    /// from one centre lat/lon and converting each back with
    /// <see cref="BodyFixedFrame.FromElevationSpherical"/> (the elevation convention's own inverse —
    /// see 039a's corrected note on why <see cref="BodyFixedFrame.ToCartesian"/> is the wrong one to
    /// reach for here) — not a slice of the same
    /// <see cref="Periapsis.Data.Geometry.Quadsphere"/> the orbital view and Surface mode use. A full
    /// quadsphere is a whole-body mesh; regenerating a ~330k-vertex mesh every time a rover approaches
    /// the edge of its patch would make recentring the expensive, janky operation Block 3 explicitly
    /// asks not to be. At this patch's scale (a few hundred metres against a body hundreds of
    /// kilometres in radius) the tangent-plane approximation's curvature error is negligible.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class FlightGroundCollider : MonoBehaviour
    {
        [Header("Patch")]
        [Tooltip("Quads per side of the generated grid. Cost scales as N^2; this is a small local " +
                 "patch, not a whole-body mesh, so a modest resolution is plenty for wheel contact.")]
        public int gridResolution = 32;

        [Tooltip("Half-width of the square patch, in metres. The patch covers roughly " +
                 "(2 x this) by (2 x this) metres, centred on the vessel at the time of the last " +
                 "rebuild.")]
        public float patchHalfExtentMetres = 150f;

        [Tooltip("Rebuild when the vessel's distance from the patch centre exceeds this fraction of " +
                 "patchHalfExtentMetres. Below 1.0 so a rebuild happens comfortably before the vessel " +
                 "could reach the actual edge of the mesh.")]
        public float recentreThresholdFraction = 0.5f;

        [Tooltip("How far above the sampled ground the downward raycast starts, in metres — must " +
                 "exceed the patch's own vertical relief (spring travel plus terrain roughness).")]
        public float probeHeightMetres = 20f;

        private DemoFreePlayHost _host;
        private GameObject _patchGo;
        private MeshCollider _collider;
        private Mesh _mesh;
        private Vec3 _upAtOrigin = new Vec3(0, 0, 1);

        /// <summary>The body-fixed (rotating) sim-space point the patch is currently centred on.
        /// Meaningless when <see cref="HasPatch"/> is false.</summary>
        public Vec3 OriginBodyFixed { get; private set; }

        /// <summary>The body the current patch was built against. Meaningless when
        /// <see cref="HasPatch"/> is false.</summary>
        public BodyRecord GroundBody { get; private set; }

        /// <summary>True once a patch has been built at least once.</summary>
        public bool HasPatch { get; private set; }

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
        }

        void LateUpdate()
        {
            var session = _host != null ? _host.Session : null;
            // The patch only exists to serve wheel raycasts, and only a grounded-and-wheeled vessel
            // needs those — EffectiveViewMode == Rover is the public read of exactly that
            // classification (plan 039c), so this component depends on no private session state.
            if (session == null || session.EffectiveViewMode != FlightViewMode.Rover)
                return;

            if (!session.TryGetPrimaryRelativeState(out var state, out var body))
                return;

            var thetaNow = body.RotationAngleAt(session.UniversalTime);
            var bodyFixedPosition = BodyFixedFrame.FromInertial(state.Position, thetaNow);

            if (!HasPatch || NeedsRecentre(bodyFixedPosition))
                BuildPatch(body, bodyFixedPosition);
        }

        private bool NeedsRecentre(Vec3 bodyFixedPosition)
        {
            var offset = (bodyFixedPosition - OriginBodyFixed).Magnitude;
            return offset > patchHalfExtentMetres * recentreThresholdFraction;
        }

        private void BuildPatch(BodyRecord body, Vec3 originBodyFixed)
        {
            var sampler = BodyHeightMapLoader.GetElevationSampler();
            var (lat0, lon0, _) = BodyFixedFrame.ToElevationSpherical(originBodyFixed);
            var radiusMetres = body.EquatorialRadius ?? originBodyFixed.Magnitude;
            if (radiusMetres <= 0)
                return;

            // Only "up" is needed as a fixed direction — vertex placement below walks lat/lon
            // directly (a global parameterization), not a local east/north tangent basis, so there
            // is no local east/north vector to derive here.
            var up0 = BodyFixedFrame.FromElevationSpherical(lat0, lon0, 1.0).Normalized;

            var n = System.Math.Max(1, gridResolution);
            var cosLat0 = System.Math.Cos(lat0);
            var vertices = new Vector3[(n + 1) * (n + 1)];
            var uvs = new Vector2[vertices.Length];

            for (var j = 0; j <= n; j++)
            {
                for (var i = 0; i <= n; i++)
                {
                    var dEast = (i / (double)n * 2.0 - 1.0) * patchHalfExtentMetres;
                    var dNorth = (j / (double)n * 2.0 - 1.0) * patchHalfExtentMetres;

                    // Small-angle tangent-plane offset, matching 039a's own finite-difference
                    // approximation — see class remarks. dLon needs the local cos(latitude) scale
                    // factor; dLat does not.
                    var dLat = dNorth / radiusMetres;
                    var dLon = System.Math.Abs(cosLat0) > 1e-9 ? dEast / (radiusMetres * cosLat0) : 0.0;

                    var lat = lat0 + dLat;
                    var lon = lon0 + dLon;
                    var groundRadius = sampler != null
                        ? SurfaceQuery.DrawnGroundRadius(body, sampler, lat, lon) // plan 220: the drawn terrain, as contact
                        : radiusMetres;

                    var posBodyFixed = BodyFixedFrame.FromElevationSpherical(lat, lon, groundRadius);
                    var local = posBodyFixed - originBodyFixed;
                    vertices[j * (n + 1) + i] = SimToUnity(local);
                    uvs[j * (n + 1) + i] = new Vector2(i / (float)n, j / (float)n);
                }
            }

            // Winding order must produce triangle normals facing the same way as up0 — this grid's
            // (i, j) index directions don't correspond to a fixed handedness relative to up0 for
            // every centre lat/lon (unlike a mesh built directly from east0/north0/up0, this one is
            // walked through global lat/lon, so the two axes' apparent handedness in Unity space
            // rotates with the patch's location). A fixed winding that happens to face up at the
            // equator faces *away* from up elsewhere, and MeshCollider.Raycast — like Unity's
            // physics raycasts generally — does not hit backfaces by default, so a wrongly-wound
            // patch fails every raycast silently rather than failing loudly.
            var unityUp = SimToUnity(up0);
            var vA = vertices[0];
            var vB = vertices[1];
            var vC = vertices[n + 1];
            var faceNormalSign = Vector3.Dot(Vector3.Cross(vC - vA, vB - vA), unityUp);
            var flip = faceNormalSign < 0f;

            var triangles = new int[n * n * 6];
            var t = 0;
            for (var j = 0; j < n; j++)
            {
                for (var i = 0; i < n; i++)
                {
                    var a = j * (n + 1) + i;
                    var b = a + 1;
                    var c = a + (n + 1);
                    var d = c + 1;
                    if (flip)
                    {
                        triangles[t++] = a; triangles[t++] = b; triangles[t++] = c;
                        triangles[t++] = b; triangles[t++] = d; triangles[t++] = c;
                    }
                    else
                    {
                        triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                        triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
                    }
                }
            }

            if (_patchGo == null)
            {
                // No parent, and its transform never moves (stays at the Unity world origin for the
                // component's whole lifetime) — see class remarks on why a rebuild is not a
                // discontinuity. This object carries no renderer: it exists purely to answer
                // TryGetContact, not to be looked at.
                _patchGo = new GameObject("FlightGroundColliderPatch (plan 039d, raycast-only)");
                _mesh = new Mesh { name = "FlightGroundPatch" };
                var meshFilter = _patchGo.AddComponent<MeshFilter>();
                meshFilter.sharedMesh = _mesh;
                _collider = _patchGo.AddComponent<MeshCollider>();
            }

            _mesh.Clear();
            _mesh.indexFormat = vertices.Length > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            _mesh.vertices = vertices;
            _mesh.uv = uvs;
            _mesh.triangles = triangles;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();

            // PhysX refuses (or clamps) collider bounds beyond +/-1e6 units — see
            // the removed surface mode's identical check. This patch sits at a few hundred
            // units at most, nowhere near the bound, but the check is cheap and this mesh's scale
            // could change with the tuning fields above.
            if (patchHalfExtentMetres > 1e6f)
            {
                Debug.LogWarning($"[Periapsis] FlightGroundCollider: patch half-extent " +
                                  $"{patchHalfExtentMetres:E2} m exceeds PhysX's +/-1e6 collider bound; " +
                                  "wheel raycasts will be unreliable.");
            }

            // Non-convex: static terrain, and MeshCollider requires reassigning sharedMesh (not just
            // mutating it in place) to force a re-cook after the vertex data changes.
            _collider.sharedMesh = null;
            _collider.sharedMesh = _mesh;
            Physics.SyncTransforms();

            OriginBodyFixed = originBodyFixed;
            GroundBody = body;
            _upAtOrigin = up0;
            HasPatch = true;
        }

        /// <summary>
        /// Raycast straight down (along the patch's own reference "up", from <see cref="BuildPatch"/>
        /// time — see class remarks on the tangent-plane approximation) from
        /// <paramref name="wheelPositionBodyFixed"/> against this patch, in sim-space body-fixed
        /// (rotating) coordinates throughout. Returns false when no patch exists yet or the ray
        /// misses (the wheel is further from the ground than <see cref="probeHeightMetres"/>, or off
        /// the edge of the current patch — a caller seeing repeated misses should trigger a rebuild
        /// via a fresh <see cref="LateUpdate"/> tick, not treat a miss as "no ground exists").
        /// </summary>
        public bool TryGetContact(Vec3 wheelPositionBodyFixed, out Vec3 hitPointBodyFixed, out Vec3 hitNormalBodyFixed)
        {
            hitPointBodyFixed = default;
            hitNormalBodyFixed = default;
            if (!HasPatch || _collider == null)
                return false;

            var localPosition = wheelPositionBodyFixed - OriginBodyFixed;
            var unityUp = SimToUnity(_upAtOrigin);
            var unityOrigin = SimToUnity(localPosition) + unityUp * probeHeightMetres;
            var ray = new Ray(unityOrigin, -unityUp);

            if (!_collider.Raycast(ray, out var hit, probeHeightMetres * 3f))
                return false;

            hitPointBodyFixed = UnityToSim(hit.point) + OriginBodyFixed;
            hitNormalBodyFixed = UnityToSim(hit.normal).Normalized;
            return true;
        }

        /// <summary>
        /// Sim (Z-up) -> Unity (Y-up), the same convention the removed surface mode used
        /// already defines — duplicated here rather than referenced because this component's local
        /// frame has its own origin (<see cref="OriginBodyFixed"/>) and is not Surface mode's, and a
        /// shared helper would invite conflating the two.
        /// </summary>
        public static Vector3 SimToUnity(Vec3 v) => new Vector3((float)v.X, (float)v.Z, (float)v.Y);

        /// <summary>Unity (Y-up) -> sim (Z-up). Exact inverse of <see cref="SimToUnity"/>.</summary>
        public static Vec3 UnityToSim(Vector3 v) => new Vec3(v.x, v.z, v.y);
    }
}
