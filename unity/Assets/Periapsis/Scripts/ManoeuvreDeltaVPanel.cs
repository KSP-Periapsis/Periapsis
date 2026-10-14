// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using TMPro;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Fixed-orientation Δv gizmo for the selected manoeuvre node (plan 033).
    /// <para>
    /// Six handles — ±prograde, ±normal, ±radial — arranged around a centre in screen space.
    /// Drag a handle outward to add Δv on that axis, inward to remove it. The whole widget is
    /// screen-space and never rotates: the original game's world-space node gizmo turns with the
    /// orbital frame, so the handle you want is regularly edge-on to the camera or hidden behind
    /// the node. Locking the orientation is the entire point of putting this in the UI.
    /// </para>
    /// <para>
    /// The out-of-plane reading that a flat widget cannot give is restored by the burn-direction
    /// arrow <see cref="OrbitLineRenderer"/> draws at the node itself, which is oriented in the
    /// true orbital frame at the node's burn epoch.
    /// </para>
    /// </summary>
    public class ManoeuvreDeltaVPanel : MonoBehaviour
    {
        // ── Tunables ───────────────────────────────────────────────────

        /// <summary>
        /// Base rate: m/s of Δv added per second, per pixel the handle is pulled out.
        /// The handle is a throttle, not a slider — see <see cref="HandleDragUpdate"/>.
        /// </summary>
        public float dragRatePerPixelPerSecond = 2.0f;

        /// <summary>
        /// Pixels of pull at which the rate has doubled. Smaller means it winds up faster.
        /// </summary>
        public float dragAccelPixels = 150f;

        /// <summary>Δv applied by a single click on a handle.</summary>
        public float clickStep = 5f;

        /// <summary>Multiplier applied to a click step while Shift is held.</summary>
        public float coarseMultiplier = 20f;

        /// <summary>Multiplier applied to a click step while Ctrl is held.</summary>
        public float fineMultiplier = 0.1f;

        // ── State ──────────────────────────────────────────────────────

        internal DemoFreePlayHost _host;

        private GameObject _panelGo;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _totalText;
        private readonly TextMeshProUGUI[] _axisReadouts = new TextMeshProUGUI[3];
        private readonly List<DeltaVHandle> _handles = new List<DeltaVHandle>();

        private bool _isDragging;

        /// <summary>True while any handle is being dragged; the map camera holds still.</summary>
        public bool IsDragging { get { return _isDragging; } }

        private const string FlightHudCanvasName = "FlightHudCanvas";

        /// <summary>Axis labels, indexed by component (0 prograde, 1 normal, 2 radial).</summary>
        private static readonly string[] AxisNames = { "prograde", "normal", "radial" };

        // ── Lifecycle ──────────────────────────────────────────────────

        private void OnEnable()
        {
            _host = GetComponent<DemoFreePlayHost>();
            if (_host == null)
                _host = FindFirstObjectByType<DemoFreePlayHost>();
            EnsureBuilt();
        }

        private void OnDisable()
        {
            if (_panelGo != null)
                Destroy(_panelGo);
            _panelGo = null;
            _handles.Clear();
        }

        /// <summary>
        /// Build onto the flight HUD's canvas, retrying until it exists. MonoBehaviour start
        /// order across scene objects is unspecified (the caution
        /// <c>PlacementController.PreviewRenderer</c> records), so a one-shot attempt in
        /// <c>OnEnable</c> silently does nothing whenever this wakes before
        /// <see cref="FlightHud"/> builds its canvas. The navball owns a separate overlay canvas
        /// on its own camera, so the HUD canvas is matched by name rather than taking the first.
        /// </summary>
        private void EnsureBuilt()
        {
            if (_panelGo != null)
                return;

            Canvas target = null;
            // InstanceID order preserves the old FindObjectsOfType behaviour, which this loop
            // depends on: the fallback below is "the first canvas seen".
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.InstanceID))
            {
                if (c == null) continue;
                if (c.gameObject.name == FlightHudCanvasName)
                {
                    target = c;
                    break;
                }
                if (target == null)
                    target = c;
            }

            if (target == null)
                return;

            BuildPanel(target.transform);
        }

        // ── Construction ───────────────────────────────────────────────

        private void BuildPanel(Transform canvasTransform)
        {
            _panelGo = new GameObject("ManoeuvreDeltaVPanel");
            _panelGo.transform.SetParent(canvasTransform, false);
            var panelRect = _panelGo.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 0.5f);
            panelRect.anchorMax = new Vector2(0f, 0.5f);
            panelRect.pivot = new Vector2(0f, 0.5f);
            panelRect.anchoredPosition = new Vector2(24f, 0f);
            panelRect.sizeDelta = new Vector2(315f, 408f);

            var bg = _panelGo.AddComponent<Image>();
            bg.color = UiTheme.PanelBgStrong;
            UiKit.Surface(bg);

            _titleText = CreateLabel(_panelGo.transform, "Title", "delta-v", UiTheme.FontSmall,
                UiTheme.Accent);
            var titleRect = _titleText.rectTransform;
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.anchoredPosition = new Vector2(0f, -6f);
            titleRect.sizeDelta = new Vector2(0f, 24f);
            _titleText.alignment = TextAlignmentOptions.Center;

            // Prev / next node navigation buttons flanking the title.
            BuildNavButton(_panelGo.transform, "Btn_PrevNode", "<", new Vector2(6f, -6f), OnPrevNodeClicked);
            BuildNavButton(_panelGo.transform, "Btn_NextNode", ">", new Vector2(-6f, -6f), OnNextNodeClicked, rightAligned: true);

            // The gizmo: a centre hub with six handles around it. Screen directions are fixed.
            var gizmo = new GameObject("Gizmo");
            gizmo.transform.SetParent(_panelGo.transform, false);
            var gizmoRect = gizmo.AddComponent<RectTransform>();
            gizmoRect.anchorMin = new Vector2(0.5f, 1f);
            gizmoRect.anchorMax = new Vector2(0.5f, 1f);
            gizmoRect.pivot = new Vector2(0.5f, 1f);
            gizmoRect.anchoredPosition = new Vector2(0f, -33f);
            gizmoRect.sizeDelta = new Vector2(225f, 225f);

            const float r = 78f;
            var diag = r * 0.7071f;

            // Prograde on the horizontal, normal on the vertical, radial on the diagonal, so
            // no two axes share a screen direction and a drag is never ambiguous.
            AddHandle(gizmoRect, 0, +1, new Vector2(r, 0f), new Vector2(1f, 0f), "pro+",
                UiTheme.DeltaVPrograde);
            AddHandle(gizmoRect, 0, -1, new Vector2(-r, 0f), new Vector2(-1f, 0f), "pro-",
                UiTheme.DeltaVPrograde);
            AddHandle(gizmoRect, 1, +1, new Vector2(0f, r), new Vector2(0f, 1f), "nrm+",
                UiTheme.DeltaVNormal);
            AddHandle(gizmoRect, 1, -1, new Vector2(0f, -r), new Vector2(0f, -1f), "nrm-",
                UiTheme.DeltaVNormal);
            AddHandle(gizmoRect, 2, +1, new Vector2(diag, diag), new Vector2(0.7071f, 0.7071f), "rad+",
                UiTheme.DeltaVRadial);
            AddHandle(gizmoRect, 2, -1, new Vector2(-diag, -diag), new Vector2(-0.7071f, -0.7071f), "rad-",
                UiTheme.DeltaVRadial);

            // Numeric readouts below the gizmo.
            for (int i = 0; i < 3; i++)
            {
                var t = CreateLabel(_panelGo.transform, "Readout_" + AxisNames[i], "", UiTheme.FontSmall, UiTheme.Text);
                var rect = t.rectTransform;
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(1f, 1f);
                rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = new Vector2(0f, -270f - i * 21f);
                rect.sizeDelta = new Vector2(-18f, 21f);
                t.alignment = TextAlignmentOptions.Left;
                _axisReadouts[i] = t;
            }

            _totalText = CreateLabel(_panelGo.transform, "Total", "", UiTheme.FontSmall,
                UiTheme.Good);
            var totalRect = _totalText.rectTransform;
            totalRect.anchorMin = new Vector2(0f, 1f);
            totalRect.anchorMax = new Vector2(1f, 1f);
            totalRect.pivot = new Vector2(0.5f, 1f);
            totalRect.anchoredPosition = new Vector2(0f, -339f);
            totalRect.sizeDelta = new Vector2(-18f, 21f);
            _totalText.alignment = TextAlignmentOptions.Left;

            BuildDeleteButton(_panelGo.transform);

            _panelGo.SetActive(false);
        }


        /// <summary>
        /// Delete the selected node straight from the panel, so removal does not depend on
        /// finding and right-clicking the marker out in the map.
        /// </summary>
        private void BuildDeleteButton(Transform parent)
        {
            var go = new GameObject("Btn_Delete");
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -363f);
            rect.sizeDelta = new Vector2(105f, 30f);

            var img = go.AddComponent<Image>();
            img.color = UiTheme.Danger;
            img.raycastTarget = true;

            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            button.transition = Selectable.Transition.ColorTint;
            var colours = button.colors;
            colours.normalColor = Color.white;
            colours.highlightedColor = new Color(1.3f, 1.3f, 1.3f, 1f);
            colours.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            button.colors = colours;
            button.onClick.AddListener(OnDeleteClicked);

            // Label on a CHILD: Image and TextMeshProUGUI are both Graphics and Unity allows
            // only one per GameObject.
            var text = CreateLabel(go.transform, "Label", "delete node", UiTheme.FontSmall, UiTheme.Text);
            var textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
        }

        private void OnDeleteClicked()
        {
            if (_isDragging)
                CancelAllDrags();
            _host?.Session?.RemoveSelectedManoeuvre();
        }

        private void OnPrevNodeClicked()
        {
            if (_isDragging)
                CancelAllDrags();
            _host?.Session?.ManoeuvrePlan?.SelectPrevious();
        }

        private void OnNextNodeClicked()
        {
            if (_isDragging)
                CancelAllDrags();
            _host?.Session?.ManoeuvrePlan?.SelectNext();
        }

        private void BuildNavButton(Transform parent, string name, string label,
            Vector2 anchoredPos, UnityEngine.Events.UnityAction onClick, bool rightAligned = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = rightAligned ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
            rect.anchorMax = rightAligned ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
            rect.pivot = rightAligned ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = new Vector2(30f, 24f);

            var img = go.AddComponent<Image>();
            img.color = Color.white; // the ColorBlock carries the face colour
            UiKit.Round(img);
            img.raycastTarget = true;

            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            button.transition = Selectable.Transition.ColorTint;
            var colours = button.colors;
            colours.normalColor = UiTheme.ButtonIdle;
            colours.highlightedColor = UiTheme.ButtonHover;
            colours.pressedColor = UiTheme.ButtonPressed;
            button.colors = colours;
            button.onClick.AddListener(onClick);

            var text = CreateLabel(go.transform, "Label", label, UiTheme.FontSmall, UiTheme.Text);
            var textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
        }

        private void AddHandle(RectTransform parent, int component, int sign,
            Vector2 offset, Vector2 screenDir, string label, Color colour)
        {
            var go = new GameObject("Handle_" + label);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = offset;
            rect.sizeDelta = new Vector2(57f, 33f);

            var img = go.AddComponent<Image>();
            img.color = new Color(colour.r * 0.35f, colour.g * 0.35f, colour.b * 0.35f, 0.95f);

            // Label on a CHILD: Image and TextMeshProUGUI are both Graphics, and Unity allows
            // only one Graphic per GameObject.
            var text = CreateLabel(go.transform, "Label", label, UiTheme.FontSmall, colour);
            var textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;

            var handle = go.AddComponent<DeltaVHandle>();
            handle.panel = this;
            handle.component = component;
            handle.sign = sign;
            handle.screenDir = screenDir.normalized;
            handle.image = img;
            handle.baseColour = img.color;
            _handles.Add(handle);
        }

        private static TextMeshProUGUI CreateLabel(Transform parent, string name, string content,
            float size, Color colour)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var text = go.AddComponent<TextMeshProUGUI>();
            text.text = content;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = size;
            text.color = colour;
            text.raycastTarget = false;
            return text;
        }

        // ── Per-frame ──────────────────────────────────────────────────

        private void Update()
        {
            if (_panelGo == null)
                EnsureBuilt();

            if (_host?.Session == null || _panelGo == null)
                return;

            var plan = _host.Session.ManoeuvrePlan;
            var selected = plan?.SelectedNode;
            var hasSelection = selected.HasValue;

            if (_panelGo.activeSelf != hasSelection)
                _panelGo.SetActive(hasSelection);

            if (!hasSelection)
            {
                if (_isDragging)
                    CancelAllDrags();
                return;
            }

            var node = selected.Value;

            if (_titleText != null)
                _titleText.text = string.Format("delta-v   node {0}/{1}",
                    plan.SelectedIndex + 1, plan.Count);

            SetReadout(0, node.DeltaVPrograde);
            SetReadout(1, node.DeltaVNormal);
            SetReadout(2, node.DeltaVRadial);

            if (_totalText != null)
            {
                var total = System.Math.Sqrt(
                    node.DeltaVPrograde * node.DeltaVPrograde
                    + node.DeltaVNormal * node.DeltaVNormal
                    + node.DeltaVRadial * node.DeltaVRadial);
                _totalText.text = string.Format("total  {0:F1} m/s", total);
            }

            // A held-still handle must keep winding on, so integrate here rather than in
            // OnDrag (which only fires while the pointer moves).
            if (_isDragging)
            {
                var dt = Time.unscaledDeltaTime;
                for (int i = 0; i < _handles.Count; i++)
                {
                    var h = _handles[i];
                    if (h != null && h.dragging)
                        IntegrateDrag(h, dt);
                }
            }

            // Escape or right-click abandons an in-progress drag and restores the captured Δv.
            if (_isDragging)
            {
                var keyboard = Keyboard.current;
                var mouse = Mouse.current;
                var cancel = (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                    || (mouse != null && mouse.rightButton.wasPressedThisFrame);
                if (cancel)
                {
                    CancelAllDrags();
                    if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                        UiInput.ConsumeEscape();
                }
            }
        }

        private void SetReadout(int index, double value)
        {
            var t = _axisReadouts[index];
            if (t != null)
                t.text = string.Format("{0,-9} {1,8:+0.0;-0.0;0.0}", AxisNames[index], value);
        }

        // ── Handle callbacks ───────────────────────────────────────────

        /// <summary>Δv of the selected node, or null when nothing is selected.</summary>
        private (double pro, double nrm, double rad)? CurrentDeltaV()
        {
            var node = _host?.Session?.ManoeuvrePlan?.SelectedNode;
            if (!node.HasValue)
                return null;
            return (node.Value.DeltaVPrograde, node.Value.DeltaVNormal, node.Value.DeltaVRadial);
        }

        internal void HandleDragBegin(DeltaVHandle handle)
        {
            var dv = CurrentDeltaV();
            if (dv == null)
                return;

            handle.capturedPro = dv.Value.pro;
            handle.capturedNrm = dv.Value.nrm;
            handle.capturedRad = dv.Value.rad;
            handle.accumulated = 0.0;
            handle.pull = 0f;
            handle.dragging = true;
            _isDragging = true;
            handle.Highlight(true);
        }

        /// <summary>
        /// Record how far the handle is pulled. The value is NOT written here: a handle behaves
        /// like a spring-loaded throttle rather than a slider — hold it out and Δv keeps
        /// climbing, pull it further and it climbs faster. Integration therefore happens every
        /// frame in <see cref="IntegrateDrag"/>, not on pointer movement, because OnDrag only
        /// fires while the mouse is actually moving and a held-still handle must keep working.
        /// </summary>
        internal void HandleDragUpdate(DeltaVHandle handle, Vector2 totalPixelDelta)
        {
            if (!handle.dragging)
                return;

            handle.pull = Vector2.Dot(totalPixelDelta, handle.screenDir);
        }

        /// <summary>
        /// Advance the dragged handle's axis by one frame's worth of its current rate.
        /// <para>
        /// The accumulation is NOT clamped at zero: dragging <c>pro+</c> backwards past zero
        /// drives prograde negative (retrograde), which is a valid manoeuvre. The opposite
        /// handle is there for convenience, not as a hard boundary.
        /// </para>
        /// </summary>
        private void IntegrateDrag(DeltaVHandle handle, float dt)
        {
            // Rate grows with pull, so the far end of the gesture winds on much faster than
            // the near end: rate = pull * base * (1 + |pull| / accel).
            var pull = handle.pull;
            var rate = pull * dragRatePerPixelPerSecond
                * (1f + Mathf.Abs(pull) / Mathf.Max(1f, dragAccelPixels));

            handle.accumulated += rate * dt * handle.sign;

            var captured = handle.component == 0 ? handle.capturedPro
                : handle.component == 1 ? handle.capturedNrm
                : handle.capturedRad;

            WriteAxis(handle.component, captured + handle.accumulated, handle);
        }

        internal void HandleDragEnd(DeltaVHandle handle)
        {
            handle.dragging = false;
            handle.Highlight(false);
            RecomputeDragging();
        }

        /// <summary>A click with no drag steps the axis, scaled by Shift (coarse) or Ctrl (fine).</summary>
        internal void HandleClick(DeltaVHandle handle)
        {
            var dv = CurrentDeltaV();
            if (dv == null)
                return;

            var keyboard = Keyboard.current;
            var step = clickStep;
            if (keyboard != null)
            {
                if (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed)
                    step *= coarseMultiplier;
                else if (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed)
                    step *= fineMultiplier;
            }

            var current = handle.component == 0 ? dv.Value.pro
                : handle.component == 1 ? dv.Value.nrm
                : dv.Value.rad;

            WriteAxis(handle.component, current + step * handle.sign, handle);
        }

        /// <summary>
        /// Write one axis absolutely, carrying the other two across unchanged.
        /// The sign convention is shared by drag and click — both multiply by
        /// <c>handle.sign</c> — because two paths disagreeing on sign is a defect this project
        /// has shipped before.
        /// </summary>
        private void WriteAxis(int component, double value, DeltaVHandle handle)
        {
            var dv = CurrentDeltaV();
            if (dv == null)
                return;

            var pro = component == 0 ? value : (handle.dragging ? handle.capturedPro : dv.Value.pro);
            var nrm = component == 1 ? value : (handle.dragging ? handle.capturedNrm : dv.Value.nrm);
            var rad = component == 2 ? value : (handle.dragging ? handle.capturedRad : dv.Value.rad);

            _host.Session.SetManoeuvreNodeDeltaV(pro, nrm, rad);
        }

        private void CancelAllDrags()
        {
            for (int i = 0; i < _handles.Count; i++)
            {
                var h = _handles[i];
                if (h == null || !h.dragging)
                    continue;
                _host?.Session?.SetManoeuvreNodeDeltaV(h.capturedPro, h.capturedNrm, h.capturedRad);
                h.dragging = false;
                h.Highlight(false);
            }
            _isDragging = false;
        }

        private void RecomputeDragging()
        {
            for (int i = 0; i < _handles.Count; i++)
                if (_handles[i] != null && _handles[i].dragging)
                {
                    _isDragging = true;
                    return;
                }
            _isDragging = false;
        }

        // ── Handle behaviour ───────────────────────────────────────────

        /// <summary>
        /// One of the six gizmo handles. Drag along its own screen direction to change its axis;
        /// a press that never moves past the slop is treated as a click and steps instead.
        /// </summary>
        public class DeltaVHandle : MonoBehaviour,
            IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
        {
            internal ManoeuvreDeltaVPanel panel;
            internal int component;
            internal int sign;
            internal Vector2 screenDir;
            internal Image image;
            internal Color baseColour;

            internal bool dragging;
            internal float pull;
            internal double accumulated;
            internal double capturedPro;
            internal double capturedNrm;
            internal double capturedRad;

            private Vector2 _startScreenPos;

            internal void Highlight(bool on)
            {
                if (image == null)
                    return;
                image.color = on
                    ? new Color(baseColour.r * 2f, baseColour.g * 2f, baseColour.b * 2f, 1f)
                    : baseColour;
            }

            public void OnBeginDrag(PointerEventData eventData)
            {
                if (panel == null)
                    return;
                _startScreenPos = eventData.position;
                panel.HandleDragBegin(this);
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (panel == null || !dragging)
                    return;
                panel.HandleDragUpdate(this, eventData.position - _startScreenPos);
            }

            public void OnEndDrag(PointerEventData eventData)
            {
                if (panel == null)
                    return;
                panel.HandleDragEnd(this);
            }

            public void OnPointerClick(PointerEventData eventData)
            {
                // Unity does not raise OnPointerClick after a drag, so this is click-only.
                if (panel == null || dragging)
                    return;
                panel.HandleClick(this);
            }
        }
    }
}
