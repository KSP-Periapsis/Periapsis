// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Time;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Flight instrument strip (plan 023a, Block 5): runtime Canvas + TMP displaying
    /// current flight state, stage stack, and fuel bar. Visible only in Flight mode.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class FlightHud : MonoBehaviour
    {
        private GameObject _canvasGo;
        private DemoFreePlayHost _host;
        private int _lastStageBlockCount;
        private TextMeshProUGUI _altitudeText;
        private TextMeshProUGUI _speedText;
        private TextMeshProUGUI _apoapsisText;
        private TextMeshProUGUI _throttleText;
        private TextMeshProUGUI _twrText;
        private TextMeshProUGUI _attitudeText;
        private TextMeshProUGUI _rcsText;
        private TextMeshProUGUI _assistText;
        private TextMeshProUGUI _viewModeText;
        private TextMeshProUGUI _warpText;
        private Image _fuelBarImage;
        private Transform _stageStackContainer;
        private bool _built;

        void Start()
        {
            _host = GetComponent<DemoFreePlayHost>();
            EnsureBuilt();
            ApplyMode(WorldState.CurrentMode);
        }

        void Update()
        {
            ApplyMode(WorldState.CurrentMode);
            UpdateHudDisplay();
        }

        private void ApplyMode(WorldMode mode)
        {
            EnsureBuilt();
            var inFlight = mode == WorldMode.Flight;
            _canvasGo.SetActive(inFlight);
        }

        private void UpdateHudDisplay()
        {
            if (_host?.Session == null)
            {
                _canvasGo.SetActive(false);
                return;
            }

            var snapshot = _host.Session.BuildFlightHudSnapshot();
            if (snapshot == null)
            {
                _canvasGo.SetActive(false);
                return;
            }

            _canvasGo.SetActive(true);

            // Update altitude display
            var altDiff = System.Math.Abs(snapshot.Value.RadarAltitudeMetres - snapshot.Value.SeaLevelAltitudeMetres);
            if (altDiff > 0.5)
            {
                _altitudeText.text = string.Format(
                    "alt {0:F0} m  asl {1:F0} m",
                    snapshot.Value.RadarAltitudeMetres,
                    snapshot.Value.SeaLevelAltitudeMetres);
            }
            else
            {
                _altitudeText.text = string.Format(
                    "alt {0:F2} m",
                    snapshot.Value.SeaLevelAltitudeMetres);
            }

            // Update speed display with frame tag
            var speedTag = SpeedTag(snapshot.Value.EffectiveViewMode);
            _speedText.text = string.Format(
                "v {0:F1} {1}",
                GetSpeedForMode(snapshot.Value),
                speedTag);

            // Update Ap/Pe display
            if (snapshot.Value.Escaping)
            {
                _apoapsisText.text = string.Format(
                    "Ap escape  Pe {0:F0} m",
                    snapshot.Value.PeriapsisAltitudeMetres);
            }
            else if (snapshot.Value.ApoapsisAltitudeMetres.HasValue)
            {
                _apoapsisText.text = string.Format(
                    "Ap {0:F0} m  Pe {1:F0} m",
                    snapshot.Value.ApoapsisAltitudeMetres.Value,
                    snapshot.Value.PeriapsisAltitudeMetres);
            }
            else
            {
                _apoapsisText.text = "";
            }

            // Update throttle
            _throttleText.text = string.Format("throttle {0:P0}", snapshot.Value.Throttle);

            // Update TWR
            _twrText.text = string.Format("TWR {0:F2}", snapshot.Value.ThrustToWeightRatio);

            // Update attitude (heading, pitch, roll)
            _attitudeText.text = string.Format(
                "h {0:F0}°  p {1:F0}°  r {2:F0}°",
                snapshot.Value.HeadingDegrees,
                snapshot.Value.PitchDegrees,
                snapshot.Value.RollDegrees);

            // Update RCS lamp
            _rcsText.text = snapshot.Value.RcsEnabled ? "● RCS" : "◯ RCS";
            _rcsText.color = snapshot.Value.RcsEnabled ? Color.green : new Color(0.4f, 0.4f, 0.4f);

            // Update assist lamp
            _assistText.text = snapshot.Value.StabilityAssistEnabled ? "● assist" : "◯ assist";
            _assistText.color = snapshot.Value.StabilityAssistEnabled ? Color.green : new Color(0.4f, 0.4f, 0.4f);

            // Update view mode
            _viewModeText.text = ModeNameForDisplay(snapshot.Value.EffectiveViewMode);

            // Update warp
            var warpLabel = TimeWarp.AllowsPhysics(_host.timeScale) ? "" : " rails";
            _warpText.text = string.Format("warp {0:F0}x{1}", _host.timeScale, warpLabel);

            // Update fuel bar
            var fuelFraction = System.Math.Max(0.0, System.Math.Min(1.0, snapshot.Value.CurrentStageFuelFraction));
            _fuelBarImage.fillAmount = (float)fuelFraction;

            // Update stage stack
            if (snapshot.Value.RemainingStageBlockCount != _lastStageBlockCount)
            {
                RebuildStageStack(snapshot.Value.RemainingStageBlockCount);
                _lastStageBlockCount = snapshot.Value.RemainingStageBlockCount;
            }
        }

        private double GetSpeedForMode(FlightHudSnapshot snapshot)
        {
            switch (snapshot.EffectiveViewMode)
            {
                case FlightViewMode.Surface:
                    return snapshot.SurfaceSpeedMetresPerSecond;
                case FlightViewMode.Docking:
                    return snapshot.TargetRelativeSpeedMetresPerSecond ?? snapshot.OrbitalSpeedMetresPerSecond;
                default: // Orbit
                    return snapshot.OrbitalSpeedMetresPerSecond;
            }
        }

        private static string SpeedTag(FlightViewMode mode)
        {
            switch (mode)
            {
                case FlightViewMode.Surface:
                    return "srf";
                case FlightViewMode.Docking:
                    return "tgt";
                default:
                    return "obt";
            }
        }

        private static string ModeNameForDisplay(FlightViewMode mode)
        {
            switch (mode)
            {
                case FlightViewMode.Surface:
                    return "surface";
                case FlightViewMode.Docking:
                    return "docking";
                default:
                    return "orbit";
            }
        }

        private void RebuildStageStack(int blockCount)
        {
            // Clear existing stage blocks
            foreach (Transform child in _stageStackContainer)
            {
                Destroy(child.gameObject);
            }

            // Build new stage blocks (numbered 1, 2, 3... from bottom up)
            // Stage 1 is at the bottom (next to fire on Space)
            for (int i = 1; i <= blockCount; i++)
            {
                var blockGo = new GameObject($"StageBlock{i}");
                blockGo.transform.SetParent(_stageStackContainer, false);

                var rect = blockGo.AddComponent<RectTransform>();
                rect.anchorMin = new Vector2(0f, 0f);
                rect.anchorMax = new Vector2(0f, 0f);
                rect.pivot = new Vector2(0.5f, 0f);
                // Position blocks vertically; stage 1 is at y=0, stage 2 at y=30, etc.
                var yPos = (blockCount - i) * 30f;
                rect.anchoredPosition = new Vector2(0f, yPos);
                rect.sizeDelta = new Vector2(40f, 25f);

                var text = blockGo.AddComponent<TextMeshProUGUI>();
                text.text = i.ToString();
                text.font = TMP_Settings.defaultFontAsset;
                text.fontSize = 18;
                text.color = Color.white;
                text.alignment = TextAlignmentOptions.Center;
                text.raycastTarget = false;
            }
        }

        private void EnsureBuilt()
        {
            if (_built)
                return;
            _built = true;

            _canvasGo = new GameObject("FlightHudCanvas");
            _canvasGo.transform.SetParent(transform, false);
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Strictly between 20 (SpaceCenterUI) and 100 (SettingsUI)
            canvas.sortingOrder = 30;
            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            _canvasGo.AddComponent<GraphicRaycaster>();

            // Create main instrument panel at the bottom center
            var mainPanelGo = new GameObject("InstrumentPanel");
            mainPanelGo.transform.SetParent(_canvasGo.transform, false);
            var mainRect = mainPanelGo.AddComponent<RectTransform>();
            mainRect.anchorMin = new Vector2(0.5f, 0f);
            mainRect.anchorMax = new Vector2(0.5f, 0f);
            mainRect.pivot = new Vector2(0.5f, 0f);
            mainRect.anchoredPosition = new Vector2(0f, 20f);
            mainRect.sizeDelta = new Vector2(1000f, 150f);

            // Left side: stage stack + fuel bar
            var leftPanelGo = new GameObject("LeftPanel");
            leftPanelGo.transform.SetParent(mainPanelGo.transform, false);
            var leftRect = leftPanelGo.AddComponent<RectTransform>();
            leftRect.anchorMin = new Vector2(0f, 0f);
            leftRect.anchorMax = new Vector2(0f, 1f);
            leftRect.pivot = new Vector2(0f, 0f);
            leftRect.anchoredPosition = new Vector2(0f, 0f);
            leftRect.sizeDelta = new Vector2(80f, 150f);

            // Fuel bar (above stage stack)
            var fuelBarGo = new GameObject("FuelBar");
            fuelBarGo.transform.SetParent(leftPanelGo.transform, false);
            var fuelBarRect = fuelBarGo.AddComponent<RectTransform>();
            fuelBarRect.anchorMin = new Vector2(0f, 1f);
            fuelBarRect.anchorMax = new Vector2(1f, 1f);
            fuelBarRect.pivot = new Vector2(0.5f, 1f);
            fuelBarRect.anchoredPosition = new Vector2(0f, 0f);
            fuelBarRect.sizeDelta = new Vector2(0f, 20f);

            // Fuel bar background
            var fuelBg = fuelBarGo.AddComponent<Image>();
            fuelBg.color = new Color(0.2f, 0.2f, 0.2f);

            // Fuel bar fill
            var fuelFillGo = new GameObject("Fill");
            fuelFillGo.transform.SetParent(fuelBarGo.transform, false);
            var fuelFillRect = fuelFillGo.AddComponent<RectTransform>();
            fuelFillRect.anchorMin = Vector2.zero;
            fuelFillRect.anchorMax = new Vector2(1f, 1f);
            fuelFillRect.offsetMin = Vector2.zero;
            fuelFillRect.offsetMax = Vector2.zero;
            _fuelBarImage = fuelFillGo.AddComponent<Image>();
            _fuelBarImage.color = new Color(0.2f, 0.8f, 0.2f);
            _fuelBarImage.type = Image.Type.Filled;
            _fuelBarImage.fillMethod = Image.FillMethod.Horizontal;
            _fuelBarImage.fillOrigin = (int)Image.OriginHorizontal.Left;

            // Stage stack container (below fuel bar)
            var stackContainerGo = new GameObject("StageStackContainer");
            stackContainerGo.transform.SetParent(leftPanelGo.transform, false);
            var stackRect = stackContainerGo.AddComponent<RectTransform>();
            stackRect.anchorMin = new Vector2(0f, 0f);
            stackRect.anchorMax = new Vector2(1f, 0.8f);
            stackRect.pivot = new Vector2(0.5f, 0f);
            stackRect.anchoredPosition = new Vector2(0f, 0f);
            stackRect.sizeDelta = new Vector2(0f, 0f);
            _stageStackContainer = stackContainerGo.transform;

            // Right side: instruments (altitude, speed, Ap/Pe, throttle, TWR, attitude)
            var rightPanelGo = new GameObject("RightPanel");
            rightPanelGo.transform.SetParent(mainPanelGo.transform, false);
            var rightRect = rightPanelGo.AddComponent<RectTransform>();
            rightRect.anchorMin = new Vector2(1f, 0f);
            rightRect.anchorMax = new Vector2(1f, 1f);
            rightRect.pivot = new Vector2(1f, 0f);
            rightRect.anchoredPosition = new Vector2(0f, 0f);
            rightRect.sizeDelta = new Vector2(400f, 150f);

            // Create text labels on the right panel
            _altitudeText = CreateTextLabel(rightPanelGo.transform, "AltitudeLabel", "", 12f,
                new Vector2(1f, 1f), new Vector2(-10f, -10f), Color.white);

            _speedText = CreateTextLabel(rightPanelGo.transform, "SpeedLabel", "", 12f,
                new Vector2(1f, 1f), new Vector2(-10f, -30f), Color.white);

            _apoapsisText = CreateTextLabel(rightPanelGo.transform, "ApoapsisLabel", "", 12f,
                new Vector2(1f, 1f), new Vector2(-10f, -50f), Color.white);

            _throttleText = CreateTextLabel(rightPanelGo.transform, "ThrottleLabel", "", 12f,
                new Vector2(1f, 1f), new Vector2(-10f, -70f), Color.white);

            _twrText = CreateTextLabel(rightPanelGo.transform, "TWRLabel", "", 12f,
                new Vector2(1f, 1f), new Vector2(-10f, -90f), Color.white);

            _attitudeText = CreateTextLabel(rightPanelGo.transform, "AttitudeLabel", "", 12f,
                new Vector2(1f, 0f), new Vector2(-10f, 10f), Color.white);

            // Bottom right: lamps and indicators
            _rcsText = CreateTextLabel(rightPanelGo.transform, "RCSLabel", "", 11f,
                new Vector2(1f, 0f), new Vector2(-10f, 30f), Color.white);

            _assistText = CreateTextLabel(rightPanelGo.transform, "AssistLabel", "", 11f,
                new Vector2(1f, 0f), new Vector2(-10f, 45f), Color.white);

            _viewModeText = CreateTextLabel(rightPanelGo.transform, "ViewModeLabel", "", 11f,
                new Vector2(1f, 0f), new Vector2(-10f, 60f), Color.white);

            _warpText = CreateTextLabel(rightPanelGo.transform, "WarpLabel", "", 11f,
                new Vector2(1f, 0f), new Vector2(-10f, 75f), Color.white);

            _lastStageBlockCount = -1;
        }

        private static TextMeshProUGUI CreateTextLabel(
            Transform parent,
            string name,
            string content,
            float fontSize,
            Vector2 anchor,
            Vector2 anchoredPos,
            Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = new Vector2(350f, fontSize + 8f);

            var text = go.AddComponent<TextMeshProUGUI>();
            text.text = content;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = TextAlignmentOptions.TopRight;
            text.raycastTarget = false;
            return text;
        }
    }
}
