// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

namespace Periapsis.UnityIntegration.Ui
{
    /// <summary>
    /// A single floating uGUI window: title bar (title, optional pin ●, optional ×, drag),
    /// optional world-anchor follow, and a content area that sizes to its rows.
    /// Created and managed by <see cref="UiWindows"/>.
    /// <para>
    /// Positions are canvas units on the 1920×1080 window canvas, origin bottom-left, and the
    /// root's pivot is its top-left corner. Callers speak screen pixels (Input System
    /// convention, origin bottom-left); <see cref="UiWindows"/> converts.
    /// </para>
    /// </summary>
    public class UiWindow
    {
        /// <summary>Display title.</summary>
        public string Title { get; private set; }

        /// <summary>Root RectTransform — the entire window including the title bar.</summary>
        public RectTransform Root { get; private set; }

        /// <summary>Content area — callers add rows here.</summary>
        public RectTransform Content { get; private set; }

        /// <summary>Whether the window is pinned (survives click-away).</summary>
        public bool Pinned { get; private set; }

        /// <summary>Whether the user has dragged the window away from its anchor.</summary>
        public bool Detached { get; internal set; }

        /// <summary>Offset in screen pixels from the anchor's projected point to the window's top-left.</summary>
        public Vector2 AnchorOffset { get; internal set; }

        /// <summary>The transform this window follows until detached. Null = no follow.</summary>
        public Transform Anchor { get; internal set; }

        /// <summary>True once the × was pressed or the manager closed the window.</summary>
        public bool CloseRequested { get; internal set; }

        /// <summary>True when the window is modal (drawn over a click-blocking scrim).</summary>
        public bool Modal { get; private set; }

        /// <summary>Kind tag (used for per-kind caps).</summary>
        public string Kind { get; private set; }

        /// <summary>Caller-supplied data (e.g. vessel index and part id).</summary>
        public object UserData;

        /// <summary>True while the root still exists.</summary>
        public bool IsAlive => Root != null && !CloseRequested;

        internal bool NeedsPlacement = true;
        internal GameObject Scrim;

        private Toggle _pinToggle;
        private TextMeshProUGUI _titleText;

        internal static UiWindow Create(Transform parent, string title, string kind, float width,
            bool pinnable, bool closable, bool modal)
        {
            var win = new UiWindow { Title = title, Kind = kind, Modal = modal };

            var rootGo = new GameObject("Window_" + kind);
            rootGo.transform.SetParent(parent, false);
            var root = rootGo.AddComponent<RectTransform>();
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.zero;
            root.pivot = new Vector2(0f, 1f);
            root.sizeDelta = new Vector2(width, UiTheme.TitleBarHeight);
            var bg = rootGo.AddComponent<Image>();
            bg.color = UiTheme.PanelBgStrong;
            UiKit.Surface(bg);
            win.Root = root;

            var layout = rootGo.AddComponent<VerticalLayoutGroup>();
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = rootGo.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var bar = TitleBar(rootGo.transform, title, out win._titleText);
            var drag = bar.gameObject.AddComponent<UiWindowDrag>();
            drag.Window = win;

            if (pinnable)
                win._pinToggle = PinToggle(bar, win);
            if (closable)
                TitleButton(bar, "Close", "×").onClick.AddListener(() => win.CloseRequested = true);

            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(rootGo.transform, false);
            win.Content = contentGo.AddComponent<RectTransform>();
            var contentLayout = contentGo.AddComponent<VerticalLayoutGroup>();
            var pad = (int)UiTheme.Pad2;
            contentLayout.padding = new RectOffset(pad, pad, pad, pad);
            contentLayout.spacing = UiTheme.Pad;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            return win;
        }

        /// <summary>
        /// The shared title-bar look, also used by docked panels that have a title but no window
        /// behaviour (the tool rail's docked panel). Returns the bar; <paramref name="titleText"/> is its label.
        /// </summary>
        public static RectTransform TitleBar(Transform parent, string title, out TextMeshProUGUI titleText)
        {
            var barGo = new GameObject("TitleBar");
            barGo.transform.SetParent(parent, false);
            var bar = barGo.AddComponent<RectTransform>();
            var barImg = barGo.AddComponent<Image>();
            barImg.color = UiTheme.TitleBar;
            UiKit.Round(barImg);
            var le = barGo.AddComponent<LayoutElement>();
            le.minHeight = UiTheme.TitleBarHeight;
            le.preferredHeight = UiTheme.TitleBarHeight;
            // Never grows: a flexible child (a button added to the bar) must not stretch it.
            le.flexibleHeight = 0f;

            var h = barGo.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset((int)UiTheme.Pad2, (int)UiTheme.Pad, 3, 3);
            h.spacing = UiTheme.Pad;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = true;

            titleText = UiKit.Label(barGo.transform, "Title", title, UiTheme.FontTitle, UiTheme.Text,
                TextAlignmentOptions.MidlineLeft);
            titleText.fontStyle = FontStyles.Bold;
            titleText.overflowMode = TextOverflowModes.Truncate; // the default font has no U+2026
            titleText.enableWordWrapping = false;
            var titleLe = titleText.gameObject.GetComponent<LayoutElement>()
                          ?? titleText.gameObject.AddComponent<LayoutElement>();
            titleLe.flexibleWidth = 1f;
            return bar;
        }

        /// <summary>A square title-bar button with a text glyph (also used by <see cref="UiToolRail"/>).</summary>
        internal static Button TitleButton(Transform bar, string name, string glyph)
        {
            var go = new GameObject(name);
            go.transform.SetParent(bar, false);
            var img = go.AddComponent<Image>();
            UiKit.Round(img);
            img.color = UiTheme.TitleButton;
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            var cb = btn.colors;
            cb.normalColor = UiTheme.ButtonIdle;
            cb.highlightedColor = UiTheme.ButtonHover;
            cb.pressedColor = UiTheme.ButtonPressed;
            btn.colors = cb;
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = UiTheme.TitleBarHeight - 6f;
            le.minWidth = UiTheme.TitleBarHeight - 6f;
            var label = UiKit.Label(go.transform, "Glyph", glyph, UiTheme.FontTitle, UiTheme.Text,
                TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
            return btn;
        }

        private static Toggle PinToggle(Transform bar, UiWindow win)
        {
            // U+2022: the default font has no U+25CF.
            var btn = TitleButton(bar, "Pin", "•");
            var go = btn.gameObject;
            var img = (Image)btn.targetGraphic;
            Object.DestroyImmediate(btn);
            var toggle = go.AddComponent<Toggle>();
            toggle.targetGraphic = img;
            var glyph = go.GetComponentInChildren<TextMeshProUGUI>();
            glyph.color = UiTheme.TextDim;
            glyph.fontSize = UiTheme.FontHeading;
            toggle.onValueChanged.AddListener(on =>
            {
                win.Pinned = on;
                glyph.color = on ? UiTheme.Warning : UiTheme.TextDim;
            });
            return toggle;
        }

        private static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
        }

        /// <summary>Set the title text.</summary>
        public void SetTitle(string title)
        {
            Title = title;
            if (_titleText != null)
                _titleText.text = title;
        }

        /// <summary>Set the pinned state (through the toggle when the window is pinnable).</summary>
        public void SetPinned(bool pinned)
        {
            if (_pinToggle != null)
                _pinToggle.isOn = pinned;
            else
                Pinned = pinned;
        }

        /// <summary>Screen-pixel rectangle (origin bottom-left) the window covers.</summary>
        public Rect ScreenRect
        {
            get
            {
                if (Root == null) return Rect.zero;
                var corners = new Vector3[4];
                Root.GetWorldCorners(corners);
                return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
            }
        }

        /// <summary>True when a screen point (origin bottom-left) is inside the window.</summary>
        public bool ContainsScreenPoint(Vector2 screenPoint) =>
            Root != null && RectTransformUtility.RectangleContainsScreenPoint(Root, screenPoint, null);

        /// <summary>Remove all content rows immediately (so a rebuild never lays out twice the rows).</summary>
        public void ClearContent()
        {
            if (Content == null) return;
            for (var i = Content.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(Content.GetChild(i).gameObject);
        }

        internal void DestroyObjects()
        {
            if (Root != null)
                Object.Destroy(Root.gameObject);
            if (Scrim != null)
                Object.Destroy(Scrim);
            Root = null;
            Scrim = null;
        }
    }

    /// <summary>Title-bar drag handler: moving a window detaches it from its anchor.</summary>
    internal class UiWindowDrag : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public UiWindow Window;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (Window?.Root != null)
                Window.Root.SetAsLastSibling();
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Window?.Root == null) return;
            var canvas = Window.Root.GetComponentInParent<Canvas>();
            var scale = canvas != null ? canvas.scaleFactor : 1f;
            Window.Root.anchoredPosition += eventData.delta / scale;
            Window.Detached = true;
        }
    }
}
