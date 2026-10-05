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

            // Refresh window data at the configured rate.
            var now = Time.unscaledTimeAsDouble;
            if (now - _lastRefreshTime > 1.0 / DataRefreshHz)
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

        private static void PopulateContent(UiWindow win, PartInfoSnapshot info)
        {
            var content = win.Content;

            // Immediate, so the old and new rows never lay out together for a frame.
            win.ClearContent();

            if (info.Tanks.Count > 0)
            {
                UiKit.Label(content, "ResHeader", "Resources",
                    UiTheme.FontSmall, UiTheme.TextDim, TextAlignmentOptions.MidlineLeft);
                foreach (var tank in info.Tanks)
                {
                    var label = string.Format("{0}: {1:F1} / {2:F1}",
                        tank.ResourceName, tank.Amount, tank.MaxAmount);
                    UiKit.Label(content, "Tank_" + tank.ResourceName, label,
                        UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
                    UiKit.Bar(content, "Bar_" + tank.ResourceName,
                        (float)tank.FillFraction, "");
                }
            }

            if (info.TemperatureKelvin.HasValue)
            {
                var tempLabel = string.Format("Temp: {0:F0} K / {1:F0} K",
                    info.TemperatureKelvin.Value, info.TemperatureLimitKelvin ?? 0);
                UiKit.Label(content, "Temp", tempLabel,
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
                var eng = info.Engine.Value;
                var engLabel = string.Format("Engine: {0:F0} / {1:F0} kN{2}{3}",
                    eng.CurrentThrustNewtons / 1000.0, eng.MaxThrustNewtons / 1000.0,
                    eng.IsActive ? " [active]" : "", eng.IsFlamedOut ? " [flamed out]" : "");
                UiKit.Label(content, "Engine", engLabel,
                    UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
            }

            if (info.ParachutePhase.HasValue)
            {
                UiKit.Label(content, "Parachute",
                    "Parachute: " + info.ParachutePhase.Value,
                    UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
            }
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
                    PopulateContent(w, info.Value);
                }
            }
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



        private static PartPickMarker PickMarkerAt(Vector2 screenPos)
        {
            var cam = Camera.main;
            if (cam == null) return null;
            // autoSyncTransforms is off and part roots move in LateUpdate (floating origin);
            // sync so the ray tests this frame's poses, not the last physics step's.
            Physics.SyncTransforms();
            var ray = cam.ScreenPointToRay(screenPos);
            var layerMask = 1 << PartPickMarker.PickLayer;
            if (!Physics.Raycast(ray, out var hit, 10000f, layerMask, QueryTriggerInteraction.Collide))
                return null;
            return hit.collider.GetComponent<PartPickMarker>();
        }
    }
}
