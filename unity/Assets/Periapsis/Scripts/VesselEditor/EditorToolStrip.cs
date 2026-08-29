using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;
using Periapsis.Sim.Craft;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Place / Move / Rotate / Re-Root strip (docs/plans/017c-editor-offset-and-rotate.md).
    /// Re-Root is visible and disabled. Catalogue pick forces Place.
    /// </summary>
    public class EditorToolStrip : MonoBehaviour
    {
        private static readonly Color IdleTint = new Color(0.25f, 0.25f, 0.25f, 1f);
        private static readonly Color OnTint = new Color(0.2f, 0.5f, 0.32f, 1f);

        private VesselEditorController _controller;
        private EditorOffsetGizmo _gizmo;
        private EditorPreviewRenderer _preview;
        private Image _placeImage;
        private Image _moveImage;
        private Image _rotateImage;
        private Image _rerootImage;
        private Image _debugMarkerImage;

        void Start()
        {
            _controller = FindFirstObjectByType<VesselEditorController>();
            _gizmo = _controller != null ? _controller.GetComponent<EditorOffsetGizmo>() : null;
            _preview = _controller != null ? _controller.GetComponent<EditorPreviewRenderer>() : null;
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
            canvas.sortingOrder = 102;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            canvasGo.AddComponent<GraphicRaycaster>();

            var panel = new GameObject("HangarToolPanel");
            panel.transform.SetParent(canvasGo.transform, false);
            var panelRect = panel.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(1f, 1f);
            panelRect.anchorMax = new Vector2(1f, 1f);
            panelRect.pivot = new Vector2(1f, 1f);
            panelRect.anchoredPosition = new Vector2(-12f, -12f);
            panelRect.sizeDelta = new Vector2(340f, 36f);
            var img = panel.AddComponent<Image>();
            img.color = new Color(0.12f, 0.12f, 0.12f, 0.92f);

            var layout = panel.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(6, 6, 5, 5);
            layout.spacing = 4;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            _placeImage = AddButton(panel.transform, "Place", delegate { SetTool(EditorHangarTool.Place); });
            _moveImage = AddButton(panel.transform, "Move", delegate { SetTool(EditorHangarTool.Move); });
            _rotateImage = AddButton(panel.transform, "Rotate", delegate { SetTool(EditorHangarTool.Rotate); });
            _rerootImage = AddButton(panel.transform, "Re-Root", null);
            var rerootButton = _rerootImage.GetComponent<Button>();
            rerootButton.interactable = false;
            _rerootImage.color = new Color(0.18f, 0.18f, 0.18f, 1f);

            var clearImage = AddButton(panel.transform, "Clear", delegate { ClearDraft(); });
            clearImage.color = new Color(0.45f, 0.25f, 0.25f, 1f);

            // Block 9: CoM/CoT debug marker toggle (same yellow/cyan markers Block 8 added to the
            // flight scene, ported here behind a toolstrip button instead of a keypress).
            _debugMarkerImage = AddButton(panel.transform, "CoM/CoT", delegate { ToggleDebugMarkers(); });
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
            SetHighlight(_placeImage, tool == EditorHangarTool.Place);
            SetHighlight(_moveImage, tool == EditorHangarTool.Move);
            SetHighlight(_rotateImage, tool == EditorHangarTool.Rotate);
            // Block 10: the CoM/CoT button was never wired into the highlight logic above, so it
            // always looked identical regardless of state (indistinguishable from disabled).
            SetHighlight(_debugMarkerImage, _preview != null && _preview.DebugMarkersVisible);
        }

        private static Image AddButton(Transform parent, string caption, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(caption);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = IdleTint;
            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            if (onClick != null)
                button.onClick.AddListener(onClick);
            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.text = caption;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = 13;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            return img;
        }

        private static void SetHighlight(Image image, bool on)
        {
            if (image != null)
                image.color = on ? OnTint : IdleTint;
        }
    }
}
