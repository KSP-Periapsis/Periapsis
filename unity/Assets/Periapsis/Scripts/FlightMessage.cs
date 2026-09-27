#pragma warning disable CS8632
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Short-lived on-screen message for flight events (quicksave, quickload, etc.).
    /// Shows text near the top of the screen for about two seconds, then fades out.
    /// Singleton, created on first use and kept across scene loads (DontDestroyOnLoad) so a
    /// message queued before a reload (quickload) shows in the new scene.
    /// </summary>
    public class FlightMessage : MonoBehaviour
    {
        private static FlightMessage _instance;

        /// <summary>
        /// Message text to show as soon as the new scene's FlightMessage instance is ready.
        /// Set before a scene reload (e.g. quickload) so the message survives the transition —
        /// the old scene's GameObject is destroyed, but this static field persists.
        /// </summary>
        private static string _pendingMessage;

        private TextMeshProUGUI _text;
        private CanvasGroup _canvasGroup;
        private float _hideAtTime;
        private const float DisplayDuration = 2.0f;
        private const float FadeDuration = 0.5f;

        void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void Update()
        {
            // Wait for the post-load hitch to pass so the timer is not spent on one long frame.
            if (_pendingMessage != null && Time.unscaledDeltaTime < 0.1f)
            {
                var msg = _pendingMessage;
                _pendingMessage = null;
                Show(msg);
                return;
            }

            if (_text == null || _canvasGroup == null)
                return;

            if (Time.unscaledTime >= _hideAtTime)
            {
                var elapsed = Time.unscaledTime - _hideAtTime;
                if (elapsed < FadeDuration)
                {
                    _canvasGroup.alpha = 1.0f - (elapsed / FadeDuration);
                }
                else
                {
                    _canvasGroup.alpha = 0;
                    _text.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>
        /// Show a message for about two seconds, then fade it out.
        /// </summary>
        public static void Show(string message)
        {
            var instance = GetOrCreateInstance();
            if (instance == null)
                return;

            instance._text.text = message;
            instance._text.gameObject.SetActive(true);
            instance._canvasGroup.alpha = 1.0f;
            instance._hideAtTime = Time.unscaledTime + DisplayDuration;
        }

        /// <summary>
        /// Schedule a message to appear as soon as the new scene's FlightMessage is ready.
        /// Use this before a scene reload (e.g. quickload) — the instance is
        /// DontDestroyOnLoad, so it carries the message across and shows it once frames settle.
        /// </summary>
        public static void ShowAfterSceneLoad(string message)
        {
            _pendingMessage = message;
            GetOrCreateInstance(); // DontDestroyOnLoad, so it survives the reload and shows the message
        }

        private static FlightMessage GetOrCreateInstance()
        {
            if (_instance != null)
                return _instance;

            _instance = FindFirstObjectByType<FlightMessage>();
            if (_instance != null)
                return _instance;

            var go = new GameObject("FlightMessage");
            _instance = go.AddComponent<FlightMessage>();
            // Awake sets _instance and calls DontDestroyOnLoad.
            _instance.BuildUI();
            return _instance;
        }

        private void BuildUI()
        {
            var canvasGo = new GameObject("FlightMessageCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 150;
            canvasGo.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvasGo.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            canvasGo.transform.SetParent(transform, false);

            _canvasGroup = canvasGo.AddComponent<CanvasGroup>();
            _canvasGroup.alpha = 0;

            var textGo = new GameObject("MessageText");
            textGo.transform.SetParent(canvasGo.transform, false);
            var rect = textGo.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0, -40);
            rect.sizeDelta = new Vector2(600, 30);

            _text = textGo.AddComponent<TextMeshProUGUI>();
            _text.raycastTarget = false;
            _text.font = TMP_Settings.defaultFontAsset;
            _text.fontSize = 18;
            _text.fontStyle = FontStyles.Bold;
            _text.color = Color.white;
            _text.alignment = TextAlignmentOptions.Center;
            textGo.SetActive(false);
        }
    }
}
