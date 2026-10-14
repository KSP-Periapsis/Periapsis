// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using System.Collections.Generic;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// How to draw a vessel at the current zoom. Meshes stay true-scale (no
    /// exaggeration). When the mesh would be a sub-pixel speck, a billboard
    /// icon is used instead. At System LOD, only solar-orbiting vessels remain
    /// (as icons); moon/planet-orbiting crafts hide like moons.
    /// </summary>
    public enum VesselVisual
    {
        Hidden,
        Mesh,
        Icon
    }

    /// <summary>
    /// Craft visuals: true-scale mesh up close, map icon when too small, hidden
    /// at system view unless the vessel is in solar orbit.
    /// </summary>
    public static class VesselDisplay
    {
        public const int StarBodyId = 1;
        public const float FocusedIconPixels = 10f;
        public const float PassiveIconPixels = 6f;
        public const float MinMeshPixels = 4f;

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
            EnsureMapIcon(root.transform);
            FocusTarget.EnsureOn(root, bodyId: -1, vesselIndex: vesselIndex);
            return root.transform;
        }

        /// <summary>
        /// Small billboard child used when the true-scale mesh is too small.
        /// </summary>
        public static Transform EnsureMapIcon(Transform root)
        {
            var existing = root.Find("MapIcon");
            if (existing != null)
                return existing;

            var icon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            icon.name = "MapIcon";
            icon.transform.SetParent(root, false);
            icon.transform.localPosition = Vector3.zero;
            icon.transform.localScale = Vector3.one;
            var r = icon.GetComponent<Renderer>();
            if (r != null)
                r.material.color = new Color(1f, 0.92f, 0.25f);
            StripCollider(icon);
            icon.SetActive(false);
            return icon.transform;
        }

        static void StripCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null)
                Object.Destroy(c);
        }

        /// <summary>
        /// Uniform localScale for a mesh whose unscaled extent is <paramref name="meshMetres"/>.
        /// True scale only — no exaggeration. Returns 0 when the craft should be
        /// hidden or drawn as an icon (callers should use <see cref="Classify"/>).
        /// </summary>
        public static float DisplayScaleUniform(
            float meshMetres,
            float cameraDistance,
            bool focused,
            BodyLodTier tier,
            float maxExaggerationDistance)
        {
            var kind = Classify(meshMetres, cameraDistance, focused, tier, inSolarOrbit: true);
            if (kind != VesselVisual.Mesh)
                return 0f;
            return TrueMeshScale(meshMetres);
        }

        public static float TrueMeshScale(float meshMetres) =>
            meshMetres * WorldScale.Factor;

        /// <summary>
        /// Compute the assembly extent (in metres) from part positions.
        /// Returns twice the maximum distance from the origin among all parts,
        /// with a floor of 1 m.  Used as <c>meshMetres</c> for LOD classification
        /// of multi-part vessels.
        /// </summary>
        public static float ComputeAssemblyExtent(IReadOnlyList<RenderPartSnapshot> parts)
        {
            if (parts == null || parts.Count == 0)
                return 1f;

            var maxDist = 0f;
            for (var i = 0; i < parts.Count; i++)
            {
                var pos = parts[i].VesselBodyLocalPosition;
                var px = (float)pos.X;
                var py = (float)pos.Y;
                var pz = (float)pos.Z;
                var dist = Mathf.Sqrt(px * px + py * py + pz * pz);
                if (dist > maxDist)
                    maxDist = dist;
            }

            return Mathf.Max(2f * maxDist, 1f);
        }

        public static bool IsSolarOrbit(int dominantBodyId) =>
            dominantBodyId == StarBodyId;

        public static VesselVisual Classify(
            float meshMetres,
            float cameraDistance,
            bool focused,
            BodyLodTier tier,
            bool inSolarOrbit)
        {
            if (tier == BodyLodTier.System && !inSolarOrbit)
                return VesselVisual.Hidden;

            var trueScale = TrueMeshScale(meshMetres);
            if (trueScale <= 0f)
                return inSolarOrbit || tier != BodyLodTier.System
                    ? VesselVisual.Icon
                    : VesselVisual.Hidden;

            if (MeshPixels(trueScale, cameraDistance) >= MinMeshPixels)
                return VesselVisual.Mesh;

            return VesselVisual.Icon;
        }

        /// <summary>
        /// Apply mesh vs icon on a vessel root. Mesh children stay true-scale;
        /// the icon is a pixel-constant billboard.
        /// </summary>
        public static void ApplyVisual(
            Transform root,
            float meshMetres,
            float cameraDistance,
            bool focused,
            BodyLodTier tier,
            bool inSolarOrbit,
            Camera sceneCamera)
        {
            if (root == null)
                return;

            var kind = Classify(meshMetres, cameraDistance, focused, tier, inSolarOrbit);
            if (kind == VesselVisual.Hidden)
            {
                root.gameObject.SetActive(false);
                return;
            }

            root.gameObject.SetActive(true);
            var icon = EnsureMapIcon(root);
            var showIcon = kind == VesselVisual.Icon;

            if (showIcon)
            {
                root.localScale = Vector3.one;
                icon.gameObject.SetActive(true);
                var world = IconWorldSize(cameraDistance, focused, sceneCamera);
                icon.localScale = Vector3.one * world;
                if (sceneCamera != null)
                    icon.rotation = Quaternion.LookRotation(
                        icon.position - sceneCamera.transform.position,
                        sceneCamera.transform.up);
            }
            else
            {
                icon.gameObject.SetActive(false);
                var scale = TrueMeshScale(meshMetres);
                root.localScale = Vector3.one * (scale > 0f ? scale : 1f);
            }

            SetMeshRenderersEnabled(root, icon, !showIcon);
        }

        static void SetMeshRenderersEnabled(Transform root, Transform icon, bool enabled)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null)
                    continue;
                if (icon != null && r.transform == icon)
                    continue;
                if (icon != null && r.transform.IsChildOf(icon))
                    continue;
                r.enabled = enabled;
            }
        }

        static float MeshPixels(float meshWorldSize, float cameraDistance)
        {
            var per = WorldPerPixel(cameraDistance, Camera.main);
            if (per <= 0f)
                return 0f;
            return meshWorldSize / per;
        }

        static float IconWorldSize(float cameraDistance, bool focused, Camera sceneCamera)
        {
            var pixels = focused ? FocusedIconPixels : PassiveIconPixels;
            return pixels * WorldPerPixel(cameraDistance, sceneCamera != null ? sceneCamera : Camera.main);
        }

        static float WorldPerPixel(float cameraDistance, Camera cam)
        {
            var pixelHeight = cam != null && cam.pixelHeight > 0
                ? cam.pixelHeight
                : Mathf.Max(Screen.height, 1);
            pixelHeight = Mathf.Max(pixelHeight, 1);
            if (cam != null && cam.orthographic)
                return (2f * cam.orthographicSize) / pixelHeight;
            var fovDeg = cam != null ? cam.fieldOfView : 60f;
            var dist = Mathf.Max(cameraDistance, 0.001f);
            return 2f * dist * Mathf.Tan(0.5f * fovDeg * Mathf.Deg2Rad) / pixelHeight;
        }
    }
}
