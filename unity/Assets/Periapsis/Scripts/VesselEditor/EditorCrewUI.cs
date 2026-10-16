// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Periapsis.UnityIntegration.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 071c §14: the crew manifest. Lists the draft's crewed parts and their seats; each seat cycles
    /// through the active game's available crew, "empty", and back to the default fill. Untouched, the
    /// launch uses the default fill; once a seat is chosen, the manifest (by part index in the draft,
    /// which is the craft file's part order) travels with the launch through <see cref="EditorLaunchHandoff"/>.
    /// It is not saved into the craft file.
    /// Plan 073b: the manifest is shown in a pinnable UiWindow instead of an inline collapsible panel.
    /// Plan 275: which people can be chosen, what a press does and the manifest are the shared <see cref="EditorCrewAssignment"/>'s (the Godot head's crew
    /// window uses it too); this window draws the seats.
    /// </summary>
    [RequireComponent(typeof(VesselEditorController))]
    public class EditorCrewUI : MonoBehaviour
    {
        private const string Kind = "editor-crew";

        private VesselEditorController _controller;
        private EditorCrewAssignment _crew;
        private readonly Dictionary<string, int> _capacityByPartName = new Dictionary<string, int>();

        // The open crew window (null when closed). Tracked so the tool-strip button can toggle it
        // and so we can detect when the user closes it via the title-bar X.
        private UiWindow _window;

        // Cached button labels keyed by "partIndex_seat" so seat-cycle clicks can update in place.
        private readonly Dictionary<string, Button> _seatButtons = new Dictionary<string, Button>();

        private string _shownSignature;
        private Button _resetButton;
        private TextMeshProUGUI _statusLabel;

        /// <summary>Window width in canvas units (1920×1080 reference). [H] our choice.</summary>
        public const float WindowWidth = 420f;

        /// <summary>Height of the seat list before it scrolls. [H] our choice.</summary>
        public const float ListHeight = 420f;

        void Start()
        {
            _controller = GetComponent<VesselEditorController>();
            _crew = new EditorCrewAssignment(LoadGameRoster());
            EditorLaunchHandoff.CrewManifestByPartIndex = null;
        }

        void Update()
        {
            // Closed by its ×.
            if (_window != null && !_window.IsAlive)
                _window = null;

            // The draft changed under an open window (parts added or removed), or Reset asked for
            // a rebuild: rebuild the rows.
            if (_window != null && DraftSignature() != _shownSignature)
            {
                _window.ClearContent();
                BuildContent();
            }
        }

        /// <summary>The parts of the draft that have seats, as text, so a change can be noticed.</summary>
        private string DraftSignature()
        {
            var entries = _controller != null && _controller.Draft != null ? _controller.Draft.Entries : null;
            if (entries == null) return "";
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < entries.Count; i++)
                if (CapacityOf(entries[i].PartName) > 0)
                    sb.Append(i).Append(':').Append(entries[i].PartName).Append('|');
            return sb.ToString();
        }

        /// <summary>Open the crew window, or close it when open (the tool strip's Crew button).</summary>
        public void ToggleWindow()
        {
            if (IsWindowOpen)
            {
                UiWindows.Close(_window);
                _window = null;
            }
            else
            {
                OpenWindow();
            }
        }

        /// <summary>The active game's roster from its persistent save, else the default roster (the parsing is the shared rule's).</summary>
        private static CrewRoster LoadGameRoster()
        {
            try
            {
                var slug = WorldState.ActiveGameSlug;
                var text = string.IsNullOrEmpty(slug)
                    ? null
                    : GameSaveService.GetGameFolder().ReadSavePointSfs(slug, Periapsis.Sim.Save.GameFolder.PersistentName);
                return EditorCrewAssignment.RosterFromSave(text);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Periapsis.EditorCrewUI] Could not read the game's roster: " + e.Message);
            }
            return CrewRoster.Default();
        }

        private int CapacityOf(string partName)
        {
            if (_capacityByPartName.TryGetValue(partName, out var c))
                return c;
            var template = PartRegistry.Instance != null ? PartRegistry.Instance.LoadPart(partName) : null;
            var def = template?.GetPartDefinition();
            c = PartCrewCapacity.Read(def);
            _capacityByPartName[partName] = c;
            return c;
        }

        /// <summary>True when the crew window is open.</summary>
        public bool IsWindowOpen => _window != null && _window.IsAlive;

        private void OpenWindow()
        {
            // Top-right, under the tool strip (screen pixels, origin bottom-left).
            var scale = UiWindows.Scale;
            var pos = new Vector2(Screen.width - (WindowWidth + 12f) * scale, Screen.height - 250f * scale); // below the symmetry panel
            _window = UiWindows.Open("Crew", Kind, WindowWidth, pos, maxPerKind: 1, pinnable: true);
            if (_window == null)
                return;

            BuildContent();
        }

        /// <summary>Populate the window's content with the crew manifest.</summary>
        private void BuildContent()
        {
            _seatButtons.Clear();
            _shownSignature = DraftSignature();
            var content = _window.Content;

            _statusLabel = UiKit.Label(content, "Status", "", UiTheme.FontSmall, UiTheme.TextDim,
                TextAlignmentOptions.MidlineLeft);

            var (scrollRoot, scrollContent) = UiKit.ScrollList(content, "CrewScroll", spacing: UiTheme.Pad);
            var scrollLe = scrollRoot.AddComponent<LayoutElement>();
            scrollLe.preferredHeight = ListHeight;
            scrollLe.flexibleWidth = 1f;

            var any = false;
            foreach (var part in EditorCrewAssignment.SeatedParts(_controller.Draft, CapacityOf))
            {
                any = true;
                var seats = _crew.SeatsOf(part.PartIndex, part.Capacity);

                UiKit.Label(scrollContent, "PartHeader_" + part.PartIndex,
                    part.PartName + "  (" + part.Capacity + " seat" + (part.Capacity == 1 ? "" : "s") + ")",
                    UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);

                for (var s = 0; s < part.Capacity; s++)
                {
                    var partIdx = part.PartIndex;
                    var seatIdx = s;
                    var capacity = part.Capacity;
                    var key = partIdx + "_" + seatIdx;
                    var btn = UiKit.Button(scrollContent, "Seat_" + key, seats[s]);
                    btn.onClick.AddListener(() => OnSeatClicked(partIdx, seatIdx, capacity));
                    _seatButtons[key] = btn;
                }
            }

            if (!any)
                UiKit.Label(scrollContent, "Empty", "No part of this craft has seats.",
                    UiTheme.FontBody, UiTheme.TextDim, TextAlignmentOptions.MidlineLeft);

            // Always built, shown only once a seat has been chosen.
            _resetButton = UiKit.Button(content, "ResetBtn", "Back to the default fill");
            _resetButton.onClick.AddListener(OnResetClicked);
            UpdateStatusLabel();
        }

        private void OnSeatClicked(int partIndex, int seatIndex, int capacity)
        {
            var choice = _crew.Cycle(partIndex, seatIndex, capacity);
            Publish();

            var key = partIndex + "_" + seatIndex;
            if (_seatButtons.TryGetValue(key, out var btn))
            {
                var tmp = btn.GetComponentInChildren<TextMeshProUGUI>();
                if (tmp != null)
                    tmp.text = choice;
            }
            UpdateStatusLabel();
        }

        /// <summary>
        /// Harness seam (plan 275): puts a person (or "(empty)" or "(default)") in a seat by cycling it, as presses of the seat button would, and publishes the
        /// manifest. Returns the seat's choice after, or a message when it is not reachable.
        /// </summary>
        public string SeatCrew(int partIndex, int seatIndex, string choice)
        {
            var part = EditorCrewAssignment.SeatedParts(_controller.Draft, CapacityOf).FirstOrDefault(p => p.PartIndex == partIndex);
            if (part.Capacity <= 0 || seatIndex < 0 || seatIndex >= part.Capacity)
                return "no seat " + partIndex + "/" + seatIndex;
            var reached = _crew.Choose(partIndex, seatIndex, part.Capacity, choice);
            Publish();
            _shownSignature = null; // the open window, if any, redraws its buttons
            return (reached ? "" : "not reachable: ") + _crew.SeatsOf(partIndex, part.Capacity)[seatIndex];
        }

        /// <summary>Harness seam (plan 275): the manifest as text (<see cref="EditorCrewAssignment.Describe"/>), one line per crewed part by name.</summary>
        public string DescribeManifest() => EditorCrewAssignment.Describe(EditorLaunchHandoff.CrewManifestByPartIndex, _controller.Draft);

        private void OnResetClicked()
        {
            _crew.Reset();
            EditorLaunchHandoff.CrewManifestByPartIndex = null;
            // Deferred: this runs inside the reset button's own onClick, which a rebuild destroys.
            _shownSignature = null;
        }

        private void UpdateStatusLabel()
        {
            var chosen = EditorLaunchHandoff.CrewManifestByPartIndex != null;
            if (_statusLabel != null)
                _statusLabel.text = chosen ? "Crew: as chosen" : "Crew: default fill";
            if (_resetButton != null)
                _resetButton.gameObject.SetActive(chosen);
        }

        /// <summary>Any seat chosen: the manifest of every crewed part goes with the launch (default and empty seats left out); none: the default fill.</summary>
        private void Publish() => EditorLaunchHandoff.CrewManifestByPartIndex = _crew.Manifest();
    }
}
