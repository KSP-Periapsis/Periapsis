using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 072a: right-click part picking and read-only IMGUI info windows.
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

        /// <summary>Window width in pixels. [H] our choice.</summary>
        public const float WindowWidth = 260f;

        private DemoFreePlayHost _host;
        private GUIStyle _labelStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _barBg;
        private GUIStyle _barFill;
        private GUIStyle _pinOnStyle;
        private GUIStyle _pinOffStyle;

        private readonly List<PartWindow> _windows = new List<PartWindow>();
        private double _lastRefreshTime;
        private int _nextWindowId = 0x7200;

        // Right-click tracking.
        private bool _rightDown;
        private float _rightDownTime;
        private Vector2 _rightDownPos;
        private bool _leftDown;
        private float _leftDownTime;
        private Vector2 _leftDownPos;

        private class PartWindow
        {
            public int Id;
            public int VesselIndex;
            public string PartInstanceId;
            public PartInfoSnapshot? CachedInfo;
            public Rect Position;
            /// <summary>Window offset from the part's projected GUI point; followed until dragged.</summary>
            public Vector2 AnchorOffset;
            /// <summary>Dragged by the user: stops following the part.</summary>
            public bool Detached;
            /// <summary>Pinned by the user: survives clicks elsewhere. Unpinned windows close on any click outside them.</summary>
            public bool Pinned;
            public Transform Part;
            public bool Close;
        }

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
        }

        void Update()
        {
            if (_host == null || _host.Session == null) return;
            if (WorldState.CurrentMode != WorldMode.Flight) return;

            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null)
            {
                // Short, still presses are clicks; anything else stays a camera drag.
                if (TrackClick(mouse.leftButton.isPressed, mouse, ref _leftDown, ref _leftDownTime, ref _leftDownPos))
                    HandleClick(_leftDownPos, rightButton: false);
                if (TrackClick(mouse.rightButton.isPressed, mouse, ref _rightDown, ref _rightDownTime, ref _rightDownPos))
                    HandleClick(_rightDownPos, rightButton: true);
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
            var gui = new Vector2(screenPos.x, Screen.height - screenPos.y);
            foreach (var w in _windows)
                if (w.Position.Contains(gui))
                    return "inside window";

            // A right-click on a part with an open window is the toggle-close, so leave that one
            // for ToggleWindowAt; every other unpinned window closes.
            var hit = rightButton ? PickMarkerAt(screenPos) : null;
            var closed = _windows.RemoveAll(w => !w.Pinned
                && !(hit != null && w.VesselIndex == hit.VesselIndex && w.PartInstanceId == hit.PartInstanceId));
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

            for (var i = 0; i < _windows.Count; i++)
            {
                if (_windows[i].VesselIndex == marker.VesselIndex
                    && _windows[i].PartInstanceId == marker.PartInstanceId)
                {
                    // A pinned window only closes with its ×. (Escape is the pause menu's, not ours.)
                    if (_windows[i].Pinned)
                        return "pinned, kept open";
                    _windows.RemoveAt(i);
                    return "closed";
                }
            }

            if (_windows.Count >= MaxWindows) return "window cap reached";

            var info = session.GetPartInfo(marker.VesselIndex, marker.PartInstanceId);
            if (info == null) return "part not found in session";

            // IMGUI has its origin top-left; screen positions are bottom-left.
            var guiClick = new Vector2(screenPos.x, Screen.height - screenPos.y);
            var guiPart = PartGuiPoint(marker.transform) ?? guiClick;
            var rect = new Rect(guiClick.x + 10, guiClick.y + 10, WindowWidth, 60);
            // Step a new window down past any open one it would cover, so they never stack.
            for (var moved = true; moved;)
            {
                moved = false;
                foreach (var other in _windows)
                    if (other.Position.Overlaps(rect))
                    {
                        rect.y = other.Position.yMax + 4;
                        moved = true;
                    }
            }
            _windows.Add(new PartWindow
            {
                Id = _nextWindowId++,
                VesselIndex = marker.VesselIndex,
                PartInstanceId = marker.PartInstanceId,
                CachedInfo = info,
                Position = rect,
                AnchorOffset = rect.position - guiPart,
                Part = marker.transform,
            });
            return "opened";
        }

        void OnGUI()
        {
            if (_host == null || _host.Session == null) return;
            if (WorldState.CurrentMode != WorldMode.Flight) return;
            if (_windows.Count == 0) return;

            EnsureStyles();

            // Refresh data at the configured rate, on Layout so Layout and Repaint agree.
            var now = Time.unscaledTimeAsDouble;
            var shouldRefresh = Event.current.type == EventType.Layout
                && now - _lastRefreshTime > 1.0 / DataRefreshHz;
            if (shouldRefresh)
                _lastRefreshTime = now;

            for (var i = _windows.Count - 1; i >= 0; i--)
            {
                var w = _windows[i];
                if (shouldRefresh)
                    w.CachedInfo = _host.Session.GetPartInfo(w.VesselIndex, w.PartInstanceId);
                if (w.CachedInfo == null || w.Close)
                {
                    _windows.RemoveAt(i);
                    continue;
                }

                // Follow the part until the user drags the window. Markers are re-created on a
                // layout rebuild, so re-find a destroyed one.
                if (w.Part == null)
                    w.Part = FindMarker(w.VesselIndex, w.PartInstanceId);
                if (!w.Detached && w.Part != null && PartGuiPoint(w.Part) is Vector2 gp)
                    w.Position.position = gp + w.AnchorOffset;

                var before = w.Position.position;
                var current = w;
                w.Position = GUI.Window(w.Id, w.Position, id => DrawWindow(current), GUIContent.none);
                if ((w.Position.position - before).sqrMagnitude > 0.01f)
                    w.Detached = true;
            }
        }

        private void DrawWindow(PartWindow w)
        {
            var info = w.CachedInfo.Value;
            var width = w.Position.width;

            GUI.Label(new Rect(4, 2, width - 52, 20), info.DisplayName, _titleStyle);
            w.Pinned = GUI.Toggle(new Rect(width - 46, 2, 22, 20), w.Pinned,
                new GUIContent("●", w.Pinned ? "Pinned: stays open" : "Pin: keep open on clicks elsewhere"),
                w.Pinned ? _pinOnStyle : _pinOffStyle);
            if (GUI.Button(new Rect(width - 22, 2, 20, 20), "×"))
                w.Close = true;

            float y = 26;

            if (info.Tanks.Count > 0)
            {
                GUI.Label(new Rect(4, y, 200, 18), "Resources", _labelStyle);
                y += 18;
                foreach (var tank in info.Tanks)
                {
                    var label = string.Format("{0}: {1:F1} / {2:F1}", tank.ResourceName, tank.Amount, tank.MaxAmount);
                    GUI.Label(new Rect(8, y, width - 16, 16), label, _labelStyle);
                    y += 16;
                    DrawBar(8, y, width - 16, 8, (float)tank.FillFraction);
                    y += 12;
                }
            }

            if (info.TemperatureKelvin.HasValue)
            {
                var tempLabel = string.Format("Temp: {0:F0} K / {1:F0} K",
                    info.TemperatureKelvin.Value, info.TemperatureLimitKelvin ?? 0);
                GUI.Label(new Rect(4, y, width - 8, 16), tempLabel, _labelStyle);
                y += 18;
            }

            if (info.CrewNames.Count > 0)
            {
                GUI.Label(new Rect(4, y, 200, 16), "Crew:", _labelStyle);
                y += 16;
                foreach (var name in info.CrewNames)
                {
                    GUI.Label(new Rect(12, y, width - 16, 16), name, _labelStyle);
                    y += 16;
                }
            }

            if (info.Engine.HasValue)
            {
                var eng = info.Engine.Value;
                var engLabel = string.Format("Engine: {0:F0} / {1:F0} kN{2}{3}",
                    eng.CurrentThrustNewtons / 1000.0, eng.MaxThrustNewtons / 1000.0,
                    eng.IsActive ? " [active]" : "", eng.IsFlamedOut ? " [flamed out]" : "");
                GUI.Label(new Rect(4, y, width - 8, 16), engLabel, _labelStyle);
                y += 18;
            }

            if (info.ParachutePhase.HasValue)
            {
                GUI.Label(new Rect(4, y, width - 8, 16), "Parachute: " + info.ParachutePhase.Value, _labelStyle);
                y += 18;
            }

            w.Position.height = y + 4;
            GUI.DragWindow(new Rect(0, 0, width - 48, 24));
        }

        private void DrawBar(float x, float y, float width, float height, float fraction)
        {
            fraction = Mathf.Clamp01(fraction);
            GUI.Box(new Rect(x, y, width, height), "", _barBg);
            if (fraction > 0)
                GUI.Box(new Rect(x, y, width * fraction, height), "", _barFill);
        }

        private void EnsureStyles()
        {
            if (_labelStyle != null) return;
            _labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 12 };
            _titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold };
            _barBg = new GUIStyle(GUI.skin.box);
            _barFill = new GUIStyle(GUI.skin.box);
            _barFill.normal.background = MakeTex(new Color(0.3f, 0.7f, 0.3f));
            _pinOffStyle = new GUIStyle(GUI.skin.button) { fontSize = 11 };
            _pinOffStyle.normal.textColor = new Color(0.6f, 0.6f, 0.6f);
            _pinOnStyle = new GUIStyle(_pinOffStyle);
            _pinOnStyle.normal.textColor = _pinOnStyle.onNormal.textColor = new Color(1f, 0.8f, 0.2f);
        }

        private static Texture2D MakeTex(Color color)
        {
            var tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }

        private static Vector2? PartGuiPoint(Transform part)
        {
            var cam = Camera.main;
            if (cam == null || part == null) return null;
            var sp = cam.WorldToScreenPoint(part.position);
            if (sp.z <= 0) return null;
            return new Vector2(sp.x, Screen.height - sp.y);
        }

        private static Transform FindMarker(int vesselIndex, string partInstanceId)
        {
            foreach (var m in FindObjectsOfType<PartPickMarker>())
                if (m.VesselIndex == vesselIndex && m.PartInstanceId == partInstanceId)
                    return m.transform;
            return null;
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
            sb.Append("windows=").Append(_windows.Count).Append('\n');
            foreach (var w in _windows)
                sb.AppendFormat("  v{0} {1} '{2}' rect={3} detached={4} pinned={5}\n", w.VesselIndex, w.PartInstanceId,
                    w.CachedInfo?.DisplayName, w.Position, w.Detached, w.Pinned);
            return sb.ToString();
        }

        /// <summary>Harness seam: pin or unpin the window of a part. False when no such window.</summary>
        public bool SetPinned(int vesselIndex, string partInstanceId, bool pinned)
        {
            foreach (var w in _windows)
                if (w.VesselIndex == vesselIndex && w.PartInstanceId == partInstanceId)
                {
                    w.Pinned = pinned;
                    return true;
                }
            return false;
        }

        /// <summary>Harness seam: close all windows.</summary>
        public void CloseAll() => _windows.Clear();
    }
}
