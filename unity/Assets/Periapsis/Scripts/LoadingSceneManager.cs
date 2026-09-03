using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.UI;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Loads textures incrementally across frames using batched background tasks.
    /// No reliance on ContentRootService lifecycle quirks — just reads the config file directly.
    /// </summary>
    public class LoadingSceneManager : MonoBehaviour
    {
        private Image _progressBarFill;
        private TextMeshProUGUI _statusText;
        private TextMeshProUGUI _percentText;
        private float _lastPercent = -1f;
        private string _lastStatus = null;

        private int _textureCount;
        private bool _started;

        #region MonoBehaviour lifecycle

        void Start()
        {
            BuildProgressUI();

            // Read install root directly from ContentRootService singleton.
            // It should exist (created by SceneBuilder for LoadingScene).
            var svc = ContentRootService.Instance;
            if (svc == null || string.IsNullOrEmpty(svc.Roots?.InstallRoot))
            {
                // No install path — route to PathPicker for setup.
                Debug.LogWarning("[Loading] No install root configured — loading PathPicker first.");
                SceneManager.LoadScene("PathPicker");
                return;
            }

            Debug.Log($"[Loading] Using install path: {svc.Roots.InstallRoot}");
            RunPipeline(svc.Roots.InstallRoot);
        }

        private void RunPipeline(string installRoot)
        {
            if (_started) return;
            _started = true;

            UpdateProgress(0f, "Preparing…");

            // Ensure the catalogue is built exactly once (EnsureCatalog is a no-op if already loaded).
            var contentService = ContentRootService.Instance;
            if (contentService?.Roots?.InstallRoot != null)
                BodyTextureLoader.EnsureCatalog(contentService.Roots.InstallRoot);

            var textureNames = CollectTextureNames();
            _textureCount = textureNames.Count;
            Debug.Log($"[Loading] Found {_textureCount} textures to decode.");

            if (_textureCount == 0)
            {
                Debug.LogWarning("[Loading] No textures found — skipping decode.");
                StartCoroutine(ApplyPhase());
                return;
            }

            // Launch decoding batches via coroutine.
            StartCoroutine(RunDecodingBatches(textureNames));
        }

        #endregion

        #region Batch decoding — fully coroutine-based

        private IEnumerator RunDecodingBatches(List<string> textureNames)
        {
            const int BatchSize = 8;

            for (var i = 0; i < textureNames.Count; i += BatchSize)
            {
                var end = Math.Min(i + BatchSize, textureNames.Count);
                var batch = textureNames.GetRange(i, end - i);

                // Status update BEFORE launching so user sees what's happening.
                var remaining = textureNames.Count - i;
                UpdateProgress(0.1f, $"Decoding textures… ({remaining} remaining)");
                Debug.Log($"[Loading] Decoding {batch.Count} textures");

                var batchTasks = BodyTextureLoader.PreheatTextures(batch).ToList();

                // Wait for this batch to finish (tasks started on ThreadPool).
                yield return new WaitUntil(() => batchTasks.TrueForAll(t => t.IsCompleted || t.IsFaulted));

                if (batchTasks.Any(t => t.Exception != null))
                    Debug.LogWarning($"[Loading] Decode error: {batchTasks.First(t => t.Exception != null)?.Exception.Message}");
            }

            Debug.Log("[Loading] All textures decoded. Applying…");
            yield return ApplyPhase();
        }

        #endregion

        #region Apply phase — main thread

        private IEnumerator ApplyPhase()
        {
            UpdateProgress(0.85f, "Applying textures…");
            BodyTextureLoader.ApplyPreheatedTextures();

            yield return new WaitForSeconds(0.3f);

            UpdateProgress(0.9f, "Loading navball…");
            // Yield once so this status line actually paints: EnsureLoaded parses the .mu
            // synchronously and would otherwise block through the very frame meant to show it.
            yield return null;
            var installRoot = ContentRootService.Instance?.Roots?.InstallRoot;
            NavballAssets.EnsureLoaded(installRoot);

            UpdateProgress(1f, "Launching…");
            yield return new WaitForSeconds(0.5f);

            EditorLaunchHandoff.RequestSpaceCenter();
            SceneManager.LoadScene("WorldScene");
        }

        #endregion

        #region UI

        private void BuildProgressUI()
        {
            var existingCanvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
            if (existingCanvas == null)
            {
                var go = new GameObject("LoadingCanvas");
                var canvas = go.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = Camera.main;
                canvas.planeDistance = 1;
                go.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                go.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
                go.AddComponent<GraphicRaycaster>();
                existingCanvas = canvas;
            }

            var panelGo = new GameObject("OverlayPanel");
            panelGo.transform.SetParent(existingCanvas.transform, false);
            var panelRect = panelGo.AddComponent<UnityEngine.RectTransform>();
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.sizeDelta = Vector2.zero;
            var panelImg = panelGo.AddComponent<UnityEngine.UI.Image>();
            panelImg.color = new Color(0.05f, 0.05f, 0.05f, 0.95f);
            panelImg.raycastTarget = false;

            var containerGo = new GameObject("ProgressBarContainer");
            containerGo.transform.SetParent(panelGo.transform, false);
            var containerRect = containerGo.AddComponent<UnityEngine.RectTransform>();
            containerRect.anchorMin = new Vector2(0.5f, 0.45f);
            containerRect.anchorMax = new Vector2(0.5f, 0.45f);
            containerRect.anchoredPosition = Vector2.zero;
            containerRect.sizeDelta = new Vector2(600, 120);
            var containerLayout = containerGo.AddComponent<VerticalLayoutGroup>();
            containerLayout.padding = new RectOffset(40, 40, 20, 20);
            containerLayout.spacing = 15;
            containerLayout.childForceExpandWidth = true;

            var bgGo = new GameObject("ProgressBarBg");
            bgGo.transform.SetParent(containerGo.transform, false);
            bgGo.AddComponent<UnityEngine.RectTransform>().sizeDelta = new Vector2(0, 20);
            var bgImg = bgGo.AddComponent<UnityEngine.UI.Image>();
            bgImg.color = new Color(0.2f, 0.2f, 0.2f, 1f);
            bgImg.raycastTarget = false;
            bgGo.AddComponent<HorizontalLayoutGroup>().childForceExpandHeight = true;

            var fillGo = new GameObject("ProgressBarFill");
            fillGo.transform.SetParent(bgGo.transform, false);
            fillGo.AddComponent<UnityEngine.RectTransform>().sizeDelta = new Vector2(0, 20);
            _progressBarFill = fillGo.AddComponent<UnityEngine.UI.Image>();
            _progressBarFill.color = new Color(0.2f, 0.8f, 0.3f, 1f);
            _progressBarFill.raycastTarget = false;

            var statusGo = new GameObject("StatusText");
            statusGo.transform.SetParent(containerGo.transform, false);
            var statusRect = statusGo.AddComponent<UnityEngine.RectTransform>();
            statusRect.sizeDelta = new Vector2(0, 30);
            _statusText = statusGo.AddComponent<TextMeshProUGUI>();
            _statusText.text = "Preparing…";
            _statusText.font = TMP_Settings.defaultFontAsset;
            _statusText.fontSize = 14;
            _statusText.alignment = TextAlignmentOptions.Center;
            _statusText.color = Color.white;
            _statusText.raycastTarget = false;

            var percentGo = new GameObject("PercentText");
            percentGo.transform.SetParent(containerGo.transform, false);
            var percentRect = percentGo.AddComponent<UnityEngine.RectTransform>();
            percentRect.sizeDelta = new Vector2(0, 30);
            _percentText = percentGo.AddComponent<TextMeshProUGUI>();
            _percentText.text = "0%";
            _percentText.font = TMP_Settings.defaultFontAsset;
            _percentText.fontSize = 18;
            _percentText.fontStyle = FontStyles.Bold;
            _percentText.alignment = TextAlignmentOptions.Center;
            _percentText.color = new Color(0.8f, 0.9f, 0.7f);
            _percentText.raycastTarget = false;
        }

        private void UpdateProgress(float pct, string stage)
        {
            pct = Mathf.Clamp01(pct);
            if (Mathf.Abs(pct - _lastPercent) < 0.001f && stage == _lastStatus) return;
            _lastPercent = pct;
            _lastStatus = stage;

            _progressBarFill.rectTransform.anchorMax = new Vector2(pct, 1f);
            _statusText.text = stage;
            _percentText.text = $"{Mathf.RoundToInt(pct * 100f)}%";
        }

        #endregion

        #region Helpers

        private static List<string> CollectTextureNames()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in BodyRenderer.BodyTextureNames)
            {
                if (kv.Key == 1) continue;
                foreach (var n in kv.Value.diffuse) names.Add(n);
                foreach (var n in kv.Value.normal) names.Add(n);
            }
            return new List<string>(names);
        }

        #endregion

        #region Error Handling

        private void HandleError(string message)
        {
            if (_statusText != null)
            {
                _statusText.color = Color.red;
                _statusText.text = $"Error: {message}";
            }
            if (_percentText != null)
                _percentText.text = "Error";
        }

        #endregion
    }
}
