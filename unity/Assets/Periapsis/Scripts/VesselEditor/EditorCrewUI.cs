using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Sim.Crew;
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 071c §14: the crew manifest. Lists the draft's crewed parts and their seats; each seat cycles
    /// through the active game's available crew, "empty", and back to the default fill. Untouched, the
    /// launch uses the default fill; once a seat is chosen, the manifest (by part index in the draft,
    /// which is the craft file's part order) travels with the launch through <see cref="EditorLaunchHandoff"/>.
    /// It is not saved into the craft file.
    /// </summary>
    [RequireComponent(typeof(VesselEditorController))]
    public class EditorCrewUI : MonoBehaviour
    {
        private const string Auto = "(default)";
        private const string Empty = "(empty)";

        private VesselEditorController _controller;
        private CrewRoster _roster;
        private bool _open;
        private Vector2 _scroll;
        private readonly Dictionary<int, string[]> _choices = new Dictionary<int, string[]>();
        private readonly Dictionary<string, int> _capacityByPartName = new Dictionary<string, int>();

        void Start()
        {
            _controller = GetComponent<VesselEditorController>();
            _roster = LoadGameRoster();
            EditorLaunchHandoff.CrewManifestByPartIndex = null;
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

        void OnGUI()
        {
            if (_controller == null || _controller.Draft == null)
                return;
            if (GUI.Button(new Rect(Screen.width - 112, 12, 100, 28), _open ? "Crew ▲" : "Crew ▼"))
                _open = !_open;
            if (!_open)
                return;

            var entries = _controller.Draft.Entries;
            GUILayout.BeginArea(new Rect(Screen.width - 352, 44, 340, 360), GUI.skin.box);
            GUILayout.Label(EditorLaunchHandoff.CrewManifestByPartIndex == null ? "Crew: default fill" : "Crew: as chosen");
            _scroll = GUILayout.BeginScrollView(_scroll);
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
                GUILayout.Label(entries[i].PartName + "  (" + capacity + " seat" + (capacity == 1 ? "" : "s") + ")");
                for (var s = 0; s < capacity; s++)
                {
                    if (GUILayout.Button(seats[s]))
                    {
                        seats[s] = Next(seats[s], i, s);
                        Publish();
                    }
                }
            }
            if (!any)
                GUILayout.Label("No part of this craft has seats.");
            if (EditorLaunchHandoff.CrewManifestByPartIndex != null && GUILayout.Button("Back to the default fill"))
            {
                _choices.Clear();
                EditorLaunchHandoff.CrewManifestByPartIndex = null;
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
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
