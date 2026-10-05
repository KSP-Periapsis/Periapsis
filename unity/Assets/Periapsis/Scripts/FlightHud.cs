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
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Flight instrument strip (plan 023a, Block 5): runtime Canvas + TMP displaying
    /// current flight state, per-stage engine rows, and fuel bar. Visible only in Flight mode.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class FlightHud : MonoBehaviour
    {
        private GameObject _canvasGo;
        private DemoFreePlayHost _host;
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
        private RectTransform _fuelBarRect;
        private TextMeshProUGUI _fuelBarLabel;
        private const float FuelBarWidth = 90f;
        private const float FuelBarHeight = 9f;
        private readonly Dictionary<Periapsis.Sim.Physics.StabilityHoldMode, Button> _holdModeButtons =
            new Dictionary<Periapsis.Sim.Physics.StabilityHoldMode, Button>();
        // Plan 051 Block 4: per-stage stack rows (engines, decouplers, chutes with counts and next-stage marker).
        private RectTransform _stageEnginesPanel;
        private GameObject _stabilityHoldPanel;
        private readonly Dictionary<Periapsis.Sim.Physics.StabilityHoldMode, RawImage> _holdModeButtonIcons =
            new Dictionary<Periapsis.Sim.Physics.StabilityHoldMode, RawImage>();
        private TextMeshProUGUI _holdModeHoverLabel;

        private readonly Dictionary<Periapsis.Sim.Physics.StabilityHoldMode, Image> _holdModeButtonImages =
            new Dictionary<Periapsis.Sim.Physics.StabilityHoldMode, Image>();

        // ── Burn execution bar (plan 035) ──
        private GameObject _burnBarPanel;
        private Image _burnBarFill;
        private Image _burnBarAmberFill;
        private Image _burnBarRedFill;
        private TextMeshProUGUI _burnBarLabel;
        private TextMeshProUGUI _burnBarStagingLabel;
        private TextMeshProUGUI _stageTotalDvLabel;

        // Burn-bar split between the active stage (blue) and what later stages must supply (orange,
        // red when even they fall short). Frozen while a burn runs, so only the blue band shrinks as
        // fuel is burned; re-split on a staging event or a node edit. See UpdateBurnBar.
        private bool _burnSplitFrozen;
        private double _burnLaterDv;
        private double _burnShortDv;
        private double _burnPrevActiveDv;
        private double _burnPrevRemainingDv;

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
            // ApplyMode hid the HUD outside flight; do not switch it back on below.
            if (WorldState.CurrentMode != WorldMode.Flight)
                return;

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
            // ASCII markers, not U+25CF/U+25EF: LiberationSans SDF has no geometric-shapes
            // coverage, so those rendered as hollow squares and logged a missing-glyph warning
            // every frame. Colour below already carries the on/off distinction.
            _rcsText.text = snapshot.Value.RcsEnabled ? "[x] RCS" : "[ ] RCS";
            _rcsText.color = snapshot.Value.RcsEnabled ? UiTheme.Good : UiTheme.TextDim;

            // Update assist lamp
            _assistText.text = snapshot.Value.StabilityAssistEnabled ? "[x] assist" : "[ ] assist";
            _assistText.color = snapshot.Value.StabilityAssistEnabled ? UiTheme.Good : UiTheme.TextDim;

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

            UpdateStageStack(snapshot.Value.StageStack);

            // Craft total Δv (plan 061 §C)
            if (_stageTotalDvLabel != null)
            {
                var totalDv = snapshot.Value.CraftTotalDeltaV;
                _stageTotalDvLabel.text = totalDv > 0
                    ? $"Σ {totalDv:0} m/s <size=12>vac</size>"
                    : "";
            }

            // Update burn execution bar (plan 035)
            UpdateBurnBar(snapshot.Value);

            // Update Hohmann transfer panel (plan 023e, Block 3)
            UpdateHohmannPanel();
        }

        private double GetSpeedForMode(FlightHudSnapshot snapshot)
        {
            switch (snapshot.EffectiveViewMode)
            {
                case FlightViewMode.Surface:
                case FlightViewMode.Rover:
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
                case FlightViewMode.Rover:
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
                case FlightViewMode.Rover:
                    return "rover";
                default:
                    return "orbit";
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
            canvas.sortingOrder = UiLayers.Hud;
            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            _canvasGo.AddComponent<GraphicRaycaster>();

            // Create main instrument panel at the bottom center
            var mainPanelGo = new GameObject("InstrumentPanel");
            mainPanelGo.transform.SetParent(_canvasGo.transform, false);
            var mainRect = mainPanelGo.AddComponent<RectTransform>();
            mainRect.anchorMin = new Vector2(0.5f, 0f);
            mainRect.anchorMax = new Vector2(0.5f, 0f);
            mainRect.pivot = new Vector2(0.5f, 0f);
            mainRect.anchoredPosition = new Vector2(0f, 30f);
            mainRect.sizeDelta = new Vector2(1500f, 225f);

            // Left side: fuel bar
            var leftPanelGo = new GameObject("LeftPanel");
            leftPanelGo.transform.SetParent(mainPanelGo.transform, false);
            var leftRect = leftPanelGo.AddComponent<RectTransform>();
            leftRect.anchorMin = new Vector2(0f, 0f);
            leftRect.anchorMax = new Vector2(0f, 1f);
            leftRect.pivot = new Vector2(0f, 0f);
            leftRect.anchoredPosition = new Vector2(0f, 0f);
            leftRect.sizeDelta = new Vector2(120f, 225f);

            // Fuel bar
            var fuelBarGo = new GameObject("FuelBar");
            fuelBarGo.transform.SetParent(leftPanelGo.transform, false);
            // Moved into the stage stack once it exists (below): it sits right of the active
            // stage's tiles, placed each frame by PositionStageFuelBar.
            var fuelBarRect = fuelBarGo.AddComponent<RectTransform>();
            fuelBarRect.anchorMin = Vector2.zero;
            fuelBarRect.anchorMax = Vector2.zero;
            fuelBarRect.pivot = new Vector2(0f, 0.5f);
            fuelBarRect.sizeDelta = new Vector2(FuelBarWidth, FuelBarHeight);
            _fuelBarRect = fuelBarRect;

            // Fuel bar background
            var fuelBg = fuelBarGo.AddComponent<Image>();
            fuelBg.color = UiTheme.BarTrack;

            // Fuel bar fill
            var fuelFillGo = new GameObject("Fill");
            fuelFillGo.transform.SetParent(fuelBarGo.transform, false);
            var fuelFillRect = fuelFillGo.AddComponent<RectTransform>();
            fuelFillRect.anchorMin = Vector2.zero;
            fuelFillRect.anchorMax = new Vector2(1f, 1f);
            fuelFillRect.offsetMin = Vector2.zero;
            fuelFillRect.offsetMax = Vector2.zero;
            _fuelBarImage = fuelFillGo.AddComponent<Image>();
            _fuelBarImage.color = UiTheme.Good;

            // Percentage just right of the bar.
            var fuelLabelGo = new GameObject("Percent");
            fuelLabelGo.transform.SetParent(fuelBarGo.transform, false);
            var fuelLabelRect = fuelLabelGo.AddComponent<RectTransform>();
            fuelLabelRect.anchorMin = new Vector2(1f, 0.5f);
            fuelLabelRect.anchorMax = new Vector2(1f, 0.5f);
            fuelLabelRect.pivot = new Vector2(0f, 0.5f);
            fuelLabelRect.anchoredPosition = new Vector2(6f, 0f);
            fuelLabelRect.sizeDelta = new Vector2(90f, 21f);
            _fuelBarLabel = fuelLabelGo.AddComponent<TextMeshProUGUI>();
            _fuelBarLabel.font = TMP_Settings.defaultFontAsset;
            _fuelBarLabel.fontSize = UiTheme.FontSmall;
            _fuelBarLabel.color = UiTheme.Text;
            _fuelBarLabel.alignment = TextAlignmentOptions.MidlineLeft;
            _fuelBarLabel.raycastTarget = false;

            // Stability hold mode selector panel (between left panel and navball)
            BuildStabilityHoldPanel(mainPanelGo.transform);

            // Right side: instruments (altitude, speed, Ap/Pe, throttle, TWR, attitude)
            var rightPanelGo = new GameObject("RightPanel");
            rightPanelGo.transform.SetParent(mainPanelGo.transform, false);
            var rightRect = rightPanelGo.AddComponent<RectTransform>();
            rightRect.anchorMin = new Vector2(1f, 0f);
            rightRect.anchorMax = new Vector2(1f, 1f);
            rightRect.pivot = new Vector2(1f, 0f);
            rightRect.anchoredPosition = new Vector2(0f, 0f);
            rightRect.sizeDelta = new Vector2(600f, 225f);

            // Create text labels on the right panel
            _altitudeText = CreateTextLabel(rightPanelGo.transform, "AltitudeLabel", "", UiTheme.FontBody,
                new Vector2(1f, 1f), new Vector2(-15f, -15f), UiTheme.Text);

            _speedText = CreateTextLabel(rightPanelGo.transform, "SpeedLabel", "", UiTheme.FontBody,
                new Vector2(1f, 1f), new Vector2(-15f, -45f), UiTheme.Text);

            _apoapsisText = CreateTextLabel(rightPanelGo.transform, "ApoapsisLabel", "", UiTheme.FontBody,
                new Vector2(1f, 1f), new Vector2(-15f, -75f), UiTheme.Text);

            _throttleText = CreateTextLabel(rightPanelGo.transform, "ThrottleLabel", "", UiTheme.FontBody,
                new Vector2(1f, 1f), new Vector2(-15f, -105f), UiTheme.Text);

            _twrText = CreateTextLabel(rightPanelGo.transform, "TWRLabel", "", UiTheme.FontBody,
                new Vector2(1f, 1f), new Vector2(-15f, -135f), UiTheme.Text);

            _attitudeText = CreateTextLabel(rightPanelGo.transform, "AttitudeLabel", "", UiTheme.FontBody,
                new Vector2(1f, 0f), new Vector2(-15f, 15f), UiTheme.Text);

            // Bottom right: lamps and indicators
            _rcsText = CreateTextLabel(rightPanelGo.transform, "RCSLabel", "", UiTheme.FontSmall,
                new Vector2(1f, 0f), new Vector2(-15f, 45f), UiTheme.Text);

            _assistText = CreateTextLabel(rightPanelGo.transform, "AssistLabel", "", UiTheme.FontSmall,
                new Vector2(1f, 0f), new Vector2(-15f, 67.5f), UiTheme.Text);

            _viewModeText = CreateTextLabel(rightPanelGo.transform, "ViewModeLabel", "", UiTheme.FontSmall,
                new Vector2(1f, 0f), new Vector2(-15f, 90f), UiTheme.Text);

            _warpText = CreateTextLabel(rightPanelGo.transform, "WarpLabel", "", UiTheme.FontSmall,
                new Vector2(1f, 0f), new Vector2(-15f, 112.5f), UiTheme.Text);

            _dockingText = CreateTextLabel(rightPanelGo.transform, "DockingLabel", "", UiTheme.FontSmall,
                new Vector2(1f, 1f), new Vector2(-15f, -165f), UiTheme.Text);

            // One row above the attitude readout, which runs along the panel's bottom edge.
            const float DockButtonsY = 60f;
            AddDockingButton(rightPanelGo.transform, "orbit pair", new Vector2(-495f, DockButtonsY), OrbitPairClicked);
            AddDockingButton(rightPanelGo.transform, "place target", new Vector2(-330f, DockButtonsY), PlaceTargetClicked);
            AddDockingButton(rightPanelGo.transform, "dock", new Vector2(-165f, DockButtonsY), DockClicked);

            // Manoeuvre node panel (Block 4): right side of screen, above the instrument panel

            // Hohmann transfer panel (plan 023e, Block 3): right side, above manoeuvre panel
            BuildHohmannPanel();

            // Burn execution bar (plan 035): left of navball
            BuildBurnBar(mainPanelGo.transform);

            // Per-stage stack rows (plan 051 Block 4): bottom-left, above the instrument panel
            var stagePanelGo = new GameObject("StageStackPanel");
            stagePanelGo.transform.SetParent(_canvasGo.transform, false);
            _stageEnginesPanel = stagePanelGo.AddComponent<RectTransform>();
            _stageEnginesPanel.anchorMin = new Vector2(0f, 0f);
            _stageEnginesPanel.anchorMax = new Vector2(0f, 0f);
            _stageEnginesPanel.pivot = new Vector2(0f, 0f);
            _stageEnginesPanel.anchoredPosition = new Vector2(15f, 270f);
            _stageEnginesPanel.sizeDelta = new Vector2(330f, 0f);
            _fuelBarRect.SetParent(_stageEnginesPanel, false);

            // Craft total Δv label above the stage rows (plan 061 §C)
            var totalDvGo = new GameObject("TotalDv");
            totalDvGo.transform.SetParent(_stageEnginesPanel, false);
            var totalDvRect = totalDvGo.AddComponent<RectTransform>();
            totalDvRect.anchorMin = new Vector2(0f, 1f);
            totalDvRect.anchorMax = new Vector2(1f, 1f);
            totalDvRect.pivot = new Vector2(0f, 1f);
            totalDvRect.anchoredPosition = new Vector2(0f, 0f);
            totalDvRect.sizeDelta = new Vector2(0f, 21f);
            _stageTotalDvLabel = totalDvGo.AddComponent<TextMeshProUGUI>();
            _stageTotalDvLabel.font = TMP_Settings.defaultFontAsset;
            _stageTotalDvLabel.fontSize = UiTheme.FontSmall;
            _stageTotalDvLabel.color = UiTheme.Accent;
            _stageTotalDvLabel.alignment = TextAlignmentOptions.MidlineLeft;
            _stageTotalDvLabel.raycastTarget = false;
            _stageTotalDvLabel.text = "";

        }

        // Plan 052 Block 5: one row per stage, one tile per icon group.
        private readonly List<StageTileBuilder> _stageTileBuilders = new List<StageTileBuilder>();
        private int _lastStageRowCount = -1;

        /// <summary>
        /// One row per stage, each showing that stage's icon tiles grouped by (kind, state). Icons
        /// only: an install path is always required, so there is no text fallback (AGENTS.md,
        /// "The install is always present").
        /// </summary>
        private void UpdateStageStack(IReadOnlyList<Periapsis.Sim.Craft.StageStackRow> rows)
        {
            if (_stageEnginesPanel == null)
                return;

            // Retries until the texture catalogue exists; after that it is a no-op.
            StageIconAtlas.EnsureLoaded();
            var count = rows == null ? 0 : rows.Count;

            if (count != _lastStageRowCount)
            {
                RebuildStageRows(count);
                _lastStageRowCount = count;
            }

            for (int i = 0; i < count; i++)
                UpdateIconRow(i, rows[i]);

            PositionStageFuelBar(rows);
        }

        /// <summary>
        /// Park the current-stage fuel bar just right of the active row's tiles: the row with
        /// burning engines, else the row with activated (lit) engines, else the next stage to fire.
        /// Hidden with no rows. Rows sit at y = i * RowHeight, as built by RebuildStageRows.
        /// <para>
        /// The activated-engine step is the fix for a playtest report (2026-09-29): cutting the
        /// throttle stops every engine "burning", so the bar jumped to the next stage to fire — a
        /// bare decoupler at 0 % — and the running stage's fuel disappeared. A lit engine at zero
        /// throttle is still the stage being flown.
        /// </para>
        /// </summary>
        private void PositionStageFuelBar(IReadOnlyList<Periapsis.Sim.Craft.StageStackRow> rows)
        {
            if (_fuelBarRect == null)
                return;

            var target = -1;
            if (rows != null)
            {
                for (int i = 0; i < rows.Count && target < 0; i++)
                    if (rows[i].BurningEngineCount > 0) target = i;
                for (int i = 0; i < rows.Count && target < 0; i++)
                    if (rows[i].ActivatedEngineCount > 0) target = i;
                for (int i = 0; i < rows.Count && target < 0; i++)
                    if (rows[i].IsNextStageToFire) target = i;
            }

            var show = target >= 0;
            if (_fuelBarRect.gameObject.activeSelf != show)
                _fuelBarRect.gameObject.SetActive(show);
            if (!show)
                return;

            var groups = rows[target].IconGroups;
            var tileCount = groups == null ? 0 : groups.Count;
            var x = tileCount * (StageTileBuilder.TileSize + StageTileBuilder.TileSpacing) + 6f;
            var y = target * StageTileBuilder.RowHeight + (StageTileBuilder.RowHeight - 3f) / 2f;
            _fuelBarRect.anchoredPosition = new Vector2(x, y);

            // The bar describes the row it sits beside: that stage's feed-section fuel.
            var fraction = Mathf.Clamp01((float)rows[target].FuelFraction);
            StageTileBuilder.SetHorizontalFill(_fuelBarImage, fraction);
            if (_fuelBarLabel != null)
            {
                var dv = rows[target].DeltaVMetresPerSecond;
                _fuelBarLabel.text = dv >= 10000
                    ? $"{dv / 1000:0.0} km/s"
                    : $"{dv:0} m/s";
            }
        }

        private void UpdateIconRow(int index, Periapsis.Sim.Craft.StageStackRow row)
        {
            var builder = _stageTileBuilders[index];
            var groups = row.IconGroups ?? System.Array.Empty<Periapsis.Sim.Craft.StageIconGroup>();
            builder.SyncTileCount(groups.Count);
            for (int g = 0; g < groups.Count; g++)
                builder.UpdateTile(g, groups[g], row.IsNextStageToFire, (float)row.FuelFraction);
        }

        private void RebuildStageRows(int count)
        {
            foreach (Transform child in _stageEnginesPanel)
            {
                if (child != _fuelBarRect) // the fuel bar lives here too and survives rebuilds
                    Destroy(child.gameObject);
            }
            _stageTileBuilders.Clear();
            _stageEnginesPanel.sizeDelta = new Vector2(330f, count * StageTileBuilder.RowHeight);

            for (int i = 0; i < count; i++)
            {
                var rowGo = new GameObject("StageRow" + i);
                rowGo.transform.SetParent(_stageEnginesPanel, false);
                var rowRect = rowGo.AddComponent<RectTransform>();
                rowRect.anchorMin = Vector2.zero;
                rowRect.anchorMax = Vector2.zero;
                rowRect.pivot = Vector2.zero;
                rowRect.anchoredPosition = new Vector2(0f, i * StageTileBuilder.RowHeight);
                rowRect.sizeDelta = new Vector2(330f, StageTileBuilder.RowHeight - 3f);
                _stageTileBuilders.Add(new StageTileBuilder(rowRect));
            }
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
            rect.sizeDelta = new Vector2(150f, 33f);

            var img = go.AddComponent<Image>();
            img.color = Color.white; // the ColorBlock carries the face colour
            UiKit.Round(img);
            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            var colors = button.colors;
            colors.normalColor = UiTheme.ButtonIdle;
            colors.highlightedColor = UiTheme.ButtonHover;
            colors.pressedColor = UiTheme.ButtonPressed;
            button.colors = colors;
            button.onClick.AddListener(onClick);

            var text = CreateTextLabel(go.transform, "Label", label, UiTheme.FontSmall,
                new Vector2(0.5f, 0.5f), Vector2.zero, UiTheme.Text);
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
            // - Reference resolution: 1920x1080 (CanvasScaler.referenceResolution)
            // - Navball viewportRect: (x=0.30, width=0.40), so navball spans 30%-70% of screen
            // - Navball left edge: 0.30 × 1280 = 384px screen, 384-140=244px within mainPanel
            // - Main panel left: (1280-1000)/2 = 140px
            // - Stage stack: 80px wide at mainPanel left (0-80px)
            // - Stability panel: 80px to 200px within mainPanel (120px wide)
            // - Clearance to navball: 244-200 = 44px at reference resolution
            // Both edges are aspect-dependent through mainPanel positioning and screen size.

            const float PanelLeftPx = 120f;  // Starts after the 120px left panel
            const float PanelWidthPx = 180f;  // Width of the column
            const float ButtonHeightPx = 27f;
            const float ButtonSpacingPx = 3f;

            _stabilityHoldPanel = new GameObject("StabilityHoldPanel");
            _stabilityHoldPanel.transform.SetParent(parent, false);
            var panelRect = _stabilityHoldPanel.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 0f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 0f);
            panelRect.anchoredPosition = new Vector2(PanelLeftPx, 0f);
            panelRect.sizeDelta = new Vector2(PanelWidthPx, 225f);

            // Shared hover label, above the column: one line naming whichever button the pointer is
            // over. The buttons show only glyphs now, so this is where the words live.
            _holdModeHoverLabel = CreateTextLabel(_stabilityHoldPanel.transform, "HoverLabel", "", UiTheme.FontSmall,
                new Vector2(0f, 1f), new Vector2(0f, 24f), UiTheme.Accent);
            _holdModeHoverLabel.raycastTarget = false;

            // Kept OUT of the vertical layout: the panel's VerticalLayoutGroup manages every child,
            // so without this the label would be laid out as a column item and push the buttons down.
            var hoverLayout = _holdModeHoverLabel.gameObject.AddComponent<LayoutElement>();
            hoverLayout.ignoreLayout = true;

            var layout = _stabilityHoldPanel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(3, 3, 3, 3);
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
                Periapsis.Sim.Physics.StabilityHoldMode.AntiTarget, ButtonHeightPx, NavballSymbols.Symbol.AntiTarget);
            AddHoldModeButton(_stabilityHoldPanel.transform, "hold manoeuvre",
                Periapsis.Sim.Physics.StabilityHoldMode.Manoeuvre, ButtonHeightPx, NavballSymbols.Symbol.Manoeuvre);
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
            img.color = UiTheme.StabilityHoldIdle;

            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            button.onClick.AddListener(delegate { SetHoldMode(mode); });

            // Manoeuvre becomes clickable when a burn direction is available (plan 035).
            // Target / anti-target become clickable once a target vessel exists.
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
                iconRect.sizeDelta = new Vector2(height - 9f, height - 9f);

                var icon = iconGo.AddComponent<RawImage>();
                icon.texture = NavballSymbols.Get(symbol.Value);
                icon.raycastTarget = false;
                _holdModeButtonIcons[mode] = icon;
            }
            else
            {
                var text = CreateTextLabel(go.transform, "Text", label, UiTheme.FontSmall,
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
                bool hasManoeuvreNodes = snapshot.ManoeuvreNodeCount > 0;
                bool isManoeuvreReserved = mode == Periapsis.Sim.Physics.StabilityHoldMode.Manoeuvre
                                           && !hasManoeuvreNodes;
                bool isReserved = isManoeuvreReserved ||
                                  (isTargetMode && !hasTarget);
                bool shouldBeGreyed = !assistOn && !isActive;  // Dim when assist off, except active mode
                shouldBeGreyed = shouldBeGreyed || (isDirectional && !directionalAvailable);
                shouldBeGreyed = shouldBeGreyed || isReserved;

                Button modeButton;
                if (_holdModeButtons.TryGetValue(mode, out modeButton))
                    modeButton.interactable = !isReserved;

                // Set the tint based on button state
                if (shouldBeGreyed)
                {
                    img.color = UiTheme.TextDisabled;
                }
                else if (isActive)
                {
                    img.color = UiTheme.AccentOn;
                }
                else
                {
                    img.color = UiTheme.StabilityHoldIdle;
                }
            }
        }


        // ── Manoeuvre node panel (Block 4) ──────────────────────────────

        /// <summary>
        /// Build the burn execution bar (plan 035). A vertical bar to the left of the navball
        /// showing countdown, burn progress, and staging-required flag.
        /// Visible only when a node is selected.
        /// </summary>
        private void BuildBurnBar(Transform parent)
        {
            // Position: left of navball, bottom-aligned with the main instrument panel.
            // The main panel is 150px tall with its bottom 20px above the screen edge.
            // The navball viewport (y=0.02, h=0.56) has its visible ball centre around
            // 250px from screen bottom — the bar track (36→194px above panel bottom)
            // spans the lower two-thirds of the ball, which reads as "beside" it.
            const float BarWidthPx = 27f;
            const float BarHeightPx = 240f;
            const float BarLeftPx = 330f;  // 36px gap to navball left edge

            _burnBarPanel = new GameObject("BurnBar");
            _burnBarPanel.transform.SetParent(parent, false);
            var panelRect = _burnBarPanel.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 0f);
            panelRect.anchorMax = new Vector2(0f, 0f);
            panelRect.pivot = new Vector2(0f, 0f);
            panelRect.anchoredPosition = new Vector2(BarLeftPx, 0f);
            panelRect.sizeDelta = new Vector2(BarWidthPx + 120f, BarHeightPx + 60f);

            // Vertical bar background — right side of the panel, above the text area
            var bgGo = new GameObject("Bg");
            bgGo.transform.SetParent(_burnBarPanel.transform, false);
            var bgRect = bgGo.AddComponent<RectTransform>();
            bgRect.anchorMin = new Vector2(1f, 0f);
            bgRect.anchorMax = new Vector2(1f, 1f);
            bgRect.pivot = new Vector2(1f, 0f);
            bgRect.anchoredPosition = new Vector2(-3f, 7.5f);
            bgRect.sizeDelta = new Vector2(BarWidthPx, -10.5f);
            var bgImg = bgGo.AddComponent<Image>();
            bgImg.color = UiTheme.PanelBg;
            UiKit.Surface(bgImg);

            // Vertical fill bar — height controlled via anchorMax.y (0 = empty, 1 = full)
            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(bgGo.transform, false);
            var fillRect = fillGo.AddComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;   // bottom-left of bg
            fillRect.anchorMax = new Vector2(1f, 1f); // top-right of bg (full)
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            _burnBarFill = fillGo.AddComponent<Image>();
            _burnBarFill.color = UiTheme.Accent;

            // Amber band — later stages' contribution (plan 061 §D)
            var amberGo = new GameObject("AmberFill");
            amberGo.transform.SetParent(bgGo.transform, false);
            var amberRect = amberGo.AddComponent<RectTransform>();
            amberRect.anchorMin = Vector2.zero;
            amberRect.anchorMax = new Vector2(1f, 0f);
            amberRect.offsetMin = Vector2.zero;
            amberRect.offsetMax = Vector2.zero;
            _burnBarAmberFill = amberGo.AddComponent<Image>();
            _burnBarAmberFill.color = UiTheme.Warning;

            // Red band — short (node exceeds total craft Δv) (plan 061 §D)
            var redGo = new GameObject("RedFill");
            redGo.transform.SetParent(bgGo.transform, false);
            var redRect = redGo.AddComponent<RectTransform>();
            redRect.anchorMin = Vector2.zero;
            redRect.anchorMax = new Vector2(1f, 0f);
            redRect.offsetMin = Vector2.zero;
            redRect.offsetMax = Vector2.zero;
            _burnBarRedFill = redGo.AddComponent<Image>();
            _burnBarRedFill.color = UiTheme.Danger;

            // Label — bottom of the panel, left of the bar
            _burnBarLabel = CreateManoeuvreLabel(_burnBarPanel.transform, "Label", "", UiTheme.FontSmall,
                UiTheme.Accent);
            var labelRect = _burnBarLabel.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(0.75f, 1f);
            labelRect.offsetMin = new Vector2(4.5f, 0f);
            labelRect.offsetMax = new Vector2(0f, -3f);
            _burnBarLabel.alignment = TextAlignmentOptions.BottomLeft;

            // Staging-required label — above the main label at the bottom
            _burnBarStagingLabel = CreateManoeuvreLabel(_burnBarPanel.transform, "Staging", "",
                UiTheme.FontSmall, UiTheme.Warning);
            var stagingRect = _burnBarStagingLabel.GetComponent<RectTransform>();
            stagingRect.anchorMin = new Vector2(0f, 0f);
            stagingRect.anchorMax = new Vector2(0.75f, 1f);
            stagingRect.offsetMin = new Vector2(4.5f, 21f);
            stagingRect.offsetMax = new Vector2(0f, 0f);
            _burnBarStagingLabel.alignment = TextAlignmentOptions.BottomLeft;

            _burnBarPanel.SetActive(false);
        }

        private void UpdateBurnBar(FlightHudSnapshot snapshot)
        {
            if (_burnBarPanel == null)
                return;

            var hasNode = snapshot.ManoeuvreNodeRemainingDeltaV.HasValue;
            _burnBarPanel.SetActive(hasNode);
            if (!hasNode)
                return;

            var nodeDv = snapshot.ManoeuvreNodeRemainingDeltaV.Value;
            var activeDv = snapshot.BurnActiveStageDeltaV;
            var totalDv = snapshot.CraftTotalDeltaV;

            // The bar is scaled so 100% is the node's full Δv. During a burn the bands cover only
            // the Δv still to fly, so the bar shrinks as the burn progresses.
            var scaleDv = nodeDv;
            var fullDv = nodeDv;
            var burning = snapshot.BurnActive && snapshot.BurnRemainingDeltaV.HasValue
                && snapshot.BurnOriginalDeltaV.HasValue && snapshot.BurnOriginalDeltaV > 0;
            if (!burning)
                _burnSplitFrozen = false;
            if (snapshot.BurnActive && snapshot.BurnRemainingDeltaV.HasValue
                && snapshot.BurnOriginalDeltaV.HasValue && snapshot.BurnOriginalDeltaV > 0)
            {
                scaleDv = snapshot.BurnRemainingDeltaV.Value;
                fullDv = snapshot.BurnOriginalDeltaV.Value;
            }

            // Compute band fractions relative to the node Δv (plan 061 §D).
            // When totalDv is 0 (no analysis / no activated engines), show an empty bar —
            // don't fill it all red, which would disagree with the hidden SHORT label.
            float activeFrac, laterFrac, shortFrac;
            if (totalDv <= 0)
            {
                activeFrac = 0f;
                laterFrac = 0f;
                shortFrac = 0f;
            }
            else if (burning && fullDv > 0)
            {
                // The live split (remaining node Δv minus the active stage's Δv) drifts as the burn
                // eats fuel, because the remaining node Δv is integrated from thrust while the stage
                // Δv comes from the rocket equation, so the two never fall by exactly the same amount
                // and the amber band shrank along with the blue one. Take the split once, when the
                // burn starts, and again whenever it genuinely changes (a stage fires, so the active
                // Δv jumps up, or the node grows); in between the later-stage share stays fixed and
                // the active band alone absorbs the burn.
                if (!_burnSplitFrozen
                    || activeDv > _burnPrevActiveDv + 1.0
                    || scaleDv > _burnPrevRemainingDv + 0.5)
                {
                    var later = System.Math.Max(0, scaleDv - activeDv);
                    var shortDv = System.Math.Min(later, System.Math.Max(0, scaleDv - totalDv));
                    _burnLaterDv = later;
                    _burnShortDv = shortDv;
                    _burnSplitFrozen = true;
                }

                _burnPrevActiveDv = activeDv;
                _burnPrevRemainingDv = scaleDv;

                var blue = System.Math.Min(activeDv, System.Math.Max(0, scaleDv - _burnLaterDv));
                var amber = System.Math.Min(scaleDv - blue, _burnLaterDv - _burnShortDv);
                var red = System.Math.Max(0, scaleDv - blue - amber);
                activeFrac = (float)System.Math.Min(1, blue / fullDv);
                laterFrac = (float)System.Math.Max(0, amber / fullDv);
                shortFrac = (float)System.Math.Max(0, red / fullDv);
            }
            else
            {
                activeFrac = fullDv > 0 ? (float)System.Math.Min(1, System.Math.Min(scaleDv, activeDv) / fullDv) : 0f;
                laterFrac = fullDv > 0 ? (float)System.Math.Max(0,
                    (System.Math.Min(scaleDv, totalDv) - System.Math.Min(scaleDv, activeDv)) / fullDv) : 0f;
                shortFrac = fullDv > 0 ? (float)System.Math.Max(0, (scaleDv - totalDv) / fullDv) : 0f;
            }

            // Active band: bottom to activeFrac
            var fillRect = _burnBarFill.GetComponent<RectTransform>();
            fillRect.anchorMax = new Vector2(1f, activeFrac);

            // Amber band: activeFrac to (activeFrac + laterFrac)
            var amberRect = _burnBarAmberFill.GetComponent<RectTransform>();
            amberRect.anchorMin = new Vector2(0f, activeFrac);
            amberRect.anchorMax = new Vector2(1f, activeFrac + laterFrac);

            // Red band: (activeFrac + laterFrac) to (activeFrac + laterFrac + shortFrac)
            var redRect = _burnBarRedFill.GetComponent<RectTransform>();
            redRect.anchorMin = new Vector2(0f, activeFrac + laterFrac);
            redRect.anchorMax = new Vector2(1f, activeFrac + laterFrac + shortFrac);

            if (snapshot.BurnActive && snapshot.BurnRemainingDeltaV.HasValue
                && snapshot.BurnOriginalDeltaV.HasValue && snapshot.BurnOriginalDeltaV > 0)
            {
                _burnBarFill.color = UiTheme.Accent;
                // The estimate is recomputed from the node's remaining Δv, so while burning the
                // duration is the burn time still to go: the countdown keeps running instead of
                // disappearing when the burn starts.
                var dvText = $"{snapshot.BurnRemainingDeltaV.Value:F0} / {snapshot.BurnOriginalDeltaV.Value:F0} m/s";
                _burnBarLabel.text = snapshot.BurnDurationSeconds.HasValue
                    ? $"BURN {FormatDuration(snapshot.BurnDurationSeconds.Value)}\n{dvText}"
                    : dvText;
            }
            else if (snapshot.BurnDurationSeconds.HasValue && snapshot.BurnCountdownSeconds.HasValue)
            {
                var countdown = snapshot.BurnCountdownSeconds.Value;
                var duration = snapshot.BurnDurationSeconds.Value;
                // Same blue as during the burn: the bands show the plan (active stage, later
                // stages, shortfall) before the burn, so the active band must not be recoloured
                // gray/green here or the bar reads as uncoloured until the engine lights.
                _burnBarFill.color = UiTheme.Accent;

                if (countdown > 0)
                    _burnBarLabel.text = $"T-{FormatDuration(countdown)}\n({FormatDuration(duration)})";
                else
                    _burnBarLabel.text = $"BURN\n({FormatDuration(duration)})";
            }
            else
            {
                _burnBarLabel.text = $"{nodeDv:F0} m/s";
            }

            // Staging cue
            if (snapshot.BurnStagingRequired)
                _burnBarLabel.text = "<size=13.5><color=#FF9933>> STAGE</color></size>\n" + _burnBarLabel.text;

            // SHORT when the node exceeds total craft Δv (plan 061 §D). A line of the same
            // bottom-aligned label, like the staging cue above: the separate staging label sits at a
            // fixed offset and overprinted the countdown.
            _burnBarStagingLabel.text = "";
            if (totalDv > 0 && nodeDv > totalDv)
                _burnBarLabel.text = $"<size=13.5><color=#CC3333>SHORT {nodeDv - totalDv:0} m/s</color></size>\n"
                    + _burnBarLabel.text;
        }

        private static string FormatDuration(double seconds)
        {
            if (seconds < 0) seconds = 0;
            if (seconds < 60) return $"{seconds:F1}s";
            var m = (int)(seconds / 60);
            var s = seconds - m * 60;
            return $"{m}:{s:00.0}";
        }

        private static TextMeshProUGUI CreateManoeuvreLabel(Transform parent, string name, string content,
            float fontSize, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(0f, fontSize + 9f);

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
            rect.sizeDelta = new Vector2(60f, 24f);

            var img = go.AddComponent<Image>();
            img.color = UiTheme.ButtonIdle;

            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            button.onClick.AddListener(onClick);

            var text = CreateManoeuvreLabel(go.transform, "Label", label, UiTheme.FontSmall, UiTheme.Text);
            text.alignment = TextAlignmentOptions.Center;
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            text.raycastTarget = false;

            return button;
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
            panelRect.anchoredPosition = new Vector2(-15f, 510f);
            panelRect.sizeDelta = new Vector2(240f, 0f); // Height driven by content

            // Semi-transparent background
            var bg = _hohmannPanel.AddComponent<Image>();
            bg.color = UiTheme.PanelBgStrong;
            UiKit.Surface(bg);

            var layout = _hohmannPanel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(9, 9, 6, 6);
            layout.spacing = 3f;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Grow panel vertically to fit content
            var panelCsf = _hohmannPanel.AddComponent<ContentSizeFitter>();
            panelCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Title
            var title = CreateManoeuvreLabel(_hohmannPanel.transform, "Title", "transfer", UiTheme.FontSmall,
                UiTheme.Accent);
            title.alignment = TextAlignmentOptions.Center;

            // Dropdown button (shows selected target, toggles list)
            var dropdownBtn = new GameObject("DropdownBtn");
            dropdownBtn.transform.SetParent(_hohmannPanel.transform, false);
            var ddRect = dropdownBtn.AddComponent<RectTransform>();
            ddRect.sizeDelta = new Vector2(0f, 30f);
            var ddLe = dropdownBtn.AddComponent<UnityEngine.UI.LayoutElement>();
            ddLe.preferredHeight = 30f;
            ddLe.minHeight = 30f;
            var ddImg = dropdownBtn.AddComponent<Image>();
            ddImg.color = UiTheme.ButtonIdle;
            var ddButton = dropdownBtn.AddComponent<Button>();
            ddButton.targetGraphic = ddImg;
            ddButton.onClick.AddListener(ToggleHohmannTargetList);
            _hohmannDropdownText = CreateManoeuvreLabel(dropdownBtn.transform, "Label", "select target", UiTheme.FontSmall, UiTheme.Text);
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
            llg.spacing = 4.5f;
            llg.childForceExpandWidth = true;
            llg.childForceExpandHeight = false;
            var csf = listContainer.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _hohmannTargetListContainer = listContainer.transform;
            listContainer.SetActive(false); // Hidden by default

            // Empty list message (shown when no eligible targets)
            _hohmannEmptyText = CreateManoeuvreLabel(_hohmannPanel.transform, "EmptyText", "", UiTheme.FontSmall,
                UiTheme.TextDim);
            _hohmannEmptyText.alignment = TextAlignmentOptions.Center;

            // Plan transfer button
            var planBtn = new GameObject("PlanTransferBtn");
            planBtn.transform.SetParent(_hohmannPanel.transform, false);
            var planRect = planBtn.AddComponent<RectTransform>();
            planRect.sizeDelta = new Vector2(0f, 30f);
            var planLe = planBtn.AddComponent<UnityEngine.UI.LayoutElement>();
            planLe.preferredHeight = 30f;
            planLe.minHeight = 30f;
            var planImg = planBtn.AddComponent<Image>();
            planImg.color = UiTheme.ButtonIdle;
            var planButton = planBtn.AddComponent<Button>();
            planButton.targetGraphic = planImg;
            planButton.onClick.AddListener(OnPlanTransferClicked);
            var planText = CreateManoeuvreLabel(planBtn.transform, "Label", "plan transfer", UiTheme.FontSmall, UiTheme.Text);
            planText.alignment = TextAlignmentOptions.Center;
            var planTextRect = planText.GetComponent<RectTransform>();
            planTextRect.anchorMin = Vector2.zero;
            planTextRect.anchorMax = Vector2.one;
            planTextRect.offsetMin = Vector2.zero;
            planTextRect.offsetMax = Vector2.zero;
            planText.raycastTarget = false;

            // Result text (shows wait time, Δv after planning)
            _hohmannResultText = CreateManoeuvreLabel(_hohmannPanel.transform, "ResultText", "", UiTheme.FontSmall, UiTheme.Text);
            _hohmannResultText.alignment = TextAlignmentOptions.Left;

            // Status message (for brief feedback like failures)
            _hohmannStatusText = CreateManoeuvreLabel(_hohmannPanel.transform, "StatusText", "", UiTheme.FontSmall,
                UiTheme.HohmannResultDelta);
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
            rect.sizeDelta = new Vector2(0f, 90f);

            // Force layout to respect the height
            var le = go.AddComponent<UnityEngine.UI.LayoutElement>();
            le.preferredHeight = 30f;
            le.minHeight = 30f;

            var img = go.AddComponent<Image>();
            img.color = UiTheme.ButtonIdle;

            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            int capturedId = bodyId;
            button.onClick.AddListener(delegate { OnHohmannTargetSelected(capturedId); });

            var text = CreateManoeuvreLabel(go.transform, "Label", label, UiTheme.FontSmall, UiTheme.Text);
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
            rect.sizeDelta = new Vector2(525f, fontSize + 12f);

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
