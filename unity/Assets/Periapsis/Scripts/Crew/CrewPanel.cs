using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 071c §15: who is aboard the controlled craft, with an EVA button per occupant; while a
    /// person outside is controlled, their name and the keys for boarding, flags and taking control.
    /// Flight has no part right-click menu yet, so this small panel stands in for one.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class CrewPanel : MonoBehaviour
    {
        private DemoFreePlayHost _host;
        private GUIStyle _label;

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
        }

        void OnGUI()
        {
            var session = _host != null ? _host.Session : null;
            if (session == null || WorldState.CurrentMode != WorldMode.Flight || session.IsCrashed)
                return;
            if (_label == null)
                _label = new GUIStyle(GUI.skin.label) { fontSize = 13 };

            if (session.PrimaryKind == Periapsis.Sim.World.VesselKind.Eva)
            {
                string name = null;
                var crew = session.World.Vessels[0].Crew;
                if (crew != null)
                    foreach (var names in crew.Values)
                        if (names.Count > 0) { name = names[0]; break; }
                GUILayout.BeginArea(new Rect(12, Screen.height - 96, 420, 84), GUI.skin.box);
                GUILayout.Label("Outside: " + (name ?? "?") + (session.EvaOnGround ? " (on the ground)" : " (jetpack)"), _label);
                GUILayout.Label(string.Format("{0} board   {1} plant flag   {2} take control of the focused vessel",
                    InputBindings.GetKeyDisplayName("crew.board"),
                    InputBindings.GetKeyDisplayName("crew.plant_flag"),
                    InputBindings.GetKeyDisplayName("crew.take_control")), _label);
                GUILayout.EndArea();
                return;
            }

            var seats = session.PrimaryCrew;
            if (seats.Count == 0)
                return;
            var rows = 0;
            foreach (var names in seats.Values)
                rows += names.Count;
            var height = 32 + rows * 26;
            GUILayout.BeginArea(new Rect(12, Screen.height - height - 12, 300, height), GUI.skin.box);
            GUILayout.Label("Crew (" + InputBindings.GetKeyDisplayName("crew.go_outside") + ": first one outside)", _label);
            foreach (var names in seats.Values)
            {
                foreach (var name in names)
                {
                    GUILayout.BeginHorizontal();
                    var member = session.Roster.Find(name);
                    GUILayout.Label(name + (member != null ? "  " + member.Role : ""), _label, GUILayout.Width(220));
                    if (GUILayout.Button("EVA", GUILayout.Width(50)))
                    {
                        var failed = session.GoEva(name);
                        if (failed != null)
                            FlightMessage.Show("Cannot go outside: " + failed);
                    }
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndArea();
        }
    }
}
