// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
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

        // -- Content: the shared part window (PartWindowView) fed from the live session --

        /// <summary>Deploy/retract actions; they drive the window's single deploy toggle.</summary>
        private static readonly System.Collections.Generic.HashSet<string> DeployActionIds =
            new System.Collections.Generic.HashSet<string>
            {
                DemoFreePlaySession.ActionDeployPanel, DemoFreePlaySession.ActionRetractPanel,
                DemoFreePlaySession.ActionDeployLeg, DemoFreePlaySession.ActionRetractLeg,
                DemoFreePlaySession.ActionDeployAntenna, DemoFreePlaySession.ActionRetractAntenna,
                DemoFreePlaySession.ActionDeployRadiator, DemoFreePlaySession.ActionRetractRadiator,
                DemoFreePlaySession.ActionDeployDrill, DemoFreePlaySession.ActionRetractDrill,
                DemoFreePlaySession.ActionExtendLadder, DemoFreePlaySession.ActionRetractLadder,
                DemoFreePlaySession.ActionToggleGear,
            };

        private void PopulateContent(UiWindow win, PartInfoSnapshot info)
        {
            // Immediate, so the old and new rows never lay out together for a frame.
            win.ClearContent();
            var model = BuildModel(info);
            _structureKeys[win] = PartWindowView.StructureKey(model);
            PartWindowView.Build(win.Content, model);
        }

        // What a window was last built from. A refresh whose key matches only rewrites values in
        // place: rebuilding at the refresh rate made every button flicker (and could eat a click).
        private readonly System.Collections.Generic.Dictionary<UiWindow, string> _structureKeys =
            new System.Collections.Generic.Dictionary<UiWindow, string>();

        /// <summary>The flight view of a part: live values, actions on the session.</summary>
        private PartWindowModel BuildModel(PartInfoSnapshot info)
        {
            var m = new PartWindowModel();
            var session = _host != null ? _host.Session : null;
            var vi = info.VesselIndex;
            var pid = info.PartInstanceId;

            foreach (var tank in info.Tanks)
                m.Resources.Add(new PartWindowResource
                {
                    Name = tank.ResourceName, Amount = tank.Amount, MaxAmount = tank.MaxAmount,
                });

            if (info.TemperatureKelvin.HasValue)
                m.Info.Add(new System.Collections.Generic.KeyValuePair<string, string>("Temp", TempText(info)));
            if (info.Engine.HasValue)
                m.Info.Add(new System.Collections.Generic.KeyValuePair<string, string>("Engine", EngineText(info.Engine.Value)));
            if (info.ParachutePhase.HasValue)
                m.Info.Add(new System.Collections.Generic.KeyValuePair<string, string>("Parachute", "Parachute: " + info.ParachutePhase.Value));
            m.Crew.AddRange(info.CrewNames);

            if (session == null) return m;
            var exposure = session.GetSolarPanelExposure(vi, pid);
            if (exposure.HasValue)
                m.Info.Add(new System.Collections.Generic.KeyValuePair<string, string>("Sun", SunText(exposure.Value)));
            // Plan 245: the most a reaction wheel or drive motor can draw.
            var draw = session.GetElectricDrawMax(vi, pid);
            if (draw.HasValue)
                m.Info.Add(new System.Collections.Generic.KeyValuePair<string, string>("Power", string.Format(
                    System.Globalization.CultureInfo.InvariantCulture, "{0}: up to {1:0.00} EC/s", draw.Value.Kind, draw.Value.MaxEcPerSecond)));
            var converter = session.GetConverterStatus(vi, pid);
            if (converter.HasValue)
                m.Info.Add(new System.Collections.Generic.KeyValuePair<string, string>("Converter", ConverterText(converter.Value)));
            // Plan 208: one line per converter module of a part with several (the ore processors); a single module (a fuel cell) keeps
            // the plan 195 line above.
            var conversions = session.GetConversionStatuses(vi, pid);
            if (conversions != null && conversions.Count > 1)
                foreach (var conversion in conversions)
                    m.Info.Add(new System.Collections.Generic.KeyValuePair<string, string>(conversion.Name, ConversionText(conversion)));
            var drill = session.GetDrillStatus(vi, pid);
            if (drill.HasValue)
                m.Info.Add(new System.Collections.Generic.KeyValuePair<string, string>("Drill", DrillText(drill.Value)));
            var hibernation = session.GetHibernationStatus(vi, pid);
            if (hibernation.HasValue)
                m.Info.Add(new System.Collections.Generic.KeyValuePair<string, string>("Hibernation", HibernationText(hibernation.Value)));
            var deployable = info.IsDeployablePanel || info.IsLandingLeg || info.IsDeployableAntenna;
            PartAction? deployAction = null;
            foreach (var action in session.GetAvailableActions(vi, pid))
            {
                if (action.ActionId == DemoFreePlaySession.ActionThrustLimit)
                {
                    m.Thrust = new PartWindowThrust
                    {
                        Limit = session.GetThrustLimit(vi, pid),
                        Set = v =>
                        {
                            if (_host?.Session == null) return;
                            _host.Session.ExecuteAction(vi, pid, DemoFreePlaySession.ActionThrustLimit, v);
                        },
                    };
                    continue;
                }
                if (DeployActionIds.Contains(action.ActionId))
                {
                    deployAction = action;
                    deployable = true;
                    continue;
                }
                var actionId = action.ActionId;
                m.Actions.Add(new PartWindowAction
                {
                    Id = actionId, Label = action.Label, Enabled = action.Enabled, DisabledReason = action.DisabledReason,
                    Invoke = () => RunAction(vi, pid, actionId),
                });
            }

            if (deployable)
            {
                var state = DeployState(info);
                var extended = state.HasValue && (state.Value.Phase == Periapsis.Sim.Craft.DeployPhase.Extended
                    || state.Value.Phase == Periapsis.Sim.Craft.DeployPhase.Extending);
                var id = deployAction?.ActionId;
                m.Deploy = new PartWindowDeploy
                {
                    Extended = extended,
                    Label = DeployLabel(state, deployAction?.Label),
                    Enabled = deployAction.HasValue && deployAction.Value.Enabled,
                    DisabledReason = deployAction.HasValue ? deployAction.Value.DisabledReason : null,
                    Toggle = () => { if (id != null) RunAction(vi, pid, id); },
                };
            }
            return m;
        }

        private void RunAction(int vesselIndex, string partInstanceId, string actionId)
        {
            if (_host?.Session == null) return;
            var err = _host.Session.ExecuteAction(vesselIndex, partInstanceId, actionId);
            if (err != null)
                Debug.Log("[Periapsis] Part action " + actionId + ": " + err);
            _lastRefreshTime = 0; // show the result now
        }

        private static string SunText(Periapsis.Sim.Presentation.SolarPanelExposure e)
        {
            if (e.Retracted) return "Sun: 0% (retracted)";
            if (e.OccluderBodyId.HasValue)
                return "Sun: eclipsed by " + Tools.TransferTool.GetBodyRoleName(e.OccluderBodyId.Value);
            if (e.FacingAway) return "Sun: 0% (facing away)";
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, "Sun: {0:0}%, {1:0.00} EC/s",
                e.Fraction * 100.0, e.EcPerSecond); // plan 245: the panel's output
        }

        private static string ConverterText(Periapsis.Sim.Presentation.ConverterStatus c)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (!c.On) return "Converter: off";
            return string.Format(inv, "Converter: on, output {0:0}%, {1:0.00} EC/s", c.Fraction * 100.0, c.EcPerSecond);
        }

        private static string ConversionText(Periapsis.Sim.Presentation.ConversionStatus c)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (!c.On) return "off";
            var sb = new System.Text.StringBuilder("on, " + (c.Fraction * 100.0).ToString("0", inv) + "%");
            foreach (var input in c.Inputs)
                sb.Append(string.Format(inv, ", -{0:0.000} {1}/s", input.PerSecond, input.Resource));
            foreach (var output in c.Outputs)
                sb.Append(string.Format(inv, ", +{0:0.000} {1}/s", output.PerSecond, output.Resource));
            return sb.ToString();
        }

        private static string DrillText(Periapsis.Sim.Presentation.DrillStatus d)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var state = !d.On ? "off" : !d.Deployed ? "on, stowed" : !d.Landed ? "on, not landed" : "running";
            return string.Format(inv, "{0}, ore {1:0.0000}/s, {2:0.00} EC/s, abundance {3:0.0}%",
                state, d.OrePerSecond, d.EcPerSecond, d.Abundance * 100.0);
        }

        private static string HibernationText(Periapsis.Sim.Presentation.HibernationStatus h)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var state = h.Hibernating ? (h.Asleep ? "asleep" : "asleep (warp)") : "awake";
            return string.Format(inv, "Hibernation: {0}, {1:0.#####} EC/s{2}", state, h.EcPerSecond, h.OnWarp ? ", in warp: on" : "");
        }

        private static string TempText(PartInfoSnapshot info) =>
            string.Format("Temp: {0:F0} K / {1:F0} K", info.TemperatureKelvin.Value, info.TemperatureLimitKelvin ?? 0);

        private static string EngineText(PartEngineInfo eng) =>
            string.Format("Engine: {0:F0} / {1:F0} kN{2}{3}{4}",
                eng.CurrentThrustNewtons / 1000.0, eng.MaxThrustNewtons / 1000.0,
                eng.IsActive ? " [active]" : "", eng.IsFlamedOut ? " [flamed out]" : "",
                eng.ElectricChargePerSecondAtFullThrust > 0
                    ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        ", {0:0.00} EC/s", eng.ElectricChargePerSecondAtFullThrust)
                    : "");

        private Periapsis.Sim.Craft.DeployState? DeployState(PartInfoSnapshot info)
        {
            if (_host == null || _host.Session == null) return null;
            if (info.VesselIndex < 0 || info.VesselIndex >= _host.Session.World.Vessels.Count) return null;
            return _host.Session.DeployStateOf(_host.Session.World.Vessels[info.VesselIndex], info.PartInstanceId);
        }

        /// <summary>
        /// What a click will do (the sim's action label, e.g. "Retract panel"), with the movement in
        /// brackets while the part is moving. With no action left (a panel that cannot retract, once
        /// out) the state is shown instead.
        /// </summary>
        private static string DeployLabel(Periapsis.Sim.Craft.DeployState? state, string actionLabel)
        {
            string moving = null;
            if (state.HasValue)
            {
                var s = state.Value;
                if (s.Phase == Periapsis.Sim.Craft.DeployPhase.Extending
                    || s.Phase == Periapsis.Sim.Craft.DeployPhase.Retracting)
                    moving = s.Phase.ToString().ToLowerInvariant() + " " + Mathf.RoundToInt((float)(s.Progress * 100)) + "%";
            }
            if (!string.IsNullOrEmpty(actionLabel))
                return moving == null ? actionLabel : actionLabel + " (" + moving + ")";
            if (!state.HasValue) return "Unknown";
            return moving ?? state.Value.Phase.ToString();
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
                    var model = BuildModel(info.Value);
                    if (_structureKeys.TryGetValue(w, out var key) && key == PartWindowView.StructureKey(model))
                        PartWindowView.Update(w.Content, model);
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
