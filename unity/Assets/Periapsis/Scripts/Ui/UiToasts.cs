// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;

namespace Periapsis.UnityIntegration.Ui
{
    /// <summary>
    /// One canvas at the top-left of the screen that owns all toast messages (heat warnings, quicksave,
    /// crew events, etc). Toasts stack vertically below the debug text region, each identified by a key.
    /// Singleton, created on first use and destroyed with the scene.
    /// </summary>
    public class UiToasts : MonoBehaviour
    {
        private static UiToasts _instance;
        private Canvas _canvas;
        private RectTransform _stackRoot;
        private Dictionary<string, Toast> _toasts = new Dictionary<string, Toast>();

        private class Toast
        {
            public string Key;
            public GameObject PanelGo;
            public TextMeshProUGUI Label;
            public float HideAtTime;
            public float FadeDuration;
            public bool Persistent;
        }

        private const float FadeDuration = 0.5f;

        /// <summary>Stack width in canvas units. [H] our choice.</summary>
        public const float StackWidth = 560f;

        /// <summary>Distance of the stack's top from the screen top, below the debug text. [H] our choice.</summary>
        public const float StackTop = 300f;
        /// <summary>Toast row height in canvas units. [H] our choice.</summary>
        public const float RowHeight = UiTheme.FontBody + 2f * UiTheme.Pad;

        /// <summary>
        /// Show or replace a toast. Same key replaces the existing row. Seconds &lt;= 0 persists
        /// until explicitly hidden.
        /// </summary>
        public static void Show(string key, string text, Color color, float seconds)
        {
            var instance = GetOrCreateInstance();
            if (instance == null)
                return;
            instance.ShowInternal(key, text, color, seconds);
        }

        /// <summary>Hide a toast by key, removing it immediately.</summary>
        public static void Hide(string key)
        {
            if (_instance == null)
                return;
            _instance.HideInternal(key);
        }

        private void ShowInternal(string key, string text, Color color, float seconds)
        {
            // Same key: update the row in place. The heat line is fed every frame; rebuilding it
            // each time would churn objects and reorder the stack.
            if (_toasts.TryGetValue(key, out var old) && old.PanelGo != null)
            {
                old.Label.text = text;
                old.Label.color = color;
                old.Persistent = seconds <= 0f;
                old.HideAtTime = Time.unscaledTime + Mathf.Max(seconds, 0f);
                var group = old.PanelGo.GetComponent<CanvasGroup>();
                if (group != null) group.alpha = 1f;
                return;
            }

            // Create a new panel row
            var panelGo = UiKit.Panel(_stackRoot, "Toast_" + key, new Vector2(0f, RowHeight));
            panelGo.AddComponent<LayoutElement>().preferredHeight = RowHeight;

            // Add a horizontal layout so the label stretches
            var layout = panelGo.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset((int)UiTheme.Pad, (int)UiTheme.Pad, 2, 2);
            layout.spacing = 0f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            // Create the label inside the panel
            var label = UiKit.Label(panelGo.transform, "Text", text,
                UiTheme.FontBody, color, TextAlignmentOptions.MidlineLeft);
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Truncate; // the default font has no U+2026

            var toast = new Toast
            {
                Key = key,
                PanelGo = panelGo,
                Label = label,
                Persistent = seconds <= 0f,
                HideAtTime = Time.unscaledTime + Mathf.Max(seconds, 0f),
                FadeDuration = FadeDuration
            };

            _toasts[key] = toast;
        }

        private void HideInternal(string key)
        {
            if (_toasts.TryGetValue(key, out var toast))
            {
                if (toast.PanelGo != null)
                    Destroy(toast.PanelGo);
                _toasts.Remove(key);
            }
        }

        private void Update()
        {
            // Process fade-outs for non-persistent toasts
            var now = Time.unscaledTime;
            var keysToRemove = new List<string>();

            foreach (var kvp in _toasts)
            {
                var key = kvp.Key;
                var toast = kvp.Value;

                if (toast.PanelGo == null)
                {
                    keysToRemove.Add(key);
                    continue;
                }

                if (!toast.Persistent && now >= toast.HideAtTime)
                {
                    var elapsed = now - toast.HideAtTime;
                    if (elapsed < toast.FadeDuration)
                    {
                        var canvasGroup = toast.PanelGo.GetComponent<CanvasGroup>();
                        if (canvasGroup == null)
                            canvasGroup = toast.PanelGo.AddComponent<CanvasGroup>();
                        canvasGroup.alpha = 1.0f - (elapsed / toast.FadeDuration);
                    }
                    else
                    {
                        Destroy(toast.PanelGo);
                        keysToRemove.Add(key);
                    }
                }
            }

            foreach (var key in keysToRemove)
                _toasts.Remove(key);
        }

        private static UiToasts GetOrCreateInstance()
        {
            if (_instance != null)
                return _instance;

            _instance = FindFirstObjectByType<UiToasts>();
            if (_instance != null)
                return _instance;

            var go = new GameObject("UiToasts");
            _instance = go.AddComponent<UiToasts>();
            _instance.BuildUI();
            return _instance;
        }

        private void BuildUI()
        {
            // Create the canvas
            var canvasGo = UiKit.Canvas("ToastCanvas", UiLayers.Toasts);
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.GetComponent<Canvas>();

            // Create the stack root: top-left, offset by Pad3 from left and 300 units from top
            var stackGo = new GameObject("StackRoot");
            stackGo.transform.SetParent(canvasGo.transform, false);
            _stackRoot = stackGo.AddComponent<RectTransform>();
            _stackRoot.anchorMin = new Vector2(0f, 1f);
            _stackRoot.anchorMax = new Vector2(0f, 1f);
            _stackRoot.pivot = new Vector2(0f, 1f);
            _stackRoot.anchoredPosition = new Vector2(UiTheme.Pad3, -StackTop);
            _stackRoot.sizeDelta = new Vector2(StackWidth, 0f); // Width; height controlled by layout

            // Add vertical layout group
            var layout = stackGo.AddComponent<VerticalLayoutGroup>();
            layout.spacing = UiTheme.Pad;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Content size fitter so the stack grows as toasts are added
            var fitter = stackGo.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }
    }
}
