using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;
using Periapsis.Sim.Craft;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Code-built Mirror / Radial / Snap strip for the vessel editor
    /// (docs/plans/017b-editor-symmetry.md). X cycles count, R flips mode, C toggles hull snap.
    /// </summary>
    public class SymmetryToolbar : MonoBehaviour
    {
        private static readonly Color IdleTint = new Color(0.25f, 0.25f, 0.25f, 1f);
        private static readonly Color OnTint = new Color(0.2f, 0.5f, 0.32f, 1f);

        private VesselEditorController _controller;
        private TextMeshProUGUI _label;
        private Image _mirrorButtonImage;
        private Image _radialButtonImage;
        private Image _snapButtonImage;
        private readonly Dictionary<int, GameObject> _countButtons = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, Image> _countButtonImages = new Dictionary<int, Image>();

        void Start()
        {
            _controller = FindFirstObjectByType<VesselEditorController>();
            if (_controller == null)
            {
                Debug.LogError("[Periapsis] SymmetryToolbar: VesselEditorController not found.");
                enabled = false;
                return;
            }

            BuildUi();
            RefreshLabel();
        }

        void Update()
        {
            if (_controller == null)
                return;
            var keyboard = Keyboard.current;
            if (keyboard == null)
                return;
            if (keyboard[InputBindings.Editor.SymmetryCycleCount].wasPressedThisFrame)
            {
                _controller.Draft.CycleCount();
                RefreshLabel();
            }

            if (keyboard[InputBindings.Editor.SymmetryToggleMethod].wasPressedThisFrame)
            {
                _controller.Draft.ToggleMethod();
                RefreshLabel();
            }

            if (keyboard[InputBindings.Editor.ToggleSurfaceSnap].wasPressedThisFrame)
            {
                _controller.Draft.ToggleSurfaceSnap();
                RefreshLabel();
            }
        }

        private void BuildUi()
        {
            var canvasGo = new GameObject("SymmetryCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 101;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            canvasGo.AddComponent<GraphicRaycaster>();

            var panel = new GameObject("SymmetryPanel");
            panel.transform.SetParent(canvasGo.transform, false);
            var panelRect = panel.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(1f, 1f);
            panelRect.anchorMax = new Vector2(1f, 1f);
            panelRect.pivot = new Vector2(1f, 1f);
            panelRect.anchoredPosition = new Vector2(-12f, -56f);
            panelRect.sizeDelta = new Vector2(340f, 102f);
            var img = panel.AddComponent<Image>();
            img.color = new Color(0.12f, 0.12f, 0.12f, 0.92f);

            var layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(8, 8, 6, 6);
            layout.spacing = 4;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // "rev3" is a deliberately loud marker so a build/reload can be confirmed visually
            // in-Editor before trusting any behavioural bug report against this code.
            var title = CreateLabel(panel.transform, "SymmetryTitle", "Symmetry  (X count, R mode, C snap)", 16, FontStyles.Bold);
            var titleLe = title.gameObject.AddComponent<LayoutElement>();
            titleLe.preferredHeight = 22;

            var modeRow = new GameObject("ModeButtons");
            modeRow.transform.SetParent(panel.transform, false);
            var modeLayout = modeRow.AddComponent<HorizontalLayoutGroup>();
            modeLayout.spacing = 4;
            modeLayout.childForceExpandWidth = true;
            modeLayout.childForceExpandHeight = true;
            var modeLe = modeRow.AddComponent<LayoutElement>();
            modeLe.preferredHeight = 26;

            _mirrorButtonImage = AddButton(modeRow.transform, "Mirror", delegate { SetTool(EditorSymmetryMethod.Mirror); });
            _radialButtonImage = AddButton(modeRow.transform, "Radial", delegate { SetTool(EditorSymmetryMethod.Radial); });
            _snapButtonImage = AddButton(modeRow.transform, "Snap", delegate { ToggleSnap(); });

            var countRow = new GameObject("CountButtons");
            countRow.transform.SetParent(panel.transform, false);
            var countLayout = countRow.AddComponent<HorizontalLayoutGroup>();
            countLayout.spacing = 4;
            countLayout.childForceExpandWidth = true;
            countLayout.childForceExpandHeight = true;
            var countLe = countRow.AddComponent<LayoutElement>();
            countLe.preferredHeight = 26;

            AddCountButton(countRow.transform, 1);
            AddCountButton(countRow.transform, 2);
            AddCountButton(countRow.transform, 3);
            AddCountButton(countRow.transform, 4);
            AddCountButton(countRow.transform, 6);
            AddCountButton(countRow.transform, 8);

            _label = CreateLabel(panel.transform, "SymmetryState", "", 14, FontStyles.Normal);
            var labelLe = _label.gameObject.AddComponent<LayoutElement>();
            labelLe.preferredHeight = 18;
        }

        private void SetTool(EditorSymmetryMethod method)
        {
            if (_controller == null)
                return;
            _controller.Draft.ToolMethod = method;
            RefreshLabel();
        }

        private void SetCount(int count)
        {
            if (_controller == null)
                return;
            _controller.Draft.RadialCount = count;
            RefreshLabel();
        }

        private void ToggleSnap()
        {
            if (_controller == null)
                return;
            _controller.Draft.ToggleSurfaceSnap();
            RefreshLabel();
        }

        private void RefreshLabel()
        {
            UpdateCountButtonVisibility();
            if (_controller == null)
                return;
            var draft = _controller.Draft;
            var extras = draft.RadialCount > 1;
            SetHighlight(_mirrorButtonImage, extras && draft.ToolMethod == EditorSymmetryMethod.Mirror);
            SetHighlight(_radialButtonImage, extras && draft.ToolMethod == EditorSymmetryMethod.Radial);
            SetHighlight(_snapButtonImage, draft.SurfaceSnap);
            foreach (var kv in _countButtonImages)
                SetHighlight(kv.Value, kv.Key == draft.RadialCount);

            if (_label == null)
                return;
            var snap = draft.SurfaceSnap ? ", snap 8" : "";
            if (draft.RadialCount <= 1)
            {
                _label.text = "x1" + (draft.SurfaceSnap ? " (snap 8)" : "");
                return;
            }

            var mode = draft.ToolMethod == EditorSymmetryMethod.Radial ? "Radial" : "Mirror";
            var about = draft.ToolMethod == EditorSymmetryMethod.Radial
                ? "same-side 180"
                : "even split around target";
            _label.text = mode + " x" + draft.RadialCount + " (" + about + snap + ")";
        }

        /// <summary>Radial only ever shows counts 1/2 (docs/plans/017b §4); Mirror shows all six.</summary>
        private void UpdateCountButtonVisibility()
        {
            if (_controller == null)
                return;
            var radial = _controller.Draft.ToolMethod == EditorSymmetryMethod.Radial;
            foreach (var kv in _countButtons)
            {
                if (kv.Value == null)
                    continue;
                kv.Value.SetActive(!radial || kv.Key <= 2);
            }
        }

        private void AddCountButton(Transform parent, int count)
        {
            var image = AddButton(parent, count.ToString(), delegate { SetCount(count); });
            _countButtons[count] = image.gameObject;
            _countButtonImages[count] = image;
        }

        private static Image AddButton(Transform parent, string caption, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(caption);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = IdleTint;
            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            button.onClick.AddListener(onClick);
            var text = CreateLabel(go.transform, "Text", caption, 13, FontStyles.Normal);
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

        private static TextMeshProUGUI CreateLabel(Transform parent, string name, string content, float fontSize, FontStyles style)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.text = content;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return text;
        }
    }
}
