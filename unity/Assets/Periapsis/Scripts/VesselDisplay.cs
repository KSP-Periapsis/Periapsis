using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 010 S5: craft screen-size floor, same shape as
    /// <see cref="BodyRenderer.ComputeExaggeratedRadius"/>. Focused craft is larger
    /// than passives. System-tier zoom culls all crafts (return 0).
    /// </summary>
    public static class VesselDisplay
    {
        public const float FocusedScreenFraction = 0.02f;
        public const float PassiveScreenFraction = 0.008f;
        public const float MaxExaggeration = 80f;

        /// <summary>
        /// Unscaled placeholder length (Unity cylinder is 2 units along its axis).
        /// Used as <c>meshMetres</c> for <see cref="DisplayScaleUniform"/>.
        /// </summary>
        public const float PlaceholderMetres = 2f;

        /// <summary>
        /// Cylinder along local +Z (craft forward) plus a yellow nose so heading
        /// is readable. Parent this, then <c>LookRotation(forward, up)</c>.
        /// </summary>
        public static Transform CreatePlaceholder(Transform parent, int vesselIndex, string name = null)
        {
            var root = new GameObject(string.IsNullOrEmpty(name) ? "Vessel_" + vesselIndex : name);
            root.transform.SetParent(parent, worldPositionStays: true);

            var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            // Default cylinder is 2 m along +Y. Rx 90 → along parent +Z (LookRotation forward).
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            body.transform.localScale = new Vector3(0.35f, 1f, 0.35f);
            var bodyR = body.GetComponent<Renderer>();
            if (bodyR != null)
                bodyR.material.color = new Color(0.2f, 0.85f, 0.95f);

            var nose = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            nose.name = "Nose";
            nose.transform.SetParent(root.transform, false);
            nose.transform.localPosition = new Vector3(0f, 0f, 1.05f);
            nose.transform.localScale = Vector3.one * 0.38f;
            var noseR = nose.GetComponent<Renderer>();
            if (noseR != null)
                noseR.material.color = new Color(1f, 0.85f, 0.15f);

            StripCollider(body);
            StripCollider(nose);
            FocusTarget.EnsureOn(root, bodyId: -1, vesselIndex: vesselIndex);
            return root.transform;
        }

        static void StripCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null)
                Object.Destroy(c);
        }

        /// <summary>
        /// Uniform localScale for a mesh whose unscaled extent is <paramref name="meshMetres"/>.
        /// Returns 0 when the craft should be hidden (System LOD).
        /// </summary>
        public static float DisplayScaleUniform(
            float meshMetres,
            float cameraDistance,
            bool focused,
            BodyLodTier tier,
            float maxExaggerationDistance)
        {
            if (tier == BodyLodTier.System)
                return 0f;

            var trueRadius = 0.5f * meshMetres * WorldScale.Factor;
            if (trueRadius <= 0f)
                return 0f;

            var fraction = focused ? FocusedScreenFraction : PassiveScreenFraction;
            var exaggeratedRadius = BodyRenderer.ComputeExaggeratedRadius(
                trueRadius, cameraDistance, fraction, MaxExaggeration, maxExaggerationDistance);
            return exaggeratedRadius * 2f;
        }
    }
}
