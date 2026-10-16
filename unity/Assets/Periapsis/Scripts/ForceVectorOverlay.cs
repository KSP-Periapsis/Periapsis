// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default.
#pragma warning disable CS8632
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 025: renders per-source force and torque vectors on active vessels in flight.
    /// One arrow per vector kind per vessel, created once and reused under the vessel root.
    /// Toggle via F10. Arrows are log-scaled to make both small (drag) and large (thrust) visible.
    ///
    /// Frame handling:
    /// - Body-frame application points and torque directions: used as localPosition/localDirection
    ///   under the vessel root (no coordinate swap; PartVesselRenderer convention).
    /// - World-frame force vectors: converted to Unity frame (Y↔Z swap), then
    ///   InverseTransformDirection into the vessel's local space (accounting for vessel rotation).
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    [RequireComponent(typeof(PartVesselRenderer))]
    [DefaultExecutionOrder(10)]
    public class ForceVectorOverlay : MonoBehaviour
    {
        /// <summary>
        /// Width of every arrow line, in display metres. Arrows are drawn at craft scale, so this
        /// is a real thickness in the world and not a pixel width — a distant craft's arrows still
        /// thin out with range.
        /// </summary>
        [SerializeField]
        private float lineWidth = 0.35f;

        /// <summary>
        /// Draw arrows through solid part geometry (<c>ZTest Always</c>) rather than letting the
        /// craft occlude them. On by default: most of the interesting vectors originate INSIDE the
        /// vessel — thrust at an engine mount buried in a shroud, every torque axis through the
        /// centre of mass — so an occluded overlay hides exactly the arrows it exists to show.
        /// </summary>
        [SerializeField]
        private bool drawThroughGeometry = true;

        private DemoFreePlayHost _host;
        private PartVesselRenderer _vesselRenderer;

        /// <summary>
        /// Shared visibility flag for every vessel's force vectors, toggled by F10.
        /// Defaults to hidden — debug overlay should not be on by default.
        /// </summary>
        private bool _overlayVisible;

        /// <summary>
        /// Vessel index → arrow objects keyed by vector type.
        /// Arrows are parented under the vessel root and use local coordinates.
        /// </summary>
        private readonly Dictionary<int, Dictionary<string, GameObject>> _vesselArrows =
            new Dictionary<int, Dictionary<string, GameObject>>();

        /// <summary>
        /// UI canvas for the log-scale note. Created once in Awake.
        /// </summary>
        private GameObject _logScaleNoteCanvas;

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
            _vesselRenderer = GetComponent<PartVesselRenderer>();
            CreateLogScaleNoteUI();
        }

        void LateUpdate()
        {
            if (_host == null || _vesselRenderer == null) return;

            // The toggle is read BEFORE the frame guard on purpose. Gating it behind a frame
            // snapshot means the key silently does nothing whenever there is no frame yet (the hub,
            // a scene still booting), which is indistinguishable from the component not being in
            // the scene at all — the exact ambiguity that cost a diagnosis once already.
            UpdateOverlayToggle();

            var frame = _host.LastFrame;
            if (frame == null) return;

            UpdateVessels(frame);
        }

        /// <summary>
        /// F10 key toggles visibility of all force vectors.
        /// </summary>
        private void UpdateOverlayToggle()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard[InputBindings.DebugToggles.ToggleForceOverlay].wasPressedThisFrame)
                return;

            _overlayVisible = !_overlayVisible;

            // Say so. A debug instrument that toggles in silence cannot be distinguished from one
            // that is not in the scene at all, and the arrow count answers the next question
            // ("on, but drawing nothing?") without another round trip.
            var arrowCount = 0;
            foreach (var vesselArrows in _vesselArrows.Values)
                arrowCount += vesselArrows.Count;
            Debug.Log("[Periapsis] Force vector overlay " + (_overlayVisible ? "ON" : "OFF")
                      + " (" + _vesselArrows.Count + " vessel(s), " + arrowCount + " arrow(s))");

            if (_logScaleNoteCanvas != null)
                _logScaleNoteCanvas.SetActive(_overlayVisible);

            // Update visibility for all existing arrows
            foreach (var vesselArrows in _vesselArrows.Values)
            {
                foreach (var arrow in vesselArrows.Values)
                {
                    if (arrow != null)
                        arrow.SetActive(_overlayVisible);
                }
            }
        }

        /// <summary>
        /// Create a UI canvas with a note about log-scaled arrow lengths.
        /// This note is displayed when the overlay is visible.
        /// </summary>
        private void CreateLogScaleNoteUI()
        {
            _logScaleNoteCanvas = new GameObject("LogScaleNote");
            var canvas = _logScaleNoteCanvas.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = UiLayers.HudOverlays;

            var canvasRectTransform = _logScaleNoteCanvas.GetComponent<RectTransform>();
            canvasRectTransform.anchorMin = Vector2.zero;
            canvasRectTransform.anchorMax = Vector2.one;
            canvasRectTransform.offsetMin = Vector2.zero;
            canvasRectTransform.offsetMax = Vector2.zero;

            // Create text panel in top-right corner
            var noteGo = new GameObject("NoteText");
            noteGo.transform.SetParent(_logScaleNoteCanvas.transform, false);
            var noteRect = noteGo.AddComponent<RectTransform>();
            noteRect.anchorMin = new Vector2(1f, 1f);
            noteRect.anchorMax = new Vector2(1f, 1f);
            noteRect.pivot = new Vector2(1f, 1f);
            noteRect.anchoredPosition = new Vector2(-20f, -20f);
            noteRect.sizeDelta = new Vector2(400f, 50f);

            var noteText = noteGo.AddComponent<TextMeshProUGUI>();
            noteText.text = "Note: Arrow lengths are log-scaled (not proportional to magnitude)";
            noteText.fontSize = 14;
            noteText.color = Color.white;
            noteText.alignment = TextAlignmentOptions.TopRight;
            noteText.raycastTarget = false;

            _logScaleNoteCanvas.SetActive(false);
        }

        private void UpdateVessels(RenderFrameSnapshot frame)
        {
            // Clean up vessels no longer in the frame
            var vesselIndices = new HashSet<int>();
            foreach (var vessel in frame.Vessels)
            {
                vesselIndices.Add(vessel.Index);
            }

            var indicesToRemove = new List<int>();
            foreach (var vesselIndex in _vesselArrows.Keys)
            {
                if (!vesselIndices.Contains(vesselIndex))
                    indicesToRemove.Add(vesselIndex);
            }

            foreach (var index in indicesToRemove)
            {
                CleanupVessel(index);
            }

            // Update each vessel's arrows
            foreach (var vessel in frame.Vessels)
            {
                if (vessel.ForceSnapshot == null)
                    continue;

                var vesselRootTransform = _vesselRenderer.GetVesselRootTransform(vessel.Index);
                if (vesselRootTransform == null)
                    continue;

                EnsureVesselArrows(vessel.Index, vesselRootTransform);
                UpdateVesselArrows(vessel, vesselRootTransform);
            }
        }

        private void EnsureVesselArrows(int vesselIndex, Transform vesselRootTransform)
        {
            if (!_vesselArrows.ContainsKey(vesselIndex))
            {
                _vesselArrows[vesselIndex] = new Dictionary<string, GameObject>();
            }
        }

        private void UpdateVesselArrows(RenderVesselSnapshot vessel, Transform vesselRootTransform)
        {
            if (vessel.ForceSnapshot == null)
                return;

            var arrows = _vesselArrows[vessel.Index];

            // Plan 286: which arrows exist, their colours, lengths and labels are the shared ForceArrowRules (the Godot head draws the same set).
            // An arrow the rules leave out (a zero vector) is hidden, as it always was.
            var wanted = ForceArrowRules.Build(vessel.ForceSnapshot.Value);
            foreach (var pair in arrows)
            {
                var kept = false;
                foreach (var arrow in wanted)
                {
                    if (arrow.Key == pair.Key)
                    {
                        kept = true;
                        break;
                    }
                }
                if (!kept && pair.Value != null)
                    pair.Value.SetActive(false);
            }
            foreach (var arrow in wanted)
            {
                if (arrow.IsTorque)
                    UpdateTorqueArrow(arrows, vessel.Index, arrow, vesselRootTransform);
                else
                    UpdateForceArrow(arrows, vessel.Index, arrow, vesselRootTransform);
            }
        }

        private static Color ToColor(FigureColour c) => new Color((float)c.R, (float)c.G, (float)c.B);

        private void UpdateForceArrow(Dictionary<string, GameObject> arrows, int vesselIndex,
            ForceArrow arrow, Transform vesselRootTransform)
        {
            var arrowKey = arrow.Key;
            var color = ToColor(arrow.Colour);
            if (!arrows.ContainsKey(arrowKey))
            {
                arrows[arrowKey] = CreateForceArrowObject(arrowKey, color, vesselIndex, vesselRootTransform);
            }

            var arrowGo = arrows[arrowKey];
            arrowGo.SetActive(_overlayVisible);

            // Body-frame application point is used as localPosition under the vessel root: no axis swap, X negated
            // (the root's local frame is the body frame mirrored, PartVesselRenderer.BodyToRootLocal, plan 281).
            arrowGo.transform.localPosition = PartVesselRenderer.BodyToRootLocal(arrow.PointBody);

            // World-frame force vector: convert to Unity frame (Y↔Z swap) then to vessel-local space.
            // Approach: use InverseTransformDirection to account for vessel rotation.
            var worldForce = arrow.Vector;
            var unityWorldForce = new Vector3((float)worldForce.X, (float)worldForce.Z, (float)worldForce.Y);
            var vesselLocalForce = vesselRootTransform.InverseTransformDirection(unityWorldForce);

            var lineRenderer = arrowGo.GetComponent<LineRenderer>();
            if (lineRenderer != null)
            {
                var arrowLength = arrow.LengthMetres;
                lineRenderer.startColor = color;
                lineRenderer.endColor = color;

                // Arrow from application point along the force direction (in vessel local space)
                lineRenderer.SetPosition(0, Vector3.zero);
                lineRenderer.SetPosition(1, vesselLocalForce.sqrMagnitude > 1e-12f
                    ? vesselLocalForce.normalized * (float)arrowLength
                    : Vector3.forward * (float)arrowLength);
                lineRenderer.widthMultiplier = lineWidth;
            }

            UpdateArrowLabel(arrowGo, arrow.Label);
        }

        private void UpdateTorqueArrow(Dictionary<string, GameObject> arrows, int vesselIndex,
            ForceArrow arrow, Transform vesselRootTransform)
        {
            var arrowKey = arrow.Key;
            var color = ToColor(arrow.Colour);
            if (!arrows.ContainsKey(arrowKey))
            {
                arrows[arrowKey] = CreateTorqueArrowObject(arrowKey, color, vesselIndex, vesselRootTransform);
            }

            var arrowGo = arrows[arrowKey];
            arrowGo.SetActive(_overlayVisible);

            // Torques draw as axis arrows through the origin (CoM).
            // Body-frame torque axis: no axis swap, X negated like every body-frame vector under the root (plan 281). The arrow is a line through the origin,
            // so the sense of the turn (which a reflection reverses) is not drawn.
            arrowGo.transform.localPosition = Vector3.zero;

            var bodyTorqueDir = PartVesselRenderer.BodyToRootLocal(arrow.Vector);
            var normalizedDir = bodyTorqueDir.sqrMagnitude > 1e-12f
                ? bodyTorqueDir.normalized
                : Vector3.forward;

            var lineRenderer = arrowGo.GetComponent<LineRenderer>();
            if (lineRenderer != null)
            {
                var arrowLength = arrow.LengthMetres;
                lineRenderer.startColor = color;
                lineRenderer.endColor = color;

                // Torque arrow passes through the origin, symmetric both directions
                var halfLength = (float)arrowLength * 0.5f;
                lineRenderer.SetPosition(0, -normalizedDir * halfLength);
                lineRenderer.SetPosition(1, normalizedDir * halfLength);
                lineRenderer.widthMultiplier = lineWidth;
            }

            UpdateArrowLabel(arrowGo, arrow.Label);
        }

        /// <summary>
        /// Material for one arrow, honouring <see cref="drawThroughGeometry"/>.
        /// </summary>
        /// <remarks>
        /// Reuses <c>Periapsis/DebugMarker</c> — the same always-on-top shader
        /// (<c>ZWrite Off</c>, <c>ZTest Always</c>) that <c>PartVesselRenderer</c> already gives the
        /// CoM/CoT markers, and for the same reason: a marker or arrow inside solid part geometry is
        /// otherwise invisible. Deliberately not a second shader — one occlusion rule, one place.
        /// <para>
        /// That shader's fragment returns <c>_Color</c> and ignores vertex colour, so a
        /// <see cref="LineRenderer"/>'s <c>startColor</c>/<c>endColor</c> cannot tint it. The colour
        /// has to be set on the material, which is why each arrow gets its own instance rather than
        /// sharing one.
        /// </para>
        /// </remarks>
        private Material CreateArrowMaterial(Color color)
        {
            var shader = drawThroughGeometry ? Shader.Find("Periapsis/DebugMarker") : null;
            if (shader == null)
                shader = Shader.Find("Sprites/Default");

            var mat = new Material(shader);
            if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", color);
            return mat;
        }

        /// <summary>
        /// Makes an arrow's magnitude label ignore depth too, so it is not left hidden inside the
        /// hull while the arrow it belongs to is visible. TMP's distance-field shaders expose
        /// <c>_ZTestMode</c>; using <c>fontMaterial</c> (an instance) rather than
        /// <c>fontSharedMaterial</c> keeps this off every other piece of text in the game.
        /// </summary>
        private void ApplyLabelDepthMode(TextMeshPro tmp)
        {
            if (!drawThroughGeometry || tmp == null)
                return;

            var mat = tmp.fontMaterial;
            if (mat != null && mat.HasProperty("_ZTestMode"))
                mat.SetFloat("_ZTestMode", (float)UnityEngine.Rendering.CompareFunction.Always);
        }

        private GameObject CreateForceArrowObject(string arrowKey, Color color, int vesselIndex,
            Transform vesselRootTransform)
        {
            var go = new GameObject($"ForceArrow_{arrowKey}");
            go.transform.SetParent(vesselRootTransform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            var lineRenderer = go.AddComponent<LineRenderer>();
            // Unity defaults LineRenderer.useWorldSpace to TRUE, which would read every
            // SetPosition below as a WORLD coordinate and draw the arrow from the scene origin
            // instead of from the craft — parenting this object under the vessel root would have
            // had no effect on the line at all. The positions fed to it are vessel-root-local (the
            // application point as localPosition, the force direction via
            // InverseTransformDirection), so the line has to be told to read them that way.
            lineRenderer.useWorldSpace = false;
            lineRenderer.material = CreateArrowMaterial(color);
            lineRenderer.startColor = color;
            lineRenderer.endColor = color;
            lineRenderer.startWidth = lineWidth;
            lineRenderer.endWidth = lineWidth;
            lineRenderer.positionCount = 2;

            // Create world-space TMP label as a child for magnitude display
            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(go.transform, false);
            var tmp = labelGo.AddComponent<TextMeshPro>();
            tmp.text = "0 N";
            tmp.fontSize = 4;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            if (TMP_Settings.defaultFontAsset != null)
                tmp.font = TMP_Settings.defaultFontAsset;
            ApplyLabelDepthMode(tmp);

            go.AddComponent<ForceArrowComponent>().isTorque = false;
            go.SetActive(false);

            return go;
        }

        private GameObject CreateTorqueArrowObject(string arrowKey, Color color, int vesselIndex,
            Transform vesselRootTransform)
        {
            var go = new GameObject($"TorqueArrow_{arrowKey}");
            go.transform.SetParent(vesselRootTransform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            var lineRenderer = go.AddComponent<LineRenderer>();
            // Unity defaults LineRenderer.useWorldSpace to TRUE, which would read every
            // SetPosition below as a WORLD coordinate and draw the arrow from the scene origin
            // instead of from the craft — parenting this object under the vessel root would have
            // had no effect on the line at all. The positions fed to it are vessel-root-local (the
            // application point as localPosition, the force direction via
            // InverseTransformDirection), so the line has to be told to read them that way.
            lineRenderer.useWorldSpace = false;
            lineRenderer.material = CreateArrowMaterial(color);
            lineRenderer.startColor = color;
            lineRenderer.endColor = color;
            lineRenderer.startWidth = lineWidth;
            lineRenderer.endWidth = lineWidth;
            lineRenderer.positionCount = 2;

            // Create world-space TMP label as a child
            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(go.transform, false);
            var tmp = labelGo.AddComponent<TextMeshPro>();
            tmp.text = "0 N·m";
            tmp.fontSize = 4;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            if (TMP_Settings.defaultFontAsset != null)
                tmp.font = TMP_Settings.defaultFontAsset;
            ApplyLabelDepthMode(tmp);

            go.AddComponent<ForceArrowComponent>().isTorque = true;
            go.SetActive(false);

            return go;
        }

        private void UpdateArrowLabel(GameObject arrowGo, string text)
        {
            var component = arrowGo.GetComponent<ForceArrowComponent>();
            if (component == null)
                return;

            var labelGo = arrowGo.transform.Find("Label");
            if (labelGo == null)
                return;

            var tmp = labelGo.GetComponent<TextMeshPro>();
            if (tmp == null)
                return;

            tmp.text = text;

            // Position label at the end of the arrow
            var lineRenderer = arrowGo.GetComponent<LineRenderer>();
            if (lineRenderer != null && lineRenderer.positionCount >= 2)
            {
                var endPos = lineRenderer.GetPosition(1);
                labelGo.transform.localPosition = endPos + new Vector3(0.5f, 0.5f, 0);
            }
        }

        private void CleanupVessel(int vesselIndex)
        {
            if (_vesselArrows.TryGetValue(vesselIndex, out var arrows))
            {
                foreach (var arrow in arrows.Values)
                {
                    if (arrow != null)
                        Destroy(arrow);
                }
                _vesselArrows.Remove(vesselIndex);
            }
        }

        void OnDestroy()
        {
            if (_logScaleNoteCanvas != null)
                Destroy(_logScaleNoteCanvas);
        }

        /// <summary>
        /// Simple component to track arrow metadata for label updates.
        /// </summary>
        private class ForceArrowComponent : MonoBehaviour
        {
            public bool isTorque;
        }
    }
}
