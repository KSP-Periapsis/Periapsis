// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Periapsis.UnityIntegration.Ui
{
    /// <summary>
    /// Owns every open <see cref="UiWindow"/> in the current scene: placement and stagger on open,
    /// anchor follow, clamp to screen, per-kind caps, and the two window canvases (floating windows
    /// on <see cref="UiLayers.Windows"/>, modal windows over a scrim on <see cref="UiLayers.ModalWindows"/>).
    /// <para>
    /// One manager per scene, created on first use and destroyed with the scene, so a window can
    /// never outlive the scene whose objects it shows. Click-away is the caller's decision (only
    /// part windows close on a world click); <see cref="ContainsScreenPoint"/> is the test it uses.
    /// </para>
    /// </summary>
    public class UiWindows : MonoBehaviour
    {
        /// <summary>Gap in canvas units between a staggered window and the one it was pushed past. [H] our choice.</summary>
        public const float StaggerGap = 6f;

        private static UiWindows _instance;

        private readonly List<UiWindow> _windows = new List<UiWindow>();
        private Canvas _canvas;
        private Canvas _modalCanvas;

        /// <summary>The scene's manager, created on first use.</summary>
        public static UiWindows Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("UiWindows");
                    _instance = go.AddComponent<UiWindows>();
                    _instance._canvas = UiKit.Canvas("WindowCanvas", UiLayers.Windows).GetComponent<Canvas>();
                    _instance._canvas.transform.SetParent(go.transform, false);
                    _instance._modalCanvas = UiKit.Canvas("ModalWindowCanvas", UiLayers.ModalWindows).GetComponent<Canvas>();
                    _instance._modalCanvas.transform.SetParent(go.transform, false);
                }
                return _instance;
            }
        }

        /// <summary>Screen pixels per canvas unit on the window canvas (for callers placing windows).</summary>
        public static float Scale => Instance._canvas.scaleFactor;

        /// <summary>True when a manager exists in this scene (lets callers avoid creating one just to ask).</summary>
        public static bool Exists => _instance != null;

        /// <summary>Currently open windows (read-only view).</summary>
        public IReadOnlyList<UiWindow> Windows => _windows;

        void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }

        void LateUpdate()
        {
            // Under the pause menu nothing in a window is clickable (its canvas is below, but
            // the pause panel does not cover the whole screen).
            var raycaster = _canvas.GetComponent<GraphicRaycaster>();
            raycaster.enabled = !SettingsUI.IsPaused;
            _modalCanvas.GetComponent<GraphicRaycaster>().enabled = !SettingsUI.IsPaused;

            for (var i = _windows.Count - 1; i >= 0; i--)
            {
                var w = _windows[i];
                if (w.CloseRequested || w.Root == null)
                {
                    w.DestroyObjects();
                    _windows.RemoveAt(i);
                    continue;
                }

                var canvas = w.Modal ? _modalCanvas : _canvas;
                var scale = canvas.scaleFactor;

                if (w.NeedsPlacement)
                {
                    // Content is added after Open returns, so the real height is only known now.
                    LayoutRebuilder.ForceRebuildLayoutImmediate(w.Root);
                    Stagger(w, scale);
                    w.NeedsPlacement = false;
                }

                if (!w.Detached && w.Anchor != null)
                {
                    var p = AnchorScreenPoint(w.Anchor);
                    if (p.HasValue)
                        w.Root.anchoredPosition = (p.Value + w.AnchorOffset) / scale;
                }

                Clamp(w, canvas);
            }
        }

        /// <summary>
        /// Open a window. Returns null when <paramref name="maxPerKind"/> windows of this kind are open.
        /// </summary>
        /// <param name="title">Title-bar text.</param>
        /// <param name="kind">Kind tag for caps and lookups (e.g. "part").</param>
        /// <param name="width">Width in canvas units (1920×1080 reference).</param>
        /// <param name="screenTopLeft">Top-left corner in screen pixels, origin bottom-left. Null centres it.</param>
        /// <param name="maxPerKind">Most windows of this kind at once; 0 = unlimited.</param>
        /// <param name="pinnable">Show the pin toggle.</param>
        /// <param name="anchor">Follow this transform until the window is dragged.</param>
        /// <param name="closable">Show the × button.</param>
        /// <param name="modal">Draw over a click-blocking scrim, above every floating window.</param>
        public static UiWindow Open(string title, string kind, float width, Vector2? screenTopLeft,
            int maxPerKind = 0, bool pinnable = true, Transform anchor = null,
            bool closable = true, bool modal = false)
        {
            var mgr = Instance;
            if (maxPerKind > 0)
            {
                var count = 0;
                foreach (var w in mgr._windows)
                    if (w.Kind == kind && !w.CloseRequested) count++;
                if (count >= maxPerKind)
                    return null;
            }

            var canvas = modal ? mgr._modalCanvas : mgr._canvas;
            GameObject scrim = null;
            if (modal)
            {
                scrim = new GameObject("Scrim_" + kind);
                scrim.transform.SetParent(canvas.transform, false);
                var r = scrim.AddComponent<RectTransform>();
                r.anchorMin = Vector2.zero;
                r.anchorMax = Vector2.one;
                r.offsetMin = Vector2.zero;
                r.offsetMax = Vector2.zero;
                scrim.AddComponent<Image>().color = UiTheme.Scrim;
            }

            var win = UiWindow.Create(canvas.transform, title, kind, width, pinnable, closable, modal);
            win.Scrim = scrim;

            var scale = canvas.scaleFactor;
            if (screenTopLeft.HasValue)
            {
                win.Root.anchoredPosition = screenTopLeft.Value / scale;
            }
            else
            {
                // Centred: the height is not known yet, so centre the top edge a little above
                // the middle; Clamp keeps it on screen once the content has laid out.
                var size = ((RectTransform)canvas.transform).rect.size;
                win.Root.anchoredPosition = new Vector2((size.x - width) * 0.5f, size.y * 0.75f);
                win.NeedsPlacement = false;
                win.Detached = true;
            }

            if (anchor != null && screenTopLeft.HasValue)
            {
                win.Anchor = anchor;
                var p = AnchorScreenPoint(anchor);
                win.AnchorOffset = p.HasValue ? screenTopLeft.Value - p.Value : Vector2.zero;
            }

            mgr._windows.Add(win);
            return win;
        }

        /// <summary>Close one window.</summary>
        public static void Close(UiWindow window)
        {
            if (window == null || _instance == null) return;
            window.CloseRequested = true;
            if (_instance._windows.Remove(window))
                window.DestroyObjects();
        }

        /// <summary>Close every window.</summary>
        public static void CloseAll()
        {
            if (_instance == null) return;
            foreach (var w in _instance._windows)
            {
                w.CloseRequested = true;
                w.DestroyObjects();
            }
            _instance._windows.Clear();
        }

        /// <summary>The first open window matching a predicate, or null.</summary>
        public static UiWindow Find(System.Predicate<UiWindow> match)
        {
            if (_instance == null) return null;
            foreach (var w in _instance._windows)
                if (!w.CloseRequested && match(w)) return w;
            return null;
        }

        /// <summary>True when a screen point (origin bottom-left) is inside any open window.</summary>
        public static bool ContainsScreenPoint(Vector2 screenPoint)
        {
            if (_instance == null) return false;
            foreach (var w in _instance._windows)
                if (!w.CloseRequested && w.ContainsScreenPoint(screenPoint))
                    return true;
            return false;
        }

        /// <summary>True while a modal window is open (world input should be ignored).</summary>
        public static bool ModalOpen
        {
            get
            {
                if (_instance == null) return false;
                foreach (var w in _instance._windows)
                    if (w.Modal && !w.CloseRequested) return true;
                return false;
            }
        }

        private void Stagger(UiWindow win, float scale)
        {
            // Push the new window below any window it overlaps, repeatedly, so a cluster of
            // part windows opened at one spot reads as a column instead of a stack.
            for (var guard = 0; guard < 16; guard++)
            {
                var moved = false;
                var mine = CanvasRect(win);
                foreach (var other in _windows)
                {
                    if (other == win || other.CloseRequested || other.Root == null || other.Modal != win.Modal)
                        continue;
                    var theirs = CanvasRect(other);
                    if (!mine.Overlaps(theirs))
                        continue;
                    var pos = win.Root.anchoredPosition;
                    pos.y = theirs.yMin - StaggerGap;
                    win.Root.anchoredPosition = pos;
                    moved = true;
                    break;
                }
                if (!moved) break;
            }

            if (win.Anchor != null)
            {
                var p = AnchorScreenPoint(win.Anchor);
                if (p.HasValue)
                    win.AnchorOffset = win.Root.anchoredPosition * scale - p.Value;
            }
        }

        /// <summary>Window rectangle in canvas units, origin bottom-left (root pivot is top-left).</summary>
        private static Rect CanvasRect(UiWindow w)
        {
            var size = w.Root.rect.size;
            var top = w.Root.anchoredPosition;
            return new Rect(top.x, top.y - size.y, size.x, size.y);
        }

        private static void Clamp(UiWindow w, Canvas canvas)
        {
            var area = ((RectTransform)canvas.transform).rect.size;
            var size = w.Root.rect.size;
            var pos = w.Root.anchoredPosition;
            pos.x = Mathf.Clamp(pos.x, 0f, Mathf.Max(0f, area.x - size.x));
            // Keep the whole window on screen when it fits, else at least the title bar.
            var minTop = Mathf.Min(size.y, area.y);
            pos.y = Mathf.Clamp(pos.y, minTop, area.y);
            w.Root.anchoredPosition = pos;
        }

        private static Vector2? AnchorScreenPoint(Transform anchor)
        {
            var cam = Camera.main;
            if (cam == null || anchor == null) return null;
            var sp = cam.WorldToScreenPoint(anchor.position);
            if (sp.z <= 0f) return null;
            return new Vector2(sp.x, sp.y);
        }
    }
}
