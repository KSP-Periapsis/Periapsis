using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 070 §G: one HUD line showing how close the hottest part is to its limit. Hidden below
    /// 50 % of the limit, amber from 50 %, red from 80 %. Built in code like <see cref="FlightMessage"/>,
    /// just below it; <see cref="DemoFreePlayHost"/> feeds it every frame.
    /// </summary>
    public class HeatIndicator : MonoBehaviour
    {
        /// <summary>Below this fraction of the limit the line is hidden.</summary>
        public const double ShowRatio = 0.5;

        /// <summary>From this fraction of the limit the line turns red.</summary>
        public const double DangerRatio = 0.8;

        private static readonly Color Amber = new Color(1f, 0.72f, 0.1f);
        private static readonly Color Danger = new Color(1f, 0.25f, 0.2f);

        private static HeatIndicator _instance;
        private TextMeshProUGUI _text;

        /// <summary>The text currently shown, or null when hidden (harness readback).</summary>
        public static string Shown => _instance != null && _instance._text != null && _instance._text.gameObject.activeSelf
            ? _instance._text.text
            : null;

        /// <summary>Show the hottest part's ratio, or hide below <see cref="ShowRatio"/>.</summary>
        public static void Set(string partTitle, double kelvin, double ratio)
        {
            if (ratio < ShowRatio)
            {
                if (_instance != null && _instance._text != null)
                    _instance._text.gameObject.SetActive(false);
                return;
            }
            var instance = GetOrCreate();
            instance._text.text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Heat {0:F0} %  {1} {2:F0} K", ratio * 100, partTitle, kelvin);
            instance._text.color = ratio >= DangerRatio ? Danger : Amber;
            instance._text.gameObject.SetActive(true);
        }

        /// <summary>Hide the line (no session, map view).</summary>
        public static void Hide() => Set(null, 0, 0);

        private static HeatIndicator GetOrCreate()
        {
            if (_instance != null)
                return _instance;
            var go = new GameObject("HeatIndicator");
            _instance = go.AddComponent<HeatIndicator>();
            _instance.BuildUI();
            return _instance;
        }

        private void BuildUI()
        {
            var canvasGo = new GameObject("HeatIndicatorCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 149;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            canvasGo.transform.SetParent(transform, false);

            var textGo = new GameObject("HeatText");
            textGo.transform.SetParent(canvasGo.transform, false);
            var rect = textGo.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0, -72);
            rect.sizeDelta = new Vector2(600, 26);

            _text = textGo.AddComponent<TextMeshProUGUI>();
            _text.raycastTarget = false;
            _text.font = TMP_Settings.defaultFontAsset;
            _text.fontSize = 16;
            _text.fontStyle = FontStyles.Bold;
            _text.alignment = TextAlignmentOptions.Center;
            textGo.SetActive(false);
        }

        void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }
    }
}
