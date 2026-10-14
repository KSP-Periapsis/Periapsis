// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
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
    /// </summary>
    [RequireComponent(typeof(VesselEditorController))]
    public class EditorCrewUI : MonoBehaviour
    {
        private const string Auto = "(default)";
        private const string Empty = "(empty)";
        private const string Kind = "editor-crew";

        private VesselEditorController _controller;
        private CrewRoster _roster;
        private readonly Dictionary<int, string[]> _choices = new Dictionary<int, string[]>();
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
            _roster = LoadGameRoster();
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

        /// <summary>The active game's roster from its persistent save, else the default roster.</summary>
        private static CrewRoster LoadGameRoster()
        {
            try
            {
                var slug = WorldState.ActiveGameSlug;
                if (!string.IsNullOrEmpty(slug))
                {
                    var text = GameSaveService.GetGameFolder().ReadSavePointSfs(slug, Periapsis.Sim.Save.GameFolder.PersistentName);
                    if (!string.IsNullOrEmpty(text))
                    {
                        var parsed = ConfigParser.Parse(text);
                        if (parsed.Success && parsed.File != null)
                        {
                            var node = parsed.File.Nodes.FirstOrDefault(n => n.Name == CrewRosterConfig.RosterNode)
                                       ?? parsed.File.Nodes.Where(n => n.Name == "GAME").SelectMany(n => n.Nodes)
                                           .FirstOrDefault(n => n.Name == CrewRosterConfig.RosterNode);
                            if (node != null)
                                return CrewRosterConfig.Read(node);
                        }
                    }
                }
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

        /// <summary>Crew that can be chosen: player crew not lost or missing (anyone a save still shows aboard is released at launch).</summary>
        private List<string> Eligible() => _roster.Members
            .Where(m => m.IsPlayerCrew && m.Status != CrewStatus.Lost && m.Status != CrewStatus.Missing)
            .Select(m => m.Name).ToList();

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

            var entries = _controller.Draft.Entries;
            var any = false;
            for (var i = 0; i < entries.Count; i++)
            {
                var capacity = CapacityOf(entries[i].PartName);
                if (capacity <= 0)
                    continue;
                any = true;

                if (!_choices.TryGetValue(i, out var seats) || seats.Length != capacity)
                {
                    seats = Enumerable.Repeat(Auto, capacity).ToArray();
                    _choices[i] = seats;
                }

                UiKit.Label(scrollContent, "PartHeader_" + i,
                    entries[i].PartName + "  (" + capacity + " seat" + (capacity == 1 ? "" : "s") + ")",
                    UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);

                for (var s = 0; s < capacity; s++)
                {
                    var partIdx = i;
                    var seatIdx = s;
                    var key = partIdx + "_" + seatIdx;
                    var btn = UiKit.Button(scrollContent, "Seat_" + key, seats[s]);
                    btn.onClick.AddListener(() => OnSeatClicked(partIdx, seatIdx));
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

        private void OnSeatClicked(int partIndex, int seatIndex)
        {
            var seats = _choices[partIndex];
            seats[seatIndex] = Next(seats[seatIndex], partIndex, seatIndex);
            Publish();

            var key = partIndex + "_" + seatIndex;
            if (_seatButtons.TryGetValue(key, out var btn))
            {
                var tmp = btn.GetComponentInChildren<TextMeshProUGUI>();
                if (tmp != null)
                    tmp.text = seats[seatIndex];
            }
            UpdateStatusLabel();
        }

        private void OnResetClicked()
        {
            _choices.Clear();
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

        /// <summary>The seat's next choice: default → each eligible person not seated elsewhere → empty → default.</summary>
        private string Next(string current, int part, int seat)
        {
            var taken = new HashSet<string>(_choices.SelectMany(kv => kv.Value.Where((n, k) => !(kv.Key == part && k == seat))));
            var cycle = new List<string> { Auto };
            cycle.AddRange(Eligible().Where(n => !taken.Contains(n)));
            cycle.Add(Empty);
            var at = cycle.IndexOf(current);
            return cycle[(at + 1) % cycle.Count];
        }

        /// <summary>Any seat chosen → a manifest of every crewed part (default and empty seats left out).</summary>
        private void Publish()
        {
            if (_choices.Values.All(seats => seats.All(n => n == Auto)))
            {
                EditorLaunchHandoff.CrewManifestByPartIndex = null;
                return;
            }
            var manifest = new Dictionary<int, IReadOnlyList<string>>();
            foreach (var kv in _choices)
                manifest[kv.Key] = kv.Value.Where(n => n != Auto && n != Empty).ToList();
            EditorLaunchHandoff.CrewManifestByPartIndex = manifest;
        }
    }
}
