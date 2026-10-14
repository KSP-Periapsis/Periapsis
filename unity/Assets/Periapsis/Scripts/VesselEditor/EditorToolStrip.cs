// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;
using Periapsis.Sim.Craft;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Place / Move / Rotate / Re-Root strip (docs/plans/017c-editor-offset-and-rotate.md).
    /// Re-Root is not shown until it is implemented. Catalogue pick forces Place.
    /// </summary>
    public class EditorToolStrip : MonoBehaviour
    {

        private VesselEditorController _controller;
        private EditorOffsetGizmo _gizmo;
        private EditorPreviewRenderer _preview;
        private Button _placeButton;
        private Button _moveButton;
        private Button _rotateButton;
        private Button _debugMarkerButton;
        private Button _crewButton;
        private EditorCrewUI _crew;

        void Start()
        {
            _controller = FindFirstObjectByType<VesselEditorController>();
            _gizmo = _controller != null ? _controller.GetComponent<EditorOffsetGizmo>() : null;
            _preview = _controller != null ? _controller.GetComponent<EditorPreviewRenderer>() : null;
            _crew = _controller != null ? _controller.GetComponent<EditorCrewUI>() : null;
            if (_controller == null)
            {
                Debug.LogError("[Periapsis] EditorToolStrip: VesselEditorController not found.");
                enabled = false;
                return;
            }

            BuildUi();
            Refresh();
        }

        void Update()
        {
            Refresh();
        }

        private void BuildUi()
        {
            var canvasGo = new GameObject("HangarToolCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = UiLayers.EditorTools;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var panel = new GameObject("HangarToolPanel");
            panel.transform.SetParent(canvasGo.transform, false);
            var panelRect = panel.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(1f, 1f);
            panelRect.anchorMax = new Vector2(1f, 1f);
            panelRect.pivot = new Vector2(1f, 1f);
            // Sits inside the 44-unit top bar (EditorSaveLoadUI.TopBarHeight), sized for body text.
            panelRect.anchoredPosition = new Vector2(-12f, -4f);
            panelRect.sizeDelta = new Vector2(660f, 36f);
            var img = panel.AddComponent<Image>();
            img.color = UiTheme.PanelBg;
            UiKit.Surface(img);

            var layout = panel.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(6, 6, 5, 5);
            layout.spacing = 4;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            _placeButton = AddButton(panel.transform, "Place", delegate { SetTool(EditorHangarTool.Place); });
            _moveButton = AddButton(panel.transform, "Move", delegate { SetTool(EditorHangarTool.Move); });
            _rotateButton = AddButton(panel.transform, "Rotate", delegate { SetTool(EditorHangarTool.Rotate); });
            // No Re-Root button until re-rooting is implemented (051): inert chrome read as broken.

            var clearButton = AddButton(panel.transform, "Clear", delegate { ClearDraft(); });
            UiKit.Danger(clearButton);

            // Block 9: CoM/CoT debug marker toggle (same yellow/cyan markers Block 8 added to the
            // flight scene, ported here behind a toolstrip button instead of a keypress).
            _debugMarkerButton = AddButton(panel.transform, "CoM/CoT", delegate { ToggleDebugMarkers(); });

            // Plan 073b: the crew manifest opens as a pinnable window from here.
            _crewButton = AddButton(panel.transform, "Crew", delegate { ToggleCrew(); });
        }

        private void ToggleCrew()
        {
            if (_crew != null)
                _crew.ToggleWindow();
        }

        private void ToggleDebugMarkers()
        {
            if (_preview != null)
                _preview.ToggleDebugMarkers();
        }

        private void SetTool(EditorHangarTool tool)
        {
            if (_controller == null)
                return;
            _controller.Draft.HangarTool = tool;
            Debug.Log("[Periapsis.Move] strip SetTool " + tool + " draft=" + _controller.Draft.HangarTool);
            if (tool == EditorHangarTool.Place && _gizmo != null)
                _gizmo.ClearSelection();
            Refresh();
        }

        private void ClearDraft()
        {
            if (_controller == null)
                return;
            _controller.ClearDraft();
            SetTool(EditorHangarTool.Place);
        }

        private void Refresh()
        {
            if (_controller == null)
                return;
            var tool = _controller.Draft.HangarTool;
            SetHighlight(_placeButton, tool == EditorHangarTool.Place);
            SetHighlight(_moveButton, tool == EditorHangarTool.Move);
            SetHighlight(_rotateButton, tool == EditorHangarTool.Rotate);
            // Block 10: the CoM/CoT button was never wired into the highlight logic above, so it
            // always looked identical regardless of state (indistinguishable from disabled).
            SetHighlight(_debugMarkerButton, _preview != null && _preview.DebugMarkersVisible);
            SetHighlight(_crewButton, _crew != null && _crew.IsWindowOpen);
        }

        private static Button AddButton(Transform parent, string caption, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(caption);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = Color.white; // the ColorBlock carries the face colour
            UiKit.Round(img);
            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            var colors = new ColorBlock
            {
                normalColor = UiTheme.ButtonIdle,
                highlightedColor = UiTheme.ButtonHover,
                pressedColor = UiTheme.ButtonPressed,
                disabledColor = UiTheme.ButtonDisabled,
                colorMultiplier = 1f,
                fadeDuration = 0.1f
            };
            button.colors = colors;
            if (onClick != null)
                button.onClick.AddListener(onClick);
            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.text = caption;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = UiTheme.FontBody;
            text.color = UiTheme.Text;
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            return button;
        }

        private static void SetHighlight(Button button, bool on)
        {
            if (button == null)
                return;
            var colors = button.colors;
            colors.normalColor = on ? UiTheme.AccentOn : UiTheme.ButtonIdle;
            button.colors = colors;
        }
    }
}
