// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Periapsis.Sim.Bodies;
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
        private TextMeshProUGUI _dockingText;
        private Image _fuelBarImage;
        private readonly Dictionary<Periapsis.Sim.Physics.StabilityHoldMode, Button> _holdModeButtons =
            new Dictionary<Periapsis.Sim.Physics.StabilityHoldMode, Button>();
        private Transform _stageStackContainer;
        private GameObject _stabilityHoldPanel;
        private readonly Dictionary<Periapsis.Sim.Physics.StabilityHoldMode, RawImage> _holdModeButtonIcons =
            new Dictionary<Periapsis.Sim.Physics.StabilityHoldMode, RawImage>();
        private TextMeshProUGUI _holdModeHoverLabel;

        private readonly Dictionary<Periapsis.Sim.Physics.StabilityHoldMode, Image> _holdModeButtonImages =
            new Dictionary<Periapsis.Sim.Physics.StabilityHoldMode, Image>();

        // Manoeuvre node panel (Block 4)
        private GameObject _manoeuvrePanel;
        private TextMeshProUGUI _manoeuvreInfoText;
        private TextMeshProUGUI _manoeuvreStatusText;

        // Hohmann transfer panel (Block 3 / plan 023e)
        private GameObject _hohmannPanel;
        private Transform _hohmannTargetListContainer;
        private TextMeshProUGUI _hohmannDropdownText;
        private TextMeshProUGUI _hohmannEmptyText;
        private TextMeshProUGUI _hohmannResultText;
        private TextMeshProUGUI _hohmannStatusText;
        private int _selectedHohmannTargetId = -1;
        private float _hohmannStatusFadeTimer;
        private bool _hohmannListOpen;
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

            // Fade out manoeuvre status text after a short delay
            if (_statusFadeTimer > 0f)
            {
                _statusFadeTimer -= Time.deltaTime;
                if (_statusFadeTimer <= 0f && _manoeuvreStatusText != null)
                    _manoeuvreStatusText.text = "";
            }

            // Fade out Hohmann status text after a short delay
            if (_hohmannStatusFadeTimer > 0f)
            {
                _hohmannStatusFadeTimer -= Time.deltaTime;
                if (_hohmannStatusFadeTimer <= 0f && _hohmannStatusText != null)
                    _hohmannStatusText.text = "";
            }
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

            // Refresh stability hold panel state
            RefreshStabilityHoldPanel(snapshot.Value);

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

            if (_dockingText != null)
            {
                if (snapshot.Value.TargetDistanceMetres.HasValue)
                {
                    var dir = snapshot.Value.TargetDirectionBodyFrame ?? Periapsis.Sim.Math.Vec3.Zero;
                    var can = snapshot.Value.CanDock ? "  dock" : "";
                    var fail = _host.Session != null && !string.IsNullOrEmpty(_host.Session.LastDockFailureReason)
                        ? "  " + _host.Session.LastDockFailureReason
                        : "";
                    _dockingText.text = string.Format(
                        "tgt {0:F0} m  {1:F1} m/s  F{2:+0.0;-0.0} R{3:+0.0;-0.0} U{4:+0.0;-0.0}{5}{6}",
                        snapshot.Value.TargetDistanceMetres.Value,
                        snapshot.Value.TargetRelativeSpeedMetresPerSecond ?? 0.0,
                        dir.Z, dir.X, dir.Y, can, fail);
                }
                else
                {
                    _dockingText.text = "tgt —";
                }
            }

            // Update fuel bar
            var fuelFraction = System.Math.Max(0.0, System.Math.Min(1.0, snapshot.Value.CurrentStageFuelFraction));
            _fuelBarImage.fillAmount = (float)fuelFraction;

            // Update stage stack
            if (snapshot.Value.RemainingStageBlockCount != _lastStageBlockCount)
            {
                RebuildStageStack(snapshot.Value.RemainingStageBlockCount);
                _lastStageBlockCount = snapshot.Value.RemainingStageBlockCount;
            }

            // Update manoeuvre node panel (Block 4)
            UpdateManoeuvrePanel(snapshot.Value);

            // Update Hohmann transfer panel (plan 023e, Block 3)
            UpdateHohmannPanel();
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

            // Stability hold mode selector panel (between stage stack and navball)
            BuildStabilityHoldPanel(mainPanelGo.transform);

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

            _dockingText = CreateTextLabel(rightPanelGo.transform, "DockingLabel", "", 11f,
                new Vector2(1f, 1f), new Vector2(-10f, -110f), Color.white);

            AddDockingButton(rightPanelGo.transform, "orbit pair", new Vector2(-330f, 10f), OrbitPairClicked);
            AddDockingButton(rightPanelGo.transform, "place target", new Vector2(-220f, 10f), PlaceTargetClicked);
            AddDockingButton(rightPanelGo.transform, "dock", new Vector2(-110f, 10f), DockClicked);

            // Manoeuvre node panel (Block 4): right side of screen, above the instrument panel
            BuildManoeuvrePanel();

            // Hohmann transfer panel (plan 023e, Block 3): right side, above manoeuvre panel
            BuildHohmannPanel();

            _lastStageBlockCount = -1;
        }

        private void AddDockingButton(Transform parent, string label, Vector2 anchoredPos, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(label);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = new Vector2(100f, 22f);

            var img = go.AddComponent<Image>();
            img.color = new Color(0.2f, 0.2f, 0.2f, 0.9f);
            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            button.onClick.AddListener(onClick);

            var text = CreateTextLabel(go.transform, "Label", label, 11f,
                new Vector2(0.5f, 0.5f), Vector2.zero, Color.white);
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
        }

        private void PlaceTargetClicked()
        {
            if (_host?.Session != null)
                _host.Session.SpawnDockingTarget();
        }

        private void OrbitPairClicked()
        {
            if (_host != null)
                _host.SpawnOrbitalDockingPair();
        }

        private void DockClicked()
        {
            if (_host?.Session != null)
                _host.Session.TryDockWithTarget();
        }

        private void BuildStabilityHoldPanel(Transform parent)
        {
            // Placement calculation (plan 023b, Block 4, Selector panel):
            // - Reference resolution: 1280x720 (CanvasScaler.referenceResolution)
            // - Navball viewportRect: (x=0.30, width=0.40), so navball spans 30%-70% of screen
            // - Navball left edge: 0.30 × 1280 = 384px screen, 384-140=244px within mainPanel
            // - Main panel left: (1280-1000)/2 = 140px
            // - Stage stack: 80px wide at mainPanel left (0-80px)
            // - Stability panel: 80px to 200px within mainPanel (120px wide)
            // - Clearance to navball: 244-200 = 44px at reference resolution
            // Both edges are aspect-dependent through mainPanel positioning and screen size.

            const float PanelLeftPx = 80f;  // Starts after the 80px stage stack
            const float PanelWidthPx = 120f;  // Width of the column
            const float ButtonHeightPx = 18f;
            const float ButtonSpacingPx = 2f;

            _stabilityHoldPanel = new GameObject("StabilityHoldPanel");
            _stabilityHoldPanel.transform.SetParent(parent, false);
            var panelRect = _stabilityHoldPanel.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 0f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 0f);
            panelRect.anchoredPosition = new Vector2(PanelLeftPx, 0f);
            panelRect.sizeDelta = new Vector2(PanelWidthPx, 150f);

            // Shared hover label, above the column: one line naming whichever button the pointer is
            // over. The buttons show only glyphs now, so this is where the words live.
            _holdModeHoverLabel = CreateTextLabel(_stabilityHoldPanel.transform, "HoverLabel", "", 11f,
                new Vector2(0f, 1f), new Vector2(0f, 16f), new Color(0.85f, 0.9f, 1f));
            _holdModeHoverLabel.raycastTarget = false;

            // Kept OUT of the vertical layout: the panel's VerticalLayoutGroup manages every child,
            // so without this the label would be laid out as a column item and push the buttons down.
            var hoverLayout = _holdModeHoverLabel.gameObject.AddComponent<LayoutElement>();
            hoverLayout.ignoreLayout = true;

            var layout = _stabilityHoldPanel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(2, 2, 2, 2);
            layout.spacing = ButtonSpacingPx;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Build assist button
            AddHoldModeButton(_stabilityHoldPanel.transform, "assist",
                Periapsis.Sim.Physics.StabilityHoldMode.Current, ButtonHeightPx);

            // Build directional mode buttons
            AddHoldModeButton(_stabilityHoldPanel.transform, "hold prograde",
                Periapsis.Sim.Physics.StabilityHoldMode.Prograde, ButtonHeightPx, NavballSymbols.Symbol.Prograde);
            AddHoldModeButton(_stabilityHoldPanel.transform, "hold retrograde",
                Periapsis.Sim.Physics.StabilityHoldMode.Retrograde, ButtonHeightPx, NavballSymbols.Symbol.Retrograde);
            AddHoldModeButton(_stabilityHoldPanel.transform, "hold normal",
                Periapsis.Sim.Physics.StabilityHoldMode.Normal, ButtonHeightPx, NavballSymbols.Symbol.Normal);
            AddHoldModeButton(_stabilityHoldPanel.transform, "hold anti-normal",
                Periapsis.Sim.Physics.StabilityHoldMode.AntiNormal, ButtonHeightPx, NavballSymbols.Symbol.AntiNormal);
            AddHoldModeButton(_stabilityHoldPanel.transform, "hold radial out",
                Periapsis.Sim.Physics.StabilityHoldMode.RadialOut, ButtonHeightPx, NavballSymbols.Symbol.RadialOut);
            AddHoldModeButton(_stabilityHoldPanel.transform, "hold radial in",
                Periapsis.Sim.Physics.StabilityHoldMode.RadialIn, ButtonHeightPx, NavballSymbols.Symbol.RadialIn);

            AddHoldModeButton(_stabilityHoldPanel.transform, "hold target",
                Periapsis.Sim.Physics.StabilityHoldMode.Target, ButtonHeightPx, NavballSymbols.Symbol.Target);
            AddHoldModeButton(_stabilityHoldPanel.transform, "hold anti-target",
                Periapsis.Sim.Physics.StabilityHoldMode.AntiTarget, ButtonHeightPx);
            AddHoldModeButton(_stabilityHoldPanel.transform, "(manoeuvre)",
                Periapsis.Sim.Physics.StabilityHoldMode.Manoeuvre, ButtonHeightPx);
        }

        /// <summary>
        /// One selector button: a symbol, and its name on hover.
        /// <para>
        /// Icons rather than words on player request ("if possible also add the symbols to the
        /// buttons, maybe only have symbols with hover text"). The glyph comes from
        /// <see cref="NavballSymbols"/> — the same texture the marker on the ball uses — so a button
        /// cannot drift out of step with the marker it selects. Modes with no glyph (assist, and the
        /// three reserved ones) keep their text label.
        /// </para>
        /// </summary>
        private void AddHoldModeButton(Transform parent, string label,
            Periapsis.Sim.Physics.StabilityHoldMode mode, float height,
            NavballSymbols.Symbol? symbol = null)
        {
            var go = new GameObject(mode.ToString());
            go.transform.SetParent(parent, false);

            var img = go.AddComponent<Image>();
            img.color = IdleTint;

            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            button.onClick.AddListener(delegate { SetHoldMode(mode); });

            // Manoeuvre stays inert until 023d supplies a burn direction. Target / anti-target
            // become clickable once a target vessel exists (RefreshStabilityHoldPanel).
            if (mode == Periapsis.Sim.Physics.StabilityHoldMode.Manoeuvre)
                button.interactable = false;
            _holdModeButtons[mode] = button;

            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;

            if (symbol.HasValue)
            {
                // Glyph, inset so the button's tint still reads as a frame around it.
                var iconGo = new GameObject("Icon");
                iconGo.transform.SetParent(go.transform, false);
                var iconRect = iconGo.AddComponent<RectTransform>();
                iconRect.anchorMin = new Vector2(0.5f, 0.5f);
                iconRect.anchorMax = new Vector2(0.5f, 0.5f);
                iconRect.pivot = new Vector2(0.5f, 0.5f);
                iconRect.anchoredPosition = Vector2.zero;
                iconRect.sizeDelta = new Vector2(height - 6f, height - 6f);

                var icon = iconGo.AddComponent<RawImage>();
                icon.texture = NavballSymbols.Get(symbol.Value);
                icon.raycastTarget = false;
                _holdModeButtonIcons[mode] = icon;
            }
            else
            {
                var text = CreateTextLabel(go.transform, "Text", label, 10f,
                    new Vector2(0.5f, 0.5f), Vector2.zero, Color.white);
                var textRect = text.GetComponent<RectTransform>();
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.offsetMin = Vector2.zero;
                textRect.offsetMax = Vector2.zero;
                text.raycastTarget = false;
            }

            // Hover text. Unity UI has no tooltip, so this is an EventTrigger writing into one
            // shared label beside the column — cheaper than a label per button and it cannot show
            // two names at once.
            var trigger = go.AddComponent<UnityEngine.EventSystems.EventTrigger>();
            var enter = new UnityEngine.EventSystems.EventTrigger.Entry();
            enter.eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter;
            enter.callback.AddListener(delegate { ShowHoldModeHover(label); });
            trigger.triggers.Add(enter);

            var exit = new UnityEngine.EventSystems.EventTrigger.Entry();
            exit.eventID = UnityEngine.EventSystems.EventTriggerType.PointerExit;
            exit.callback.AddListener(delegate { ShowHoldModeHover(null); });
            trigger.triggers.Add(exit);

            _holdModeButtonImages[mode] = img;
        }

        /// <summary>Write (or clear) the shared hover label above the selector column.</summary>
        private void ShowHoldModeHover(string label)
        {
            if (_holdModeHoverLabel == null)
                return;
            _holdModeHoverLabel.text = label ?? "";
        }

        private void SetHoldMode(Periapsis.Sim.Physics.StabilityHoldMode mode)
        {
            if (_host?.Session != null)
            {
                _host.Session.StabilityHoldMode = mode;
            }
        }

        private void RefreshStabilityHoldPanel(FlightHudSnapshot snapshot)
        {
            if (_stabilityHoldPanel == null)
                return;

            bool assistOn = snapshot.StabilityAssistEnabled;
            bool directionalAvailable = snapshot.DirectionalHoldAvailable;
            var activeMode = snapshot.ActiveHoldMode;

            // Update each button's state
            foreach (var kvp in _holdModeButtonImages)
            {
                var mode = kvp.Key;
                var img = kvp.Value;
                bool isActive = mode == activeMode;

                // Determine if button should be greyed out
                bool hasTarget = snapshot.TargetDistanceMetres.HasValue;
                bool isTargetMode = mode == Periapsis.Sim.Physics.StabilityHoldMode.Target ||
                                    mode == Periapsis.Sim.Physics.StabilityHoldMode.AntiTarget;
                bool isDirectional = mode != Periapsis.Sim.Physics.StabilityHoldMode.Current &&
                                     mode < Periapsis.Sim.Physics.StabilityHoldMode.Target;
                bool isReserved = mode == Periapsis.Sim.Physics.StabilityHoldMode.Manoeuvre ||
                                  (isTargetMode && !hasTarget);
                bool shouldBeGreyed = !assistOn && !isActive;  // Dim when assist off, except active mode
                shouldBeGreyed = shouldBeGreyed || (isDirectional && !directionalAvailable);
                shouldBeGreyed = shouldBeGreyed || isReserved;

                Button modeButton;
                if (_holdModeButtons.TryGetValue(mode, out modeButton) &&
                    mode != Periapsis.Sim.Physics.StabilityHoldMode.Manoeuvre)
                    modeButton.interactable = !isReserved;

                // Set the tint based on button state
                if (shouldBeGreyed)
                {
                    img.color = new Color(0.15f, 0.15f, 0.15f, 1f);  // Very dim grey
                }
                else if (isActive)
                {
                    img.color = OnTint;  // Bright green for active
                }
                else
                {
                    img.color = IdleTint;  // Normal tint for inactive
                }
            }
        }

        private static readonly Color IdleTint = new Color(0.25f, 0.25f, 0.25f, 1f);
        private static readonly Color OnTint = new Color(0.2f, 0.5f, 0.32f, 1f);

        // ── Manoeuvre node panel (Block 4) ──────────────────────────────

        private void BuildManoeuvrePanel()
        {
            // Panel anchored to the right side of the screen, above the instrument panel.
            _manoeuvrePanel = new GameObject("ManoeuvrePanel");
            _manoeuvrePanel.transform.SetParent(_canvasGo.transform, false);
            var panelRect = _manoeuvrePanel.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(1f, 0f);
            panelRect.anchorMax = new Vector2(1f, 0f);
            panelRect.pivot = new Vector2(1f, 0f);
            panelRect.anchoredPosition = new Vector2(-10f, 180f);
            panelRect.sizeDelta = new Vector2(160f, 140f);

            // Semi-transparent background
            var bg = _manoeuvrePanel.AddComponent<Image>();
            bg.color = new Color(0.1f, 0.1f, 0.15f, 0.85f);

            var layout = _manoeuvrePanel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(6, 6, 4, 4);
            layout.spacing = 2f;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Title
            var title = CreateManoeuvreLabel(_manoeuvrePanel.transform, "Title", "manoeuvre", 10f,
                new Color(0.7f, 0.85f, 1f));
            title.alignment = TextAlignmentOptions.Center;

            // Status / info text (shows node details or "no node")
            _manoeuvreInfoText = CreateManoeuvreLabel(_manoeuvrePanel.transform, "InfoText", "", 9f, Color.white);
            _manoeuvreInfoText.alignment = TextAlignmentOptions.Left;

            // Status message (for brief feedback like "cannot add node")
            _manoeuvreStatusText = CreateManoeuvreLabel(_manoeuvrePanel.transform, "StatusText", "", 10f,
                new Color(1f, 0.6f, 0.4f));
            _manoeuvreStatusText.alignment = TextAlignmentOptions.Center;

            // Δv component editors: prograde, normal, radial
            BuildComponentRow(_manoeuvrePanel.transform, "prograde", 0);
            BuildComponentRow(_manoeuvrePanel.transform, "normal", 1);
            BuildComponentRow(_manoeuvrePanel.transform, "radial", 2);
            BuildTimeRow(_manoeuvrePanel.transform);

            // Button row: Add, Execute, Delete
            var buttonRow = new GameObject("ButtonRow");
            buttonRow.transform.SetParent(_manoeuvrePanel.transform, false);
            var rowRect = buttonRow.AddComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(0f, 18f);
            var rowLayout = buttonRow.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 4f;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = true;

            AddManoeuvreButton(buttonRow.transform, "add", OnAddNodeClicked);
            AddManoeuvreButton(buttonRow.transform, "del", OnDeleteClicked);

            _manoeuvrePanel.SetActive(false);
        }

        private void BuildComponentRow(Transform parent, string label, int componentIndex)
        {
            var row = new GameObject("Row_" + label);
            row.transform.SetParent(parent, false);
            var rowRect = row.AddComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(0f, 16f);

            var rowLayout = row.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 2f;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = true;

            // Label
            var lbl = CreateManoeuvreLabel(row.transform, "Label", label, 8f, new Color(0.7f, 0.7f, 0.7f));
            lbl.alignment = TextAlignmentOptions.Left;
            var lblLE = lbl.gameObject.AddComponent<LayoutElement>();
            lblLE.preferredWidth = 45f;

            // Minus button (-1 m/s, hold to repeat)
            var minusBtn = AddRepeatButton(row.transform, "-", delegate { OnAdjustDeltaV(componentIndex, -1.0); });
            var minusLE = minusBtn.gameObject.AddComponent<LayoutElement>();
            minusLE.preferredWidth = 20f;

            // Plus button (+1 m/s, hold to repeat)
            var plusBtn = AddRepeatButton(row.transform, "+", delegate { OnAdjustDeltaV(componentIndex, 1.0); });
            var plusLE = plusBtn.gameObject.AddComponent<LayoutElement>();
            plusLE.preferredWidth = 20f;
        }

        private void BuildTimeRow(Transform parent)
        {
            var row = new GameObject("Row_time");
            row.transform.SetParent(parent, false);
            var rowRect = row.AddComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(0f, 16f);

            var rowLayout = row.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 2f;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = true;

            // Label
            var lbl = CreateManoeuvreLabel(row.transform, "Label", "time", 8f, new Color(0.7f, 0.7f, 0.7f));
            lbl.alignment = TextAlignmentOptions.Left;
            var lblLE = lbl.gameObject.AddComponent<LayoutElement>();
            lblLE.preferredWidth = 45f;

            // Minus button (-1 s, hold to repeat)
            var minusBtn = AddRepeatButton(row.transform, "-", delegate { OnAdjustTime(-1.0); });
            var minusLE = minusBtn.gameObject.AddComponent<LayoutElement>();
            minusLE.preferredWidth = 20f;

            // Plus button (+1 s, hold to repeat)
            var plusBtn = AddRepeatButton(row.transform, "+", delegate { OnAdjustTime(1.0); });
            var plusLE = plusBtn.gameObject.AddComponent<LayoutElement>();
            plusLE.preferredWidth = 20f;
        }

        private static TextMeshProUGUI CreateManoeuvreLabel(Transform parent, string name, string content,
            float fontSize, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(0f, fontSize + 6f);

            var text = go.AddComponent<TextMeshProUGUI>();
            text.text = content;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.raycastTarget = false;
            return text;
        }

        private static Button AddManoeuvreButton(Transform parent, string label,
            UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("Btn_" + label);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(40f, 16f);

            var img = go.AddComponent<Image>();
            img.color = new Color(0.2f, 0.2f, 0.25f, 0.9f);

            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            button.onClick.AddListener(onClick);

            var text = CreateManoeuvreLabel(go.transform, "Label", label, 9f, Color.white);
            text.alignment = TextAlignmentOptions.Center;
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            text.raycastTarget = false;

            return button;
        }

        private Button AddRepeatButton(Transform parent, string label, UnityEngine.Events.UnityAction onRepeat)
        {
            var go = new GameObject("Btn_" + label);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(40f, 16f);

            var img = go.AddComponent<Image>();
            img.color = new Color(0.2f, 0.2f, 0.25f, 0.9f);

            var button = go.AddComponent<Button>();
            button.targetGraphic = img;

            // Add repeat behavior via EventTrigger
            var repeater = go.AddComponent<RepeatButton>();
            repeater.onRepeat.AddListener(onRepeat);

            var text = CreateManoeuvreLabel(go.transform, "Label", label, 9f, Color.white);
            text.alignment = TextAlignmentOptions.Center;
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            text.raycastTarget = false;

            return button;
        }

        private void UpdateManoeuvrePanel(FlightHudSnapshot snapshot)
        {
            if (_manoeuvrePanel == null)
                return;

            // Panel is always visible so the player can add the first node.
            // Node details (info, component rows) only show when a node exists.
            _manoeuvrePanel.SetActive(true);
            bool hasNode = snapshot.ManoeuvreNodeDeltaV.HasValue;
            
            // Hide/show node-detail children (info, status, component rows) but keep title and button row visible.
            foreach (Transform child in _manoeuvrePanel.transform)
            {
                var childName = child.name;
                // Keep title and button row always visible; hide the rest when no node.
                if (childName == "Title" || childName == "ButtonRow")
                    continue;
                child.gameObject.SetActive(hasNode);
            }
            
            if (!hasNode)
                return;

            var dv = snapshot.ManoeuvreNodeDeltaV.Value;
            var remaining = snapshot.ManoeuvreNodeRemainingDeltaV ?? 0.0;

            // Format UT as countdown to node
            string utText;
            if (snapshot.ManoeuvreNodeUt.HasValue && _host?.Session != null)
            {
                var vesselUt = _host.Session.World?.UniversalTime ?? 0.0;
                var dt = snapshot.ManoeuvreNodeUt.Value - vesselUt;
                if (dt < 0)
                    utText = "NOW";
                else if (dt < 60)
                    utText = string.Format("T-{0:F1}s", dt);
                else if (dt < 3600)
                    utText = string.Format("T-{0:F0}m {1:F0}s", System.Math.Floor(dt / 60), dt % 60);
                else
                    utText = string.Format("T-{0:F0}h {1:F0}m", System.Math.Floor(dt / 3600), System.Math.Floor((dt % 3600) / 60));
            }
            else
            {
                utText = "T-?";
            }

            _manoeuvreInfoText.text = string.Format(
                "{0}  |Dv| {1:F1}\n  pro {2:+0.0;-0.0;0}  nrm {3:+0.0;-0.0;0}  rad {4:+0.0;-0.0;0}",
                utText, remaining,
                dv.Prograde, dv.Normal, dv.Radial);
        }

        private void OnAddNodeClicked()
        {
            if (_host?.Session == null) return;
            if (!_host.Session.TryAddManoeuvreNode(0, 0, 0, out var reason))
            {
                ShowManoeuvreStatus(reason ?? "cannot add node");
            }
            else
            {
                ShowManoeuvreStatus("node added");
            }
        }

        private void OnDeleteClicked()
        {
            if (_host?.Session == null) return;
            _host.Session.RemoveSelectedManoeuvre();
            ShowManoeuvreStatus("deleted");
        }

        private void OnAdjustDeltaV(int componentIndex, double amount)
        {
            if (_host?.Session?.ManoeuvrePlan == null) return;
            double pro = componentIndex == 0 ? amount : 0;
            double nrm = componentIndex == 1 ? amount : 0;
            double rad = componentIndex == 2 ? amount : 0;
            _host.Session.ManoeuvrePlan.AdjustSelectedDeltaV(pro, nrm, rad);
        }

        private void OnAdjustTime(double deltaSeconds)
        {
            if (_host?.Session == null) return;
            _host.Session.AdjustManoeuvreNodeTime(deltaSeconds);
        }

        private float _statusFadeTimer;
        private void ShowManoeuvreStatus(string message)
        {
            if (_manoeuvreStatusText == null) return;
            _manoeuvreStatusText.text = message;
            _statusFadeTimer = 2.0f;
        }

        // ── End manoeuvre node panel ────────────────────────────────────

        // ── Hohmann transfer panel (plan 023e, Block 3) ────────────────

        private void BuildHohmannPanel()
        {
            // Panel anchored to the right side of the screen, above the manoeuvre panel.
            _hohmannPanel = new GameObject("HohmannPanel");
            _hohmannPanel.transform.SetParent(_canvasGo.transform, false);
            var panelRect = _hohmannPanel.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(1f, 0f);
            panelRect.anchorMax = new Vector2(1f, 0f);
            panelRect.pivot = new Vector2(1f, 0f);
            panelRect.anchoredPosition = new Vector2(-10f, 340f);
            panelRect.sizeDelta = new Vector2(160f, 0f); // Height driven by content

            // Semi-transparent background
            var bg = _hohmannPanel.AddComponent<Image>();
            bg.color = new Color(0.1f, 0.1f, 0.15f, 0.85f);

            var layout = _hohmannPanel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(6, 6, 4, 4);
            layout.spacing = 2f;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Grow panel vertically to fit content
            var panelCsf = _hohmannPanel.AddComponent<ContentSizeFitter>();
            panelCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Title
            var title = CreateManoeuvreLabel(_hohmannPanel.transform, "Title", "transfer", 10f,
                new Color(0.7f, 0.85f, 1f));
            title.alignment = TextAlignmentOptions.Center;

            // Dropdown button (shows selected target, toggles list)
            var dropdownBtn = new GameObject("DropdownBtn");
            dropdownBtn.transform.SetParent(_hohmannPanel.transform, false);
            var ddRect = dropdownBtn.AddComponent<RectTransform>();
            ddRect.sizeDelta = new Vector2(0f, 20f);
            var ddLe = dropdownBtn.AddComponent<UnityEngine.UI.LayoutElement>();
            ddLe.preferredHeight = 20f;
            ddLe.minHeight = 20f;
            var ddImg = dropdownBtn.AddComponent<Image>();
            ddImg.color = new Color(0.25f, 0.25f, 0.3f, 0.9f);
            var ddButton = dropdownBtn.AddComponent<Button>();
            ddButton.targetGraphic = ddImg;
            ddButton.onClick.AddListener(ToggleHohmannTargetList);
            _hohmannDropdownText = CreateManoeuvreLabel(dropdownBtn.transform, "Label", "select target", 9f, Color.white);
            _hohmannDropdownText.alignment = TextAlignmentOptions.Center;
            var ddTextRect = _hohmannDropdownText.GetComponent<RectTransform>();
            ddTextRect.anchorMin = Vector2.zero;
            ddTextRect.anchorMax = Vector2.one;
            ddTextRect.offsetMin = Vector2.zero;
            ddTextRect.offsetMax = Vector2.zero;
            _hohmannDropdownText.raycastTarget = false;

            // Target list container (hidden by default, shown when dropdown is open)
            var listContainer = new GameObject("TargetList");
            listContainer.transform.SetParent(_hohmannPanel.transform, false);
            var listRect = listContainer.AddComponent<RectTransform>();
            listRect.sizeDelta = new Vector2(0f, 0f);
            var llg = listContainer.AddComponent<VerticalLayoutGroup>();
            llg.spacing = 3f;
            llg.childForceExpandWidth = true;
            llg.childForceExpandHeight = false;
            var csf = listContainer.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _hohmannTargetListContainer = listContainer.transform;
            listContainer.SetActive(false); // Hidden by default

            // Empty list message (shown when no eligible targets)
            _hohmannEmptyText = CreateManoeuvreLabel(_hohmannPanel.transform, "EmptyText", "", 9f,
                new Color(0.6f, 0.6f, 0.6f));
            _hohmannEmptyText.alignment = TextAlignmentOptions.Center;

            // Plan transfer button
            var planBtn = new GameObject("PlanTransferBtn");
            planBtn.transform.SetParent(_hohmannPanel.transform, false);
            var planRect = planBtn.AddComponent<RectTransform>();
            planRect.sizeDelta = new Vector2(0f, 20f);
            var planLe = planBtn.AddComponent<UnityEngine.UI.LayoutElement>();
            planLe.preferredHeight = 20f;
            planLe.minHeight = 20f;
            var planImg = planBtn.AddComponent<Image>();
            planImg.color = new Color(0.2f, 0.3f, 0.2f, 0.9f);
            var planButton = planBtn.AddComponent<Button>();
            planButton.targetGraphic = planImg;
            planButton.onClick.AddListener(OnPlanTransferClicked);
            var planText = CreateManoeuvreLabel(planBtn.transform, "Label", "plan transfer", 9f, Color.white);
            planText.alignment = TextAlignmentOptions.Center;
            var planTextRect = planText.GetComponent<RectTransform>();
            planTextRect.anchorMin = Vector2.zero;
            planTextRect.anchorMax = Vector2.one;
            planTextRect.offsetMin = Vector2.zero;
            planTextRect.offsetMax = Vector2.zero;
            planText.raycastTarget = false;

            // Result text (shows wait time, Δv after planning)
            _hohmannResultText = CreateManoeuvreLabel(_hohmannPanel.transform, "ResultText", "", 9f, Color.white);
            _hohmannResultText.alignment = TextAlignmentOptions.Left;

            // Status message (for brief feedback like failures)
            _hohmannStatusText = CreateManoeuvreLabel(_hohmannPanel.transform, "StatusText", "", 9f,
                new Color(1f, 0.6f, 0.4f));
            _hohmannStatusText.alignment = TextAlignmentOptions.Center;

            _hohmannPanel.SetActive(false);
        }

        private void UpdateHohmannPanel()
        {
            if (_hohmannPanel == null || _host?.Session == null)
                return;

            var targets = _host.Session.GetEligibleHohmannTargets();
            bool hasTargets = targets.Count > 0;
            bool hasResult = _hohmannResultText != null && !string.IsNullOrEmpty(_hohmannResultText.text);

            // Show panel when there are targets or a result is being displayed
            _hohmannPanel.SetActive(hasTargets || hasResult);

            if (!hasTargets && !hasResult)
                return;

            // Rebuild target button list if needed
            RebuildHohmannTargetList(targets);

            // Show/hide empty text
            if (_hohmannEmptyText != null)
            {
                _hohmannEmptyText.text = hasTargets ? "" : "no sibling bodies";
            }
        }

        private int _lastHohmannTargetCount = -1;
        private void RebuildHohmannTargetList(IReadOnlyList<BodyRecord> targets)
        {
            if (_hohmannTargetListContainer == null)
                return;

            // Only rebuild when the count changes
            if (targets.Count == _lastHohmannTargetCount)
                return;
            _lastHohmannTargetCount = targets.Count;

            // Clear existing buttons
            foreach (Transform child in _hohmannTargetListContainer)
            {
                Destroy(child.gameObject);
            }

            // Build one button per eligible target
            for (int i = 0; i < targets.Count; i++)
            {
                var body = targets[i];
                var roleLabel = GetBodyRoleName(body.Id);
                AddHohmannTargetButton(_hohmannTargetListContainer, roleLabel, body.Id);
            }
        }

        private void AddHohmannTargetButton(Transform parent, string label, int bodyId)
        {
            var go = new GameObject("Target_" + bodyId);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(0f, 60f);

            // Force layout to respect the height
            var le = go.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = 20f;
            le.minHeight = 20f;

            var img = go.AddComponent<Image>();
            img.color = new Color(0.2f, 0.2f, 0.25f, 0.9f);

            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            int capturedId = bodyId;
            button.onClick.AddListener(delegate { OnHohmannTargetSelected(capturedId); });

            var text = CreateManoeuvreLabel(go.transform, "Label", label, 9f, Color.white);
            text.alignment = TextAlignmentOptions.Center;
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            text.raycastTarget = false;
        }

        private void OnHohmannTargetSelected(int bodyId)
        {
            _selectedHohmannTargetId = bodyId;
            // Update dropdown text and hide the list
            if (_hohmannDropdownText != null)
                _hohmannDropdownText.text = GetBodyRoleName(bodyId);
            _hohmannListOpen = false;
            if (_hohmannTargetListContainer != null)
                _hohmannTargetListContainer.gameObject.SetActive(false);
        }

        private void ToggleHohmannTargetList()
        {
            _hohmannListOpen = !_hohmannListOpen;
            if (_hohmannTargetListContainer != null)
                _hohmannTargetListContainer.gameObject.SetActive(_hohmannListOpen);
        }

        private void OnPlanTransferClicked()
        {
            if (_host?.Session == null) return;

            if (_selectedHohmannTargetId < 0)
            {
                ShowHohmannStatus("select a target first");
                return;
            }

            if (_host.Session.TryPlanHohmannTo(_selectedHohmannTargetId, out var reason,
                out var waitTime, out var totalDeltaV))
            {
                var targetName = GetBodyRoleName(_selectedHohmannTargetId);
                var waitStr = FormatWaitTime(waitTime);
                ShowHohmannResult($"transfer to {targetName}\nwait: {waitStr}  Dv: {totalDeltaV:F1} m/s");
            }
            else
            {
                ShowHohmannStatus(reason ?? "transfer failed");
            }
        }

        private static string FormatWaitTime(double seconds)
        {
            if (seconds < 60) return $"{seconds:F0}s";
            if (seconds < 3600) return $"{(int)(seconds / 60)}m {(int)(seconds % 60)}s";
            if (seconds < 86400) return $"{(int)(seconds / 3600)}h {(int)((seconds % 3600) / 60)}m";
            return $"{(int)(seconds / 86400)}d {(int)((seconds % 86400) / 3600)}h";
        }

        private void ShowHohmannResult(string message)
        {
            if (_hohmannResultText == null) return;
            _hohmannResultText.text = message + "\ncoplanar approximation, circular at SMA \u2014 trim the node";
        }

        private void ShowHohmannStatus(string message)
        {
            if (_hohmannStatusText == null) return;
            _hohmannStatusText.text = message;
            _hohmannStatusFadeTimer = 2.0f;
        }

        /// <summary>
        /// Map body id to its role name from docs/06-terminology.md §3.
        /// Returns a fallback for unknown ids.
        /// </summary>
        private static string GetBodyRoleName(int bodyId)
        {
            switch (bodyId)
            {
                case 1: return "the star";
                case 2: return "the inner scorched world";
                case 3: return "the veiled world";
                case 4: return "the veiled world's captured moon";
                case 5: return "the home body";
                case 6: return "the home body's major moon";
                case 7: return "the home body's minor moon";
                case 8: return "the rust world";
                case 9: return "the rust world's moon";
                case 10: return "the lone belt world";
                case 11: return "the ocean moon";
                case 12: return "the ice moon";
                case 13: return "the great moon";
                case 14: return "the tumbling moon";
                case 15: return "the polar moon";
                default: return "body " + bodyId;
            }
        }

        // ── End Hohmann transfer panel ─────────────────────────────────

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
