// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Periapsis.UnityIntegration.Ui
{
    /// <summary>
    /// Shared uGUI widget factory. Every surface builds its controls through here
    /// so the theme tokens are applied consistently. Replace the duplicated
    /// CreateButton / CreatePanel / CreateText / DefaultButtonSprite helpers that
    /// were copy-pasted across ~12 files.
    /// </summary>
    public static class UiKit
    {
        /// <summary>Called when a kit button is pressed (plan 315: the click sound); set once by the sound player's owner. A button the kit does not build has no click.</summary>
        public static System.Action Clicked { get; set; }

        private static Sprite _defaultButtonSprite;

        /// <summary>Lazy 4×4 white texture used as the default button / image sprite.</summary>
        public static Sprite DefaultButtonSprite
        {
            get
            {
                if (_defaultButtonSprite == null)
                {
                    var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                    var pixels = new Color[16];
                    for (int i = 0; i < pixels.Length; i++)
                        pixels[i] = Color.white;
                    tex.SetPixels(pixels);
                    tex.Apply();
                    _defaultButtonSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
                }
                return _defaultButtonSprite;
            }
        }

        private static Sprite _roundedSprite;
        private static Sprite _roundedTopSprite;
        private static Sprite _roundedBottomSprite;

        /// <summary>
        /// White rounded rectangle, 9-sliced so any size keeps <see cref="UiTheme.CornerRadius"/>
        /// corners. Generated at runtime (no asset dependency), with an anti-aliased edge.
        /// Use with <c>Image.type = Sliced</c>; tint through the Image colour.
        /// </summary>
        public static Sprite RoundedSprite =>
            _roundedSprite != null ? _roundedSprite : (_roundedSprite = MakeRounded(true, true));

        /// <summary>Only the top corners rounded: tabs, which join the page below them.</summary>
        public static Sprite RoundedTopSprite =>
            _roundedTopSprite != null ? _roundedTopSprite : (_roundedTopSprite = MakeRounded(true, false));

        /// <summary>Only the bottom corners rounded: a tab page, which its tabs join from above.</summary>
        public static Sprite RoundedBottomSprite =>
            _roundedBottomSprite != null ? _roundedBottomSprite : (_roundedBottomSprite = MakeRounded(false, true));

        private static Sprite MakeRounded(bool top, bool bottom)
        {
            var r = (int)UiTheme.CornerRadius;
            var size = r * 2 + 4;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var px = new Color[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                // Distance outside the rounded rect from the nearest corner centre; a square
                // edge (top or bottom off) is simply not clamped on that side.
                var fy = y + 0.5f;
                var cx = Mathf.Clamp(x + 0.5f, r, size - r);
                var cy = fy;
                if (bottom && fy < r) cy = r;
                if (top && fy > size - r) cy = size - r;
                var d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (fy - cy) * (fy - cy));
                px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(r - d + 0.5f));
            }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f),
                100f, 0, SpriteMeshType.FullRect, new Vector4(r + 1, r + 1, r + 1, r + 1));
        }

        /// <summary>The shared panel look on an existing Image: rounded corners and a hairline edge.</summary>
        public static void Surface(Image image)
        {
            Round(image);
            var edge = image.GetComponent<Outline>() ?? image.gameObject.AddComponent<Outline>();
            edge.effectColor = UiTheme.PanelEdge;
            edge.effectDistance = new Vector2(1f, -1f);
        }

        /// <summary>Give an Image the rounded, sliced look.</summary>
        public static void Round(Image image)
        {
            image.sprite = RoundedSprite;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1f;
        }

        // ── Canvas ────────────────────────────────────────────────

        /// <summary>
        /// Create a screen-space overlay canvas with the standard 1920×1080 reference
        /// resolution, matchWidthOrHeight 0.5, and a GraphicRaycaster.
        /// </summary>
        /// <param name="name">GameObject name for the canvas root.</param>
        /// <param name="sortingOrder">Sort order — use a <see cref="UiLayers"/> constant.</param>
        public static GameObject Canvas(string name, int sortingOrder)
        {
            var go = new GameObject(name);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            // The scaler only applies its factor on its next update, so a canvas created and
            // used in the same frame (UiWindows on its first Open) would place and clamp at
            // scale 1. Set the same factor the scaler will compute (log-space blend) now.
            var logW = Mathf.Log(Screen.width / scaler.referenceResolution.x, 2f);
            var logH = Mathf.Log(Screen.height / scaler.referenceResolution.y, 2f);
            canvas.scaleFactor = Mathf.Pow(2f, Mathf.Lerp(logW, logH, scaler.matchWidthOrHeight));
            go.AddComponent<GraphicRaycaster>();
            return go;
        }

        // ── Panel ─────────────────────────────────────────────────

        /// <summary>
        /// Translucent dark panel with an Image. Caller adds layout groups as needed.
        /// </summary>
        /// <param name="parent">Parent transform.</param>
        /// <param name="name">GameObject name.</param>
        /// <param name="size">Width × height. Use Vector2.zero for layout-driven sizing.</param>
        /// <param name="strong">Use <see cref="UiTheme.PanelBgStrong"/> instead of <see cref="UiTheme.PanelBg"/>.</param>
        public static GameObject Panel(Transform parent, string name, Vector2 size, bool strong = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            if (size != Vector2.zero)
                rect.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.color = strong ? UiTheme.PanelBgStrong : UiTheme.PanelBg;
            img.raycastTarget = true;
            Surface(img);
            return go;
        }

        // ── Label ─────────────────────────────────────────────────

        /// <summary>
        /// TextMeshProUGUI label. Default colour is <see cref="UiTheme.Text"/> (white).
        /// </summary>
        public static TextMeshProUGUI Label(Transform parent, string name, string text,
            float fontSize = 0f, Color? color = null, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.font = TMP_Settings.defaultFontAsset;
            tmp.fontSize = fontSize > 0f ? fontSize : UiTheme.FontBody;
            tmp.color = color ?? UiTheme.Text;
            tmp.alignment = alignment;
            tmp.raycastTarget = false;
            return tmp;
        }

        // ── Button ────────────────────────────────────────────────

        /// <summary>
        /// Button with themed colour block (idle / hover / pressed / disabled tints).
        /// Returns the Button component so the caller can add onClick listeners.
        /// </summary>
        public static Button Button(Transform parent, string name, string label,
            float minHeight = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);

            var img = go.AddComponent<Image>();
            Round(img);
            img.color = Color.white;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => Clicked?.Invoke());

            var colors = btn.colors;
            colors.normalColor = UiTheme.ButtonIdle;
            colors.highlightedColor = UiTheme.ButtonHover;
            colors.pressedColor = UiTheme.ButtonPressed;
            colors.disabledColor = UiTheme.ButtonDisabled;
            colors.selectedColor = UiTheme.ButtonIdle;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            btn.colors = colors;

            var le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minHeight = minHeight > 0f ? minHeight : UiTheme.ButtonHeight;
            le.preferredHeight = le.minHeight;
            // Never flex vertically: a button inside a taller parent would split the spare height.
            le.flexibleHeight = 0f;

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            var tmp = textGo.AddComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.font = TMP_Settings.defaultFontAsset;
            tmp.fontSize = UiTheme.FontBody;
            tmp.color = UiTheme.Text;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            var textRect = textGo.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            return btn;
        }

        /// <summary>Recolour a kit button as destructive (delete, overwrite, clear).</summary>
        public static void Danger(Button button)
        {
            var c = button.colors;
            c.normalColor = UiTheme.DangerButton;
            c.highlightedColor = UiTheme.DangerButtonHover;
            c.pressedColor = UiTheme.ButtonPressed;
            c.selectedColor = UiTheme.DangerButton;
            button.colors = c;
        }

        // ── Menu item ─────────────────────────────────────────────

        /// <summary>
        /// A flat menu row in the part-window style: no box until hovered, label on the left,
        /// dimmed when not interactable. For lists of actions (start menu, pause menu).
        /// </summary>
        public static Button MenuItem(Transform parent, string name, string label)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var img = go.AddComponent<Image>();
            Round(img);
            img.color = Color.white;
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            var c = btn.colors;
            c.normalColor = UiTheme.MenuItemIdle;
            c.highlightedColor = UiTheme.MenuItemHover;
            c.selectedColor = UiTheme.MenuItemIdle;
            c.pressedColor = UiTheme.ButtonPressed;
            c.disabledColor = UiTheme.MenuItemIdle;
            c.colorMultiplier = 1f;
            c.fadeDuration = 0.06f;
            btn.colors = c;
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = UiTheme.MenuItemHeight;
            le.preferredHeight = UiTheme.MenuItemHeight;
            le.flexibleHeight = 0f;
            le.flexibleWidth = 1f;

            var text = Label(go.transform, "Text", label, UiTheme.FontBody, UiTheme.Text,
                TextAlignmentOptions.MidlineLeft);
            var r = text.rectTransform;
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(UiTheme.Pad2, 0f);
            r.offsetMax = new Vector2(-UiTheme.Pad2, 0f);
            go.AddComponent<UiMenuItemTint>().Init(btn, text);
            return btn;
        }

        // ── Dialog ────────────────────────────────────────────────

        /// <summary>
        /// A centred, docked dialog: strong panel, shared title bar flush at the top, and a padded
        /// content column that sizes to its rows (the dialog's height follows its content).
        /// Returns the dialog root (activate/deactivate it); add rows to <paramref name="content"/>.
        /// </summary>
        public static GameObject Dialog(Transform parent, string name, string title, float width,
            out RectTransform content)
        {
            var root = Panel(parent, name, new Vector2(width, 0f), strong: true);
            var rect = (RectTransform)root.transform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            var v = root.AddComponent<VerticalLayoutGroup>();
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            root.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            if (!string.IsNullOrEmpty(title))
                UiWindow.TitleBar(root.transform, title, out _);

            content = Column(root.transform, "Content", UiTheme.Pad2, UiTheme.Pad2);
            return root;
        }

        /// <summary>A vertical column that sizes its rows from their preferred heights.</summary>
        public static RectTransform Column(Transform parent, string name, float padding, float spacing)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            var v = go.AddComponent<VerticalLayoutGroup>();
            var p = (int)padding;
            v.padding = new RectOffset(p, p, p, p);
            v.spacing = spacing;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            return rect;
        }

        /// <summary>A row of equal-width buttons, <see cref="UiTheme.ButtonHeight"/> tall.</summary>
        public static RectTransform ButtonRow(Transform parent, string name = "ButtonRow")
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            var h = go.AddComponent<HorizontalLayoutGroup>();
            h.spacing = UiTheme.Pad2;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = true;
            h.childForceExpandHeight = true;
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = UiTheme.ButtonHeight;
            le.preferredHeight = UiTheme.ButtonHeight;
            return rect;
        }

        /// <summary>A single-line text input in the theme's look.</summary>
        public static TMP_InputField InputField(Transform parent, string name, string text)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var bg = go.AddComponent<Image>();
            Round(bg);
            bg.color = UiTheme.InputBg;
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = UiTheme.ButtonHeight;
            le.preferredHeight = UiTheme.ButtonHeight;
            le.flexibleWidth = 1f;

            var area = new GameObject("TextArea");
            area.transform.SetParent(go.transform, false);
            var areaRect = area.AddComponent<RectTransform>();
            areaRect.anchorMin = Vector2.zero;
            areaRect.anchorMax = Vector2.one;
            areaRect.offsetMin = new Vector2(UiTheme.Pad2, UiTheme.Pad / 2f);
            areaRect.offsetMax = new Vector2(-UiTheme.Pad2, -UiTheme.Pad / 2f);
            area.AddComponent<RectMask2D>();

            var label = Label(area.transform, "Text", "", UiTheme.FontBody, UiTheme.Text,
                TextAlignmentOptions.MidlineLeft);
            label.enableWordWrapping = false;
            var lr = label.rectTransform;
            lr.anchorMin = Vector2.zero;
            lr.anchorMax = Vector2.one;
            lr.offsetMin = Vector2.zero;
            lr.offsetMax = Vector2.zero;

            var field = go.AddComponent<TMP_InputField>();
            field.textViewport = areaRect;
            field.textComponent = label;
            field.targetGraphic = bg;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.selectionColor = UiTheme.Selection;
            field.caretColor = UiTheme.Text;
            field.text = text;
            return field;
        }

        // ── Toggle ────────────────────────────────────────────────

        /// <summary>
        /// A button that stays lit while on (<see cref="UiTheme.AccentOn"/> face), used for tool
        /// and mode toggles. Returns the Toggle; listen on <c>onValueChanged</c>.
        /// </summary>
        public static Toggle Toggle(Transform parent, string name, string label, bool isOn = false,
            float minHeight = 0f)
        {
            var btn = Button(parent, name, label, minHeight);
            var go = btn.gameObject;
            var img = (Image)btn.targetGraphic;
            Object.DestroyImmediate(btn);
            var toggle = go.AddComponent<Toggle>();
            toggle.targetGraphic = img;
            var colors = toggle.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colors.selectedColor = Color.white;
            colors.colorMultiplier = 1f;
            toggle.colors = colors;
            System.Action<bool> paint = on => img.color = on ? UiTheme.AccentOn : UiTheme.ButtonIdle;
            toggle.onValueChanged.AddListener(on => paint(on));
            toggle.isOn = isOn;
            paint(isOn);
            return toggle;
        }

        // ── Divider ───────────────────────────────────────────────

        /// <summary>Thin horizontal divider line.</summary>
        public static GameObject Divider(Transform parent, string name = "Divider", float height = 1f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(0f, height);
            var img = go.AddComponent<Image>();
            img.color = UiTheme.Divider;
            img.raycastTarget = false;
            var le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.preferredHeight = height;
            return go;
        }

        // ── Bar ───────────────────────────────────────────────────

        /// <summary>Outline width of a bar's label (TMP units, 0–1). [H] our choice.</summary>
        public const float BarLabelOutlineWidth = 0.3f;

        /// <summary>Outline colour of a bar's label. [H] our choice.</summary>
        public static readonly Color32 BarLabelOutlineColor = new Color32(0, 0, 0, 220);

        /// <summary>
        /// Horizontal fill bar with an optional label. Fill fraction 0–1.
        /// Returns the fill Image so the caller can update the fraction later.
        /// </summary>
        public static (GameObject root, Image fill, TextMeshProUGUI label) Bar(
            Transform parent, string name, float fraction, string label,
            Color? fillColor = null)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            var rootRect = root.AddComponent<RectTransform>();
            rootRect.sizeDelta = new Vector2(0f, UiTheme.BarHeight);
            var rootImg = root.AddComponent<Image>();
            Round(rootImg);
            rootImg.color = UiTheme.BarTrack;
            var rootLe = root.AddComponent<LayoutElement>();
            rootLe.flexibleWidth = 1f;
            rootLe.preferredHeight = UiTheme.BarHeight;
            rootLe.minHeight = UiTheme.BarHeight;

            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(root.transform, false);
            var fillRect = fillGo.AddComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            var fillImg = fillGo.AddComponent<Image>();
            fillImg.color = fillColor ?? UiTheme.Good;
            fillImg.raycastTarget = false;

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(root.transform, false);
            var labelRect = labelGo.AddComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(4f, 0f);
            labelRect.offsetMax = new Vector2(-4f, 0f);
            var tmp = labelGo.AddComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.font = TMP_Settings.defaultFontAsset;
            tmp.fontSize = UiTheme.FontSmall;
            tmp.color = UiTheme.Text;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.raycastTarget = false;
            // The label sits over both the light fill and the dark track; a dark outline keeps it
            // readable on either.
            tmp.outlineWidth = BarLabelOutlineWidth;
            tmp.outlineColor = BarLabelOutlineColor;

            return (root, fillImg, tmp);
        }

        // ── Slider ────────────────────────────────────────────────

        /// <summary>Coarse slider step: the notches drawn on the track. [H] our choice.</summary>
        public const float SliderStep = 0.05f;

        /// <summary>Slider step while Shift is held. [H] our choice.</summary>
        public const float SliderFineStep = 0.01f;

        /// <summary>Notch colour. [H] our choice.</summary>
        public static readonly Color SliderNotchColor = new Color(0f, 0f, 0f, 0.45f);

        /// <summary>Handle width in canvas units. [H] our choice.</summary>
        public const float SliderHandleWidth = 10f;

        /// <summary>
        /// Horizontal 0–1 slider drawn like <see cref="Bar"/> (track, accent fill, label inside),
        /// with a notch every <see cref="SliderStep"/>. Values snap to that step, or to
        /// <see cref="SliderFineStep"/> while Shift is held. <paramref name="onChanged"/> gets the
        /// snapped value, once per change; <paramref name="format"/> turns it into the label.
        /// </summary>
        public static Slider Slider(Transform parent, string name, float value,
            System.Func<float, string> format, System.Action<float> onChanged)
        {
            var (root, fill, label) = Bar(parent, name, value, format(value), UiTheme.BarFill);
            root.GetComponent<Image>().raycastTarget = true;

            // Notches, under the label.
            for (var i = 1; i * SliderStep < 1f - 1e-4f; i++)
            {
                var tick = new GameObject("Notch" + i);
                tick.transform.SetParent(root.transform, false);
                tick.transform.SetSiblingIndex(fill.transform.GetSiblingIndex() + 1);
                var r = tick.AddComponent<RectTransform>();
                var x = i * SliderStep;
                r.anchorMin = new Vector2(x, i % 5 == 0 ? 0f : 0.65f);
                r.anchorMax = new Vector2(x, 1f);
                r.sizeDelta = new Vector2(1f, 0f);
                var img = tick.AddComponent<Image>();
                img.color = SliderNotchColor; // dark and translucent: reads on fill and track alike
                img.raycastTarget = false;
            }

            var handleArea = new GameObject("HandleArea");
            handleArea.transform.SetParent(root.transform, false);
            var areaRect = handleArea.AddComponent<RectTransform>();
            areaRect.anchorMin = Vector2.zero;
            areaRect.anchorMax = Vector2.one;
            areaRect.offsetMin = Vector2.zero;
            areaRect.offsetMax = Vector2.zero;
            var handle = new GameObject("Handle");
            handle.transform.SetParent(handleArea.transform, false);
            var handleRect = handle.AddComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(SliderHandleWidth, 0f);
            var handleImg = handle.AddComponent<Image>();
            Round(handleImg);
            handleImg.color = UiTheme.Text;

            var slider = root.AddComponent<UnityEngine.UI.Slider>();
            slider.fillRect = (RectTransform)fill.transform;
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImg;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.SetValueWithoutNotify(Mathf.Clamp01(value));

            var state = root.AddComponent<UiSliderState>();
            state.Last = Mathf.Clamp01(value);
            state.Label = label;
            state.Format = format;
            slider.onValueChanged.AddListener(v =>
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                var fine = kb != null && kb.shiftKey.isPressed;
                var step = fine ? SliderFineStep : SliderStep;
                var snapped = Mathf.Clamp01(Mathf.Round(v / step) * step);
                slider.SetValueWithoutNotify(snapped);
                if (Mathf.Abs(snapped - state.Last) < 1e-5f) return;
                state.Last = snapped;
                label.text = format(snapped);
                onChanged(snapped);
            });
            return slider;
        }

        /// <summary>
        /// Set a <see cref="Slider"/>'s value and label from outside (a data refresh) without firing
        /// its callback. Left alone while the user is dragging it, so a refresh never fights a drag.
        /// </summary>
        public static void SetSliderValue(UnityEngine.UI.Slider slider, float value, string labelText)
        {
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var state = slider.GetComponent<UiSliderState>();
            if (mouse != null && mouse.leftButton.isPressed
                && UnityEngine.EventSystems.EventSystem.current != null
                && UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject == slider.gameObject)
                return;
            value = Mathf.Clamp01(value);
            slider.SetValueWithoutNotify(value);
            if (state != null)
            {
                state.Last = value;
                if (state.Label != null && state.Label.text != labelText) state.Label.text = labelText;
            }
        }

        /// <summary>
        /// A centred, spring-loaded rate slider (<see cref="UiSpringSlider"/>): the track of a
        /// <see cref="Bar"/> with a centre mark and the slider handle, no fill, no snapping.
        /// <paramref name="onHold"/> gets (rate, dt) every frame it is held off centre.
        /// </summary>
        public static UiSpringSlider SpringSlider(Transform parent, string name, double maxRate,
            System.Action<double, float> onHold)
        {
            var (root, fill, label) = Bar(parent, name, 0f, "");
            root.GetComponent<Image>().raycastTarget = true;
            // The spring slider shows neither fill nor label: hide them.
            fill.gameObject.SetActive(false);
            label.gameObject.SetActive(false);

            var mark = new GameObject("Centre");
            mark.transform.SetParent(root.transform, false);
            var markRect = mark.AddComponent<RectTransform>();
            markRect.anchorMin = new Vector2(0.5f, 0f);
            markRect.anchorMax = new Vector2(0.5f, 1f);
            markRect.sizeDelta = new Vector2(1f, 0f);
            var markImg = mark.AddComponent<Image>();
            markImg.color = SliderNotchColor;
            markImg.raycastTarget = false;

            var handleArea = new GameObject("HandleArea");
            handleArea.transform.SetParent(root.transform, false);
            var areaRect = handleArea.AddComponent<RectTransform>();
            areaRect.anchorMin = Vector2.zero;
            areaRect.anchorMax = Vector2.one;
            areaRect.offsetMin = new Vector2(SliderHandleWidth * 0.5f, 0f);
            areaRect.offsetMax = new Vector2(-SliderHandleWidth * 0.5f, 0f);
            var handle = new GameObject("Handle");
            handle.transform.SetParent(handleArea.transform, false);
            var handleRect = handle.AddComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(SliderHandleWidth, 0f);
            var handleImg = handle.AddComponent<Image>();
            Round(handleImg);
            handleImg.color = UiTheme.Text;

            var slider = root.AddComponent<UnityEngine.UI.Slider>();
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImg;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            slider.minValue = -1f;
            slider.maxValue = 1f;
            slider.SetValueWithoutNotify(0f);

            var spring = root.AddComponent<UiSpringSlider>();
            spring.Slider = slider;
            spring.MaxRate = maxRate;
            spring.OnHold = onHold;
            return spring;
        }

        /// <summary>Update a <see cref="Bar"/>'s fill and label in place.</summary>
        public static void SetBar(Transform bar, float fraction, string labelText)
        {
            var fill = bar.Find("Fill") as RectTransform;
            if (fill != null) fill.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);
            var lab = bar.Find("Label");
            var tmp = lab != null ? lab.GetComponent<TextMeshProUGUI>() : null;
            if (tmp != null && labelText != null && tmp.text != labelText) tmp.text = labelText;
        }

        // ── ScrollList ────────────────────────────────────────────

        /// <summary>
        /// Vertical scroll view with a content area that has a VerticalLayoutGroup
        /// and ContentSizeFitter. Returns the content transform so the caller can
        /// add items to it.
        /// </summary>
        public static (GameObject root, Transform content) ScrollList(
            Transform parent, string name, float spacing = 0f)
        {
            var scrollGo = new GameObject(name);
            scrollGo.transform.SetParent(parent, false);
            var scrollRect = scrollGo.AddComponent<ScrollRect>();
            scrollGo.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.scrollSensitivity = UiTheme.ScrollStep;

            var viewport = new GameObject("Viewport");
            viewport.transform.SetParent(scrollGo.transform, false);
            var vpRect = viewport.AddComponent<RectTransform>();
            vpRect.anchorMin = Vector2.zero;
            vpRect.anchorMax = Vector2.one;
            vpRect.offsetMin = Vector2.zero;
            vpRect.offsetMax = Vector2.zero;
            viewport.AddComponent<Image>().color = Color.white;
            viewport.AddComponent<Mask>().showMaskGraphic = false;
            scrollRect.viewport = vpRect;

            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(viewport.transform, false);
            var cRect = contentGo.AddComponent<RectTransform>();
            cRect.anchorMin = new Vector2(0f, 1f);
            cRect.anchorMax = new Vector2(1f, 1f);
            cRect.pivot = new Vector2(0.5f, 1f);
            cRect.offsetMin = new Vector2(0f, -2000f);
            cRect.offsetMax = Vector2.zero;
            var layout = contentGo.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.childControlWidth = true;
            layout.childControlHeight = true; // rows size from their LayoutElement / text
            var fitter = contentGo.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scrollRect.content = cRect;

            return (scrollGo, contentGo.transform);
        }
    }

    /// <summary>Dims a menu item's label while its button is not interactable.</summary>
    internal class UiMenuItemTint : MonoBehaviour
    {
        private Button _button;
        private TextMeshProUGUI _label;
        private bool _last = true;

        public void Init(Button button, TextMeshProUGUI label)
        {
            _button = button;
            _label = label;
            Apply();
        }

        void Update()
        {
            if (_button != null && _button.interactable != _last)
                Apply();
        }

        private void Apply()
        {
            _last = _button.interactable;
            _label.color = _last ? UiTheme.Text : UiTheme.TextDisabled;
        }
    }

    /// <summary>Per-slider state behind <see cref="UiKit.Slider"/>: last snapped value and its label.</summary>
    public sealed class UiSliderState : MonoBehaviour
    {
        public float Last;
        public TextMeshProUGUI Label;
        public System.Func<float, string> Format;
    }
}
