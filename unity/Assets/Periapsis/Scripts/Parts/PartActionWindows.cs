using UnityEngine;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;
using TMPro;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 073b: right-click part picking and read-only uGUI info windows.
    /// Attached alongside <see cref="DemoFreePlayHost"/> in flight.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class PartActionWindows : MonoBehaviour
    {
        /// <summary>Max open windows at once. [H] our choice.</summary>
        public const int MaxWindows = 4;

        /// <summary>Data refresh rate in Hz. [H] our choice.</summary>
        public const float DataRefreshHz = 5f;

        /// <summary>Right-click time threshold (seconds) for click vs drag. [H] our choice, public.</summary>
        public const float ClickTimeThreshold = 0.3f;

        /// <summary>Right-click pixel threshold for click vs drag. [H] our choice, public.</summary>
        public const float ClickPixelThreshold = 5f;

        /// <summary>Window width in canvas units (1920×1080 reference). [H] our choice.</summary>
        public const float WindowWidth = 360f;

        /// <summary>Screen-pixel offset of a new window's corner from the click. [H] our choice.</summary>
        public const float OpenOffsetPixels = 12f;

        /// <summary>Window kind tag for part windows.</summary>
        public const string Kind = "part";

        private DemoFreePlayHost _host;
        private double _lastRefreshTime;

        // Right-click tracking.
        private bool _rightDown;
        private float _rightDownTime;
        private Vector2 _rightDownPos;
        private bool _leftDown;
        private float _leftDownTime;
        private Vector2 _leftDownPos;

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
        }

        void Update()
        {
            if (_host == null || _host.Session == null) return;
            if (WorldState.CurrentMode != WorldMode.Flight)
            {
                // Part windows belong to flight; the space centre shares the scene.
                CloseAll();
                return;
            }

            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null)
            {
                // A click that lands on any UI element must never reach the world — no picking
                // the part through a button, no closing windows via a HUD click.
                if (!UiInput.WorldClickAllowed())
                {
                    // Reset tracking state so a press that started over UI does not become
                    // a click when the pointer moves off the UI and releases.
                    _leftDown = false;
                    _rightDown = false;
                }
                else
                {
                    // Short, still presses are clicks; anything else stays a camera drag.
                    if (TrackClick(mouse.leftButton.isPressed, mouse, ref _leftDown, ref _leftDownTime, ref _leftDownPos))
                        HandleClick(_leftDownPos, rightButton: false);
                    if (TrackClick(mouse.rightButton.isPressed, mouse, ref _rightDown, ref _rightDownTime, ref _rightDownPos))
                        HandleClick(_rightDownPos, rightButton: true);
                }
            }

            // Refresh window data at the configured rate. Not while the left button is held:
            // a refresh rebuilds the rows, and a button rebuilt between press and release never
            // receives its click.
            var now = Time.unscaledTimeAsDouble;
            var holding = mouse != null && mouse.leftButton.isPressed;
            if (!holding && now - _lastRefreshTime > 1.0 / DataRefreshHz)
            {
                _lastRefreshTime = now;
                RefreshAllWindows();
            }
        }

        /// <summary>True on the release that ends a click (short and still) of one button.</summary>
        private static bool TrackClick(bool pressed, UnityEngine.InputSystem.Mouse mouse,
            ref bool down, ref float downTime, ref Vector2 downPos)
        {
            if (pressed && !down)
            {
                down = true;
                downTime = Time.unscaledTime;
                downPos = mouse.position.ReadValue();
                return false;
            }
            if (pressed || !down)
                return false;
            down = false;
            return Time.unscaledTime - downTime < ClickTimeThreshold
                && Vector2.Distance(mouse.position.ReadValue(), downPos) < ClickPixelThreshold;
        }

        /// <summary>
        /// A click (either button, screen coordinates). Inside a window it belongs to the window.
        /// Elsewhere it closes every unpinned window; a right-click then also toggles the part under
        /// the cursor. Returns what happened. Also a harness seam.
        /// </summary>
        public string HandleClick(Vector2 screenPos, bool rightButton)
        {
            if (UiWindows.ContainsScreenPoint(screenPos))
                return "inside window";
            // While the pause menu is up nothing in the world is clickable.
            if (SettingsUI.IsPaused)
                return "paused";

            // A right-click on a part with an open window is the toggle-close, so leave that one
            // for ToggleWindowAt; every other unpinned window closes.
            var hit = rightButton ? PickMarkerAt(screenPos) : null;

            var closed = 0;
            var windows = new System.Collections.Generic.List<UiWindow>(UiWindows.Instance.Windows);
            for (var i = windows.Count - 1; i >= 0; i--)
            {
                var w = windows[i];
                if (w.Pinned || w.Kind != Kind) continue;
                if (hit != null && MatchesWindow(w, hit.VesselIndex, hit.PartInstanceId))
                    continue;
                UiWindows.Close(w);
                closed++;
            }

            var result = "closed " + closed + " unpinned";
            if (rightButton)
                result += "; " + ToggleWindowAt(screenPos);
            return result;
        }

        /// <summary>
        /// Toggle the window for the part under a screen point (Input System coordinates, origin
        /// bottom-left). Returns "opened", "closed", or why nothing happened. Also a harness seam.
        /// </summary>
        public string ToggleWindowAt(Vector2 screenPos)
        {
            var session = _host != null ? _host.Session : null;
            if (session == null) return "no session";
            var marker = PickMarkerAt(screenPos);
            if (marker == null) return "no hit";

            var existing = UiWindows.Find(w => MatchesWindow(w, marker.VesselIndex, marker.PartInstanceId));
            if (existing != null)
            {
                // A pinned window only closes with its ×. (Escape is the pause menu's, not ours.)
                if (existing.Pinned)
                    return "pinned, kept open";
                UiWindows.Close(existing);
                return "closed";
            }

            var info = session.GetPartInfo(marker.VesselIndex, marker.PartInstanceId);
            if (info == null) return "part not found in session";

            // Top-left just right of and below the click (screen pixels, origin bottom-left).
            var openPos = new Vector2(screenPos.x + OpenOffsetPixels, screenPos.y - OpenOffsetPixels);

            var win = UiWindows.Open(info.Value.DisplayName, Kind, WindowWidth, openPos,
                MaxWindows, pinnable: true, anchor: marker.transform);
            if (win == null) return "window cap reached";

            win.UserData = marker.VesselIndex + ":" + marker.PartInstanceId;
            PopulateContent(win, info.Value);
            return "opened";
        }

        /// <summary>
        /// Harness seam (plan 072b): open the window for a part by id, as a click on it would, for a
        /// part the camera cannot see. Returns "opened", "already open", or why nothing happened.
        /// </summary>
        public string OpenWindowFor(int vesselIndex, string partInstanceId)
        {
            var session = _host != null ? _host.Session : null;
            if (session == null) return "no session";
            if (UiWindows.Find(w => MatchesWindow(w, vesselIndex, partInstanceId)) != null) return "already open";
            PartPickMarker marker = null;
            foreach (var m in FindObjectsByType<PartPickMarker>(FindObjectsSortMode.None))
            {
                if (m.VesselIndex == vesselIndex && m.PartInstanceId == partInstanceId) { marker = m; break; }
            }
            if (marker == null) return "no rendered part";
            var info = session.GetPartInfo(vesselIndex, partInstanceId);
            if (info == null) return "part not found in session";
            var win = UiWindows.Open(info.Value.DisplayName, Kind, WindowWidth,
                new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), MaxWindows, pinnable: true,
                anchor: marker.transform);
            if (win == null) return "window cap reached";
            win.UserData = vesselIndex + ":" + partInstanceId;
            PopulateContent(win, info.Value);
            return "opened";
        }

        /// <summary>Harness seam: pick a part at the given screen point. Returns (vessel, partId) or null.</summary>
        public (int VesselIndex, string PartInstanceId)? PickAtScreenPoint(Vector2 screenPos)
        {
            var marker = PickMarkerAt(screenPos);
            if (marker == null) return null;
            return (marker.VesselIndex, marker.PartInstanceId);
        }

        /// <summary>Harness seam: describe open windows (part id, GUI rect, pinned).</summary>
        public string DescribeWindows()
        {
            var sb = new System.Text.StringBuilder();
            var windows = UiWindows.Instance.Windows;
            sb.Append("windows=").Append(windows.Count).Append('\n');
            foreach (var w in windows)
            {
                var vesselIndex = "?";
                var partId = "?";
                if (w.UserData is string ud)
                {
                    var colonIdx = ud.IndexOf(':');
                    if (colonIdx >= 0)
                    {
                        vesselIndex = ud.Substring(0, colonIdx);
                        partId = ud.Substring(colonIdx + 1);
                    }
                }
                if (w.Kind != Kind) continue;
                var rect = w.ScreenRect;
                sb.AppendFormat("  v{0} {1} '{2}' rect={3} detached={4} pinned={5}\n",
                    vesselIndex, partId, w.Title, rect, w.Detached, w.Pinned);
            }
            return sb.ToString();
        }

        /// <summary>Harness seam: pin or unpin the window of a part. False when no such window.</summary>
        public bool SetPinned(int vesselIndex, string partInstanceId, bool pinned)
        {
            var key = vesselIndex + ":" + partInstanceId;
            var win = UiWindows.Find(w => w.UserData is string ud && ud == key);
            if (win == null) return false;
            win.SetPinned(pinned);
            return true;
        }

        /// <summary>Harness seam: close all windows.</summary>
        public void CloseAll()
        {
            if (!UiWindows.Exists) return;
            foreach (var w in new System.Collections.Generic.List<UiWindow>(UiWindows.Instance.Windows))
                if (w.Kind == Kind) UiWindows.Close(w);
        }

        // -- Content population --

        private void PopulateContent(UiWindow win, PartInfoSnapshot info)
        {
            var content = win.Content;

            // Immediate, so the old and new rows never lay out together for a frame.
            win.ClearContent();
            _structureKeys[win] = StructureKey(info);

            if (info.Tanks.Count > 0)
            {
                UiKit.Label(content, "ResHeader", "Resources",
                    UiTheme.FontSmall, UiTheme.TextDim, TextAlignmentOptions.MidlineLeft);
                foreach (var tank in info.Tanks)
                {
                    UiKit.Label(content, "Tank_" + tank.ResourceName, TankText(tank),
                        UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
                    UiKit.Bar(content, "Bar_" + tank.ResourceName,
                        (float)tank.FillFraction, "");
                }
            }

            if (info.TemperatureKelvin.HasValue)
            {
                UiKit.Label(content, "Temp", TempText(info),
                    UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
            }

            if (info.CrewNames.Count > 0)
            {
                UiKit.Label(content, "CrewHeader", "Crew",
                    UiTheme.FontSmall, UiTheme.TextDim, TextAlignmentOptions.MidlineLeft);
                foreach (var name in info.CrewNames)
                {
                    UiKit.Label(content, "Crew_" + name, name,
                        UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
                }
            }

            if (info.Engine.HasValue)
            {
                UiKit.Label(content, "Engine", EngineText(info.Engine.Value),
                    UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
            }

            if (info.ParachutePhase.HasValue)
            {
                UiKit.Label(content, "Parachute",
                    "Parachute: " + info.ParachutePhase.Value,
                    UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
            }

            // Deploy state (072c)
            if (info.IsDeployablePanel || info.IsLandingLeg || info.IsDeployableAntenna)
            {
                var phaseText = GetDeployPhaseText(info);
                UiKit.Label(content, "DeployState", phaseText,
                    UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
            }

            // Action buttons (072b)
            PopulateActions(win, info);
        }

        // -- In-place refresh --

        // What a window was last built from. A refresh whose key matches only rewrites text and
        // bar fills: rebuilding at the refresh rate made every button flicker (and could eat a click).
        private readonly System.Collections.Generic.Dictionary<UiWindow, string> _structureKeys =
            new System.Collections.Generic.Dictionary<UiWindow, string>();

        private string StructureKey(PartInfoSnapshot info)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var t in info.Tanks) sb.Append("T:").Append(t.ResourceName).Append('|');
            sb.Append(info.TemperatureKelvin.HasValue ? "temp|" : "");
            foreach (var c in info.CrewNames) sb.Append("C:").Append(c).Append('|');
            sb.Append(info.Engine.HasValue ? "eng|" : "");
            sb.Append(info.ParachutePhase.HasValue ? "chute|" : "");
            sb.Append(info.IsDeployablePanel || info.IsLandingLeg || info.IsDeployableAntenna ? "dep|" : "");
            if (_host != null && _host.Session != null)
            {
                foreach (var a in _host.Session.GetAvailableActions(info.VesselIndex, info.PartInstanceId))
                {
                    sb.Append("A:").Append(a.ActionId);
                    // The thrust row's label is not shown (it is a bar and buttons).
                    if (a.ActionId != DemoFreePlaySession.ActionThrustLimit)
                        sb.Append(':').Append(a.Label).Append(':').Append(a.Enabled).Append(':').Append(a.DisabledReason);
                    sb.Append('|');
                }
            }
            return sb.ToString();
        }

        private void UpdateInPlace(UiWindow win, PartInfoSnapshot info)
        {
            var content = win.Content;
            foreach (var tank in info.Tanks)
            {
                SetText(content, "Tank_" + tank.ResourceName, TankText(tank));
                SetBar(content, "Bar_" + tank.ResourceName, (float)tank.FillFraction, null);
            }
            if (info.TemperatureKelvin.HasValue) SetText(content, "Temp", TempText(info));
            if (info.Engine.HasValue) SetText(content, "Engine", EngineText(info.Engine.Value));
            if (info.ParachutePhase.HasValue) SetText(content, "Parachute", "Parachute: " + info.ParachutePhase.Value);
            if (info.IsDeployablePanel || info.IsLandingLeg || info.IsDeployableAntenna)
                SetText(content, "DeployState", GetDeployPhaseText(info));
            if (info.Engine.HasValue && _host != null && _host.Session != null)
            {
                var limit = _host.Session.GetThrustLimit(info.VesselIndex, info.PartInstanceId);
                SetBar(content, "ThrustBar", (float)limit, Mathf.RoundToInt((float)(limit * 100)) + "%");
            }
        }

        private static void SetText(Transform content, string name, string text)
        {
            var row = content.Find(name);
            var tmp = row != null ? row.GetComponent<TextMeshProUGUI>() : null;
            if (tmp != null && tmp.text != text) tmp.text = text;
        }

        private static void SetBar(Transform content, string name, float fraction, string label)
        {
            var row = content.Find(name);
            if (row == null) return;
            var fill = row.Find("Fill") as RectTransform;
            if (fill != null) fill.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);
            if (label != null)
            {
                var lab = row.Find("Label");
                var tmp = lab != null ? lab.GetComponent<TextMeshProUGUI>() : null;
                if (tmp != null && tmp.text != label) tmp.text = label;
            }
        }

        private static string TankText(PartTankInfo tank) =>
            string.Format("{0}: {1:F1} / {2:F1}", tank.ResourceName, tank.Amount, tank.MaxAmount);

        private static string TempText(PartInfoSnapshot info) =>
            string.Format("Temp: {0:F0} K / {1:F0} K", info.TemperatureKelvin.Value, info.TemperatureLimitKelvin ?? 0);

        private static string EngineText(PartEngineInfo eng) =>
            string.Format("Engine: {0:F0} / {1:F0} kN{2}{3}",
                eng.CurrentThrustNewtons / 1000.0, eng.MaxThrustNewtons / 1000.0,
                eng.IsActive ? " [active]" : "", eng.IsFlamedOut ? " [flamed out]" : "");

        private string GetDeployPhaseText(PartInfoSnapshot info)
        {
            if (_host == null || _host.Session == null) return "Deploy: unknown";
            if (info.VesselIndex < 0 || info.VesselIndex >= _host.Session.World.Vessels.Count)
                return "Deploy: unknown";
            var state = _host.Session.DeployStateOf(_host.Session.World.Vessels[info.VesselIndex], info.PartInstanceId);
            if (state.Phase == Periapsis.Sim.Craft.DeployPhase.Extending
                || state.Phase == Periapsis.Sim.Craft.DeployPhase.Retracting)
                return "Deploy: " + state.Phase + " " + Mathf.RoundToInt((float)(state.Progress * 100)) + "%";
            return "Deploy: " + state.Phase;
        }

        private void PopulateActions(UiWindow win, PartInfoSnapshot info)
        {
            if (_host == null || _host.Session == null) return;

            var actions = _host.Session.GetAvailableActions(info.VesselIndex, info.PartInstanceId);
            if (actions.Count == 0) return;

            var content = win.Content;
            UiKit.Divider(content, "ActionDivider");
            UiKit.Label(content, "ActionsHeader", "Actions",
                UiTheme.FontSmall, UiTheme.TextDim, TextAlignmentOptions.MidlineLeft);

            foreach (var action in actions)
            {
                // ThrustLimit gets a slider, not a button
                if (action.ActionId == Periapsis.Sim.Presentation.DemoFreePlaySession.ActionThrustLimit)
                {
                    PopulateThrustSlider(content, info);
                    continue;
                }

                var btnLabel = action.Enabled ? action.Label : action.Label + " (" + action.DisabledReason + ")";
                var btn = UiKit.Button(content, "Act_" + action.ActionId, btnLabel);
                btn.interactable = action.Enabled;
                if (action.Enabled)
                {
                    var actionId = action.ActionId;
                    btn.onClick.AddListener(() =>
                    {
                        if (_host?.Session == null) return;
                        var err = _host.Session.ExecuteAction(info.VesselIndex, info.PartInstanceId, actionId);
                        if (err != null)
                            Debug.Log("[Periapsis] Part action " + actionId + ": " + err);
                        _lastRefreshTime = 0; // show the result now
                    });
                }
            }
        }

        /// <summary>Thrust limit step for the window's − / + buttons. [H] our choice.</summary>
        public const double ThrustLimitStep = 0.05;

        private void PopulateThrustSlider(Transform content, PartInfoSnapshot info)
        {
            if (_host?.Session == null) return;
            var currentLimit = _host.Session.GetThrustLimit(info.VesselIndex, info.PartInstanceId);

            UiKit.Label(content, "ThrustLimitLabel", "Thrust limit",
                UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
            UiKit.Bar(content, "ThrustBar", (float)currentLimit,
                Mathf.RoundToInt((float)(currentLimit * 100)) + "%", UiTheme.Accent);

            var row = UiKit.ButtonRow(content, "ThrustButtons");
            AddThrustButton(row, info, "ThrustDown", "-5%", () => _host.Session.GetThrustLimit(info.VesselIndex, info.PartInstanceId) - ThrustLimitStep);
            AddThrustButton(row, info, "ThrustUp", "+5%", () => _host.Session.GetThrustLimit(info.VesselIndex, info.PartInstanceId) + ThrustLimitStep);
            AddThrustButton(row, info, "ThrustHalf", "50%", () => 0.5);
            AddThrustButton(row, info, "ThrustFull", "100%", () => 1.0);
        }

        private void AddThrustButton(Transform row, PartInfoSnapshot info, string name, string label,
            System.Func<double> next)
        {
            var btn = UiKit.Button(row, name, label);
            btn.onClick.AddListener(() =>
            {
                if (_host?.Session == null) return;
                // Round to whole percent so repeated steps do not drift.
                var v = System.Math.Round(System.Math.Max(0.0, System.Math.Min(1.0, next())), 2);
                _host.Session.ExecuteAction(info.VesselIndex, info.PartInstanceId,
                    DemoFreePlaySession.ActionThrustLimit, v);
                _lastRefreshTime = 0; // show the result now
            });
        }

        // -- Data refresh --

        private void RefreshAllWindows()
        {
            if (_host == null || _host.Session == null) return;

            if (!UiWindows.Exists) return;
            var windows = new System.Collections.Generic.List<UiWindow>(UiWindows.Instance.Windows);
            for (var i = windows.Count - 1; i >= 0; i--)
            {
                var w = windows[i];
                if (w.CloseRequested || w.Kind != Kind) continue;

                if (w.UserData is string ud)
                {
                    var colonIdx = ud.IndexOf(':');
                    if (colonIdx < 0) continue;
                    if (!int.TryParse(ud.Substring(0, colonIdx), out var vi)) continue;
                    var partId = ud.Substring(colonIdx + 1);

                    var info = _host.Session.GetPartInfo(vi, partId);
                    if (info == null)
                    {
                        UiWindows.Close(w);
                        continue;
                    }
                    if (_structureKeys.TryGetValue(w, out var key) && key == StructureKey(info.Value))
                        UpdateInPlace(w, info.Value);
                    else
                        PopulateContent(w, info.Value);
                }
            }

            // Forget windows that have closed.
            var stale = new System.Collections.Generic.List<UiWindow>();
            foreach (var k in _structureKeys.Keys)
                if (k.CloseRequested || !windows.Contains(k)) stale.Add(k);
            foreach (var k in stale) _structureKeys.Remove(k);
        }

        // -- Helpers --

        private static bool MatchesWindow(UiWindow w, int vesselIndex, string partInstanceId)
        {
            if (w.UserData is string ud)
            {
                var key = vesselIndex + ":" + partInstanceId;
                return ud == key;
            }
            return false;
        }



        private static float Volume(Collider c)
        {
            var size = c.bounds.size;
            return size.x * size.y * size.z;
        }

        private static PartPickMarker PickMarkerAt(Vector2 screenPos)
        {
            var cam = Camera.main;
            if (cam == null) return null;
            // autoSyncTransforms is off and part roots move in LateUpdate (floating origin);
            // sync so the ray tests this frame's poses, not the last physics step's.
            Physics.SyncTransforms();
            var ray = cam.ScreenPointToRay(screenPos);
            var layerMask = 1 << PartPickMarker.PickLayer;
            var hits = Physics.RaycastAll(ray, 10000f, layerMask, QueryTriggerInteraction.Collide);
            if (hits.Length == 0)
                return null;
            // Pick boxes come from render bounds, so a small part mounted on a large one (a leg
            // on a pod) can sit inside the large part's box, and the nearest hit is always the
            // large part. Among the hits that enter inside the nearest box, take the smallest.
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            var first = hits[0];
            var best = first;
            var bestVolume = Volume(first.collider);
            for (var i = 1; i < hits.Length; i++)
            {
                if (!first.collider.bounds.Contains(hits[i].point)) continue;
                var v = Volume(hits[i].collider);
                if (v < bestVolume) { best = hits[i]; bestVolume = v; }
            }
            return best.collider.GetComponent<PartPickMarker>();
        }
    }
}
