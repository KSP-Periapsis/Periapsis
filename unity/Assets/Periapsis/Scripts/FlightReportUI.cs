// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 234: the flight-end report. Shown when the controlled craft is destroyed or loses its command parts: the
    /// cause, the flight's numbers, and the ways out. While it is open <see cref="SettingsUI.IsPaused"/> is true, so
    /// the host stops stepping the sim exactly as it does for the pause menu. Sits on <see cref="UiLayers.FlightReport"/>,
    /// above the floating windows and below the pause menu (Esc still opens the menu over it).
    /// </summary>
    public class FlightReportUI : MonoBehaviour
    {
        /// <summary>True while the report is on screen; the sim is paused for as long as it holds.</summary>
        public static bool IsOpen { get; private set; }

        /// <summary>The live instance in this scene, or null.</summary>
        public static FlightReportUI Instance { get; private set; }

        /// <summary>Report width in canvas units. [H] our choice.</summary>
        public const float ReportWidth = 420f;

        /// <summary>Button names, for the harness.</summary>
        public const string ButtonRevertLaunch = "revert-launch";
        public const string ButtonRevertBuilding = "revert-building";
        public const string ButtonSpaceCenter = "space-center";
        public const string ButtonContinue = "continue";

        private GameObject _panel;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _causeText;
        private RectTransform _rows;
        private Button _revertLaunch;
        private Button _revertBuilding;
        private Button _spaceCenter;
        private Button _continue;
        private readonly List<KeyValuePair<string, string>> _rowData = new List<KeyValuePair<string, string>>();

        /// <summary>The title of the open report ("Craft destroyed" / "Command lost"), or empty.</summary>
        public string Title { get; private set; } = "";

        /// <summary>The cause line shown under the title.</summary>
        public string Cause { get; private set; } = "";

        /// <summary>The label/value rows of the open report.</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Rows => _rowData;

        /// <summary>Get the report window on <paramref name="host"/>, adding it when absent.</summary>
        public static FlightReportUI EnsureOn(GameObject host)
        {
            var existing = host.GetComponent<FlightReportUI>();
            return existing != null ? existing : host.AddComponent<FlightReportUI>();
        }

        private void Awake()
        {
            Instance = this;
            Build();
            _panel.SetActive(false);
        }

        private void OnDestroy()
        {
            // A scene exit must never leave the next scene's sim frozen.
            if (Instance == this)
            {
                Instance = null;
                IsOpen = false;
            }
        }

        private void Build()
        {
            var canvasGo = UiKit.Canvas("FlightReportCanvas", UiLayers.FlightReport);

            _panel = UiKit.Dialog(canvasGo.transform, "FlightReportPanel", "Flight report", ReportWidth, out var content);
            _titleText = _panel.GetComponentInChildren<TextMeshProUGUI>();

            // Part-window style: tight column, flat rows.
            var column = content.GetComponent<VerticalLayoutGroup>();
            column.spacing = 2f;
            column.padding = new RectOffset((int)UiTheme.Pad, (int)UiTheme.Pad, (int)UiTheme.Pad, (int)UiTheme.Pad);

            _causeText = UiKit.Label(content, "CauseText", "", UiTheme.FontBody, UiTheme.Warning,
                TextAlignmentOptions.MidlineLeft);
            _causeText.textWrappingMode = TextWrappingModes.Normal;
            _causeText.margin = new Vector4(UiTheme.Pad2, UiTheme.Pad / 2f, UiTheme.Pad2, UiTheme.Pad / 2f);

            UiKit.Divider(content);
            _rows = UiKit.Column(content, "Rows", 0f, 0f);

            UiKit.Divider(content);
            _revertLaunch = UiKit.MenuItem(content, "RevertLaunchButton", "Revert to launch");
            _revertLaunch.onClick.AddListener(OnRevertLaunch);
            _revertBuilding = UiKit.MenuItem(content, "RevertBuildingButton", "Revert to VAB");
            _revertBuilding.onClick.AddListener(OnRevertBuilding);
            _spaceCenter = UiKit.MenuItem(content, "SpaceCenterButton", "Return to Space Center");
            _spaceCenter.onClick.AddListener(OnSpaceCenter);
            _continue = UiKit.MenuItem(content, "ContinueButton", "Continue");
            _continue.onClick.AddListener(Close);
        }

        /// <summary>Open the report for a flight end. The sim is paused until <see cref="Close"/>.</summary>
        public void Show(FlightEndedEvent ended)
        {
            Title = ended.Cause == FlightEndCause.CommandLost ? "Command lost" : "Craft destroyed";
            Cause = ended.Message;
            _titleText.text = Title;
            _causeText.text = ended.Message;
            FillRows(ended.Record);

            var host = FindFirstObjectByType<DemoFreePlayHost>();
            var site = host != null ? host.CurrentLaunchSite : WorldState.LastLaunchSite;
            SetLabel(_revertLaunch, site == LaunchSite.Runway ? "Revert to runway" : "Revert to pad");
            SetLabel(_revertBuilding, site == LaunchSite.Runway ? "Revert to SPH" : "Revert to VAB");

            _panel.SetActive(true);
            IsOpen = true;
        }

        /// <summary>Close the report and resume (the Continue button, and every way out).</summary>
        public void Close()
        {
            _panel.SetActive(false);
            IsOpen = false;
        }

        /// <summary>Close any open report. Safe with none.</summary>
        public static void CloseIfOpen()
        {
            if (Instance != null && IsOpen)
                Instance.Close();
        }

        /// <summary>Press a report button by name (<see cref="ButtonContinue"/> and the others). False when none matches or it is closed.</summary>
        public bool ClickButton(string name)
        {
            if (!IsOpen || string.IsNullOrEmpty(name))
                return false;
            Button button = null;
            switch (name.Trim().ToLowerInvariant())
            {
                case ButtonRevertLaunch: button = _revertLaunch; break;
                case ButtonRevertBuilding: button = _revertBuilding; break;
                case ButtonSpaceCenter: button = _spaceCenter; break;
                case ButtonContinue: button = _continue; break;
            }
            if (button == null)
                return false;
            button.onClick.Invoke();
            return true;
        }

        private void OnRevertLaunch()
        {
            Close();
            var host = FindFirstObjectByType<DemoFreePlayHost>();
            if (host != null)
                host.RevertToPad();
        }

        private void OnRevertBuilding()
        {
            Close();
            SettingsUI.RevertToAssemblyBuilding();
        }

        private void OnSpaceCenter()
        {
            Close();
            var host = FindFirstObjectByType<DemoFreePlayHost>();
            if (host != null)
                host.ReturnToHubKeepingFlight();
        }

        private static void SetLabel(Button button, string text)
        {
            var label = button.GetComponentInChildren<TMP_Text>();
            if (label != null)
                label.text = text;
        }

        private void FillRows(FlightRecordSnapshot r)
        {
            for (var i = _rows.childCount - 1; i >= 0; i--)
                Destroy(_rows.GetChild(i).gameObject);
            _rowData.Clear();

            AddRow("Flight time", FormatDuration(r.DurationSeconds));
            AddRow("Max speed", string.Format(CultureInfo.InvariantCulture, "{0:F1} m/s", r.MaxSurfaceSpeed));
            AddRow("Max Mach", string.Format(CultureInfo.InvariantCulture, "{0:F2}", r.MaxMach));
            AddRow("Max altitude", FormatDistance(r.MaxAltitudeMetres));
            AddRow("Max dynamic pressure", string.Format(CultureInfo.InvariantCulture, "{0:F1} kPa", r.MaxDynamicPressureKPa));
            AddRow("Max acceleration", string.Format(CultureInfo.InvariantCulture, "{0:F1} g", r.MaxFeltG));
            AddRow("Distance from launch", FormatDistance(r.GroundDistanceMetres));
            AddRow("Furthest from launch", FormatDistance(r.MaxGroundDistanceMetres));
            AddRow("Parts", string.Format(CultureInfo.InvariantCulture, "{0} of {1}", r.PartsNow, r.PartsAtLaunch));
        }

        private void AddRow(string label, string value)
        {
            _rowData.Add(new KeyValuePair<string, string>(label, value));

            var go = new GameObject("Row_" + label);
            go.transform.SetParent(_rows, false);
            go.AddComponent<RectTransform>();
            var h = go.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset((int)UiTheme.Pad2, (int)UiTheme.Pad2, 2, 2);
            h.spacing = UiTheme.Pad;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = true;
            h.childForceExpandHeight = false;
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = UiTheme.FontBody + 8f;
            le.preferredHeight = le.minHeight;
            UiKit.Label(go.transform, "Label", label, UiTheme.FontBody, UiTheme.TextDim, TextAlignmentOptions.MidlineLeft);
            UiKit.Label(go.transform, "Value", value, UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineRight);
        }

        /// <summary>Seconds as m:ss, or h:mm:ss from an hour.</summary>
        public static string FormatDuration(double seconds)
        {
            if (seconds < 0)
                seconds = 0;
            var total = (long)System.Math.Round(seconds);
            var h = total / 3600;
            var m = total % 3600 / 60;
            var s = total % 60;
            return h > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", h, m, s)
                : string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", m, s);
        }

        /// <summary>Metres under 10 km, kilometres above.</summary>
        public static string FormatDistance(double metres) => System.Math.Abs(metres) < 10_000.0
            ? string.Format(CultureInfo.InvariantCulture, "{0:F0} m", metres)
            : string.Format(CultureInfo.InvariantCulture, "{0:F1} km", metres / 1000.0);
    }
}
