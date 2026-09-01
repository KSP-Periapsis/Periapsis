// csc warnings: CS8632 — Unity does not enable nullable ref types by default.
#pragma warning disable CS8632
using UnityEngine;
using Periapsis.Sim.Math;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 011: one static pad platform at the session's resolved body-fixed point.
    /// DisplayScale Factor + Y↔Z, screen-size floor matching VesselDisplay, culled at System zoom.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    [DefaultExecutionOrder(10)]
    public class LaunchPad : MonoBehaviour
    {
        public const float ScreenFraction = 0.012f;
        public const float MaxExaggeration = 80f;
        public const float DeckMetres = 40f;
        public const float ThicknessMetres = 30f;

        DemoFreePlayHost _host;
        Transform _root;

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
        }

        void LateUpdate()
        {
            if (_host == null || _host.Session == null || _host.LastFrame == null)
                return;

            // Hide this duplicate deck only once the KSC site pad actually exists.
            var site = GetComponent<SpaceCenterController>();
            if (site != null && site.HasVisibleSite)
            {
                if (_root != null)
                    _root.gameObject.SetActive(false);
                return;
            }

            EnsureDeck();

            var session = _host.Session;
            var bodyRenderer = GetComponent<BodyRenderer>();

            // Ride the body mesh so the deck stays on the same ground as the planet spins.
            var attached = bodyRenderer != null
                && bodyRenderer.TryPlaceOnSessionPad(session, _root, orientToSurface: true);

            if (!attached)
            {
                var world = session.World;
                var origin = _host.LastFrame.CameraOriginInertial;
                var bodyPos = DisplayScale.ResolveBodyInertial(session.PadBodyId, world);
                var padInertial = bodyPos + session.CurrentPadInertialPosition;
                var effectiveOrigin = DisplayScale.ResolveOrigin(origin);
                var relative = padInertial - effectiveOrigin;
                _root.localPosition = new Vector3(
                    (float)(relative.X * WorldScale.Factor),
                    (float)(relative.Z * WorldScale.Factor),
                    (float)(relative.Y * WorldScale.Factor));

                var radialUnity = SimToUnityDir(session.CurrentPadInertialPosition);
                var tangent = Vector3.Cross(radialUnity, Vector3.right);
                if (tangent.sqrMagnitude < 1e-8f)
                    tangent = Vector3.Cross(radialUnity, Vector3.forward);
                _root.localRotation = Quaternion.LookRotation(tangent.normalized, radialUnity);
            }

            var cam = GetComponent<SolarSystemCamera>();
            var cameraDistance = cam != null ? cam.distance : float.MaxValue;
            var bodyRadius = cam != null ? cam.FocusedBodyDisplayRadius : 0f;
            var closeMul = bodyRenderer != null ? bodyRenderer.closeLodMultiplier : 15f;
            var soiMul = bodyRenderer != null ? bodyRenderer.soiLodMultiplier : 100f;
            var maxDist = bodyRenderer != null ? bodyRenderer.ExaggerationCapDisplay : 2e6f;
            var tier = BodyRenderer.ComputeTier(cameraDistance, bodyRadius, closeMul, soiMul);

            var scale = DisplayScaleUniform(cameraDistance, tier, maxDist);
            _root.gameObject.SetActive(scale > 0f);
            if (scale > 0f)
                _root.localScale = Vector3.one * scale;
        }

        void EnsureDeck()
        {
            if (_root != null)
                return;

            var go = new GameObject("LaunchPad");
            _root = go.transform;
            _root.SetParent(transform, false);

            var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deck.name = "Deck";
            deck.transform.SetParent(_root, false);
            // Unity cube is 1 m; scale to deck × thickness × deck. Offset down by exactly
            // half the thickness so the top face sits *at* the pad point and the box sinks
            // into the ground. The pad point is DemoFreePlaySession.PadBodyFixedPosition —
            // ground radius + StockPadHeightAbovePlateauMetres, i.e. the deck surface itself
            // (docs/17 §7.2) — and BodyRenderer.TryPlaceOnSessionPad puts both this root and
            // the vessel root there. So the deck surface, the vessel root, and the sim's
            // contact radius are one plane, and PartVesselRenderer's ground offset sits the
            // craft's lowest geometry on it. Do not reintroduce a standalone clearance here:
            // it would only move the deck away from the plane the craft is resting on.
            deck.transform.localScale = new Vector3(DeckMetres, ThicknessMetres, DeckMetres);
            deck.transform.localPosition = new Vector3(0f, -0.5f * ThicknessMetres, 0f);
            var renderer = deck.GetComponent<Renderer>();
            if (renderer != null)
                renderer.material.color = new Color(0.55f, 0.55f, 0.58f);
            var collider = deck.GetComponent<Collider>();
            if (collider != null)
                Destroy(collider);
        }

        /// <summary>
        /// Same screen-size floor shape as <see cref="VesselDisplay.DisplayScaleUniform"/>,
        /// with this component's own fraction / cap. Returns 0 at System-tier zoom.
        /// </summary>
        public static float DisplayScaleUniform(float cameraDistance, BodyLodTier tier, float maxExaggerationDistance)
        {
            if (tier == BodyLodTier.System)
                return 0f;

            var trueRadius = 0.5f * DeckMetres * WorldScale.Factor;
            if (trueRadius <= 0f)
                return 0f;

            var exaggeratedRadius = BodyRenderer.ComputeExaggeratedRadius(
                trueRadius, cameraDistance, ScreenFraction, MaxExaggeration, maxExaggerationDistance);
            return exaggeratedRadius * 2f / DeckMetres;
        }

        static Vector3 SimToUnityDir(Vec3 v)
        {
            var u = new Vector3((float)v.X, (float)v.Z, (float)v.Y);
            return u.sqrMagnitude > 1e-12f ? u.normalized : Vector3.up;
        }
    }
}
