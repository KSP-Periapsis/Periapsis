using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 071c §15 / 073b: docked uGUI panel (bottom-left) showing who is aboard the controlled
    /// craft, with an EVA button per occupant; while a person outside is controlled, their name and
    /// the keys for boarding, flags and taking control. Shared title-bar look, no pin or ×.
    /// <para>
    /// Rows are rebuilt only when what they show changes — rebuilding on a timer would destroy an
    /// EVA button between its press and its release and swallow the click.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class CrewPanel : MonoBehaviour
    {
        /// <summary>Panel width in canvas units (1920×1080 reference). [H] our choice.</summary>
        public const float PanelWidth = 420f;

        /// <summary>Width of the EVA button. [H] our choice.</summary>
        public const float EvaButtonWidth = 72f;

        /// <summary>Gap from the screen's bottom-left corner. [H] our choice.</summary>
        public const float ScreenMargin = 16f;

        private DemoFreePlayHost _host;
        private GameObject _canvasGo;
        private GameObject _panel;
        private TextMeshProUGUI _title;
        private RectTransform _content;
        private string _shownSignature;

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
        }

        void OnDestroy()
        {
            if (_canvasGo != null)
                Destroy(_canvasGo);
        }

        void Update()
        {
            var session = _host != null ? _host.Session : null;
            var show = session != null
                && WorldState.CurrentMode == WorldMode.Flight
                && !session.IsCrashed;
            var signature = show ? Signature(session) : null;
            if (signature == null)
            {
                if (_panel != null && _panel.activeSelf)
                    _panel.SetActive(false);
                _shownSignature = null;
                return;
            }

            if (_panel == null)
                Build();
            if (!_panel.activeSelf)
                _panel.SetActive(true);
            if (signature == _shownSignature)
                return;

            _shownSignature = signature;
            Rebuild(session);
        }

        /// <summary>What the panel shows, as text; null when there is nothing to show.</summary>
        private static string Signature(DemoFreePlaySession session)
        {
            var sb = new StringBuilder();
            if (session.PrimaryKind == Periapsis.Sim.World.VesselKind.Eva)
            {
                sb.Append("eva|").Append(EvaName(session)).Append('|').Append(session.EvaOnGround);
                return sb.ToString();
            }
            foreach (var names in session.PrimaryCrew.Values)
                foreach (var n in names)
                    sb.Append(n).Append('|');
            return sb.Length == 0 ? null : sb.ToString();
        }

        private static string EvaName(DemoFreePlaySession session)
        {
            var crew = session.World.Vessels[0].Crew;
            if (crew != null)
                foreach (var names in crew.Values)
                    if (names.Count > 0) return names[0];
            return "?";
        }

        private void Build()
        {
            _canvasGo = UiKit.Canvas("CrewPanelCanvas", UiLayers.HudPanels);
            _panel = UiKit.Panel(_canvasGo.transform, "CrewPanel", new Vector2(PanelWidth, 0f));
            var rect = (RectTransform)_panel.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(ScreenMargin, ScreenMargin);

            var layout = _panel.AddComponent<VerticalLayoutGroup>();
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            _panel.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            UiWindow.TitleBar(_panel.transform, "Crew", out _title);

            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(_panel.transform, false);
            _content = contentGo.AddComponent<RectTransform>();
            var cl = contentGo.AddComponent<VerticalLayoutGroup>();
            var pad = (int)UiTheme.Pad2;
            cl.padding = new RectOffset(pad, pad, (int)UiTheme.Pad, pad);
            cl.spacing = UiTheme.Pad;
            cl.childControlWidth = true;
            cl.childControlHeight = true;
            cl.childForceExpandWidth = true;
            cl.childForceExpandHeight = false;
        }

        private void Rebuild(DemoFreePlaySession session)
        {
            for (var i = _content.childCount - 1; i >= 0; i--)
                DestroyImmediate(_content.GetChild(i).gameObject);

            if (session.PrimaryKind == Periapsis.Sim.World.VesselKind.Eva)
            {
                _title.text = "Outside: " + EvaName(session);
                Hint(session.EvaOnGround ? "On the ground" : "Jetpack", UiTheme.Text);
                Hint(string.Format("{0} board   {1} plant flag   {2} take control of the focused vessel",
                    InputBindings.GetKeyDisplayName("crew.board"),
                    InputBindings.GetKeyDisplayName("crew.plant_flag"),
                    InputBindings.GetKeyDisplayName("crew.take_control")), UiTheme.TextDim);
                return;
            }

            _title.text = "Crew";
            Hint(InputBindings.GetKeyDisplayName("crew.go_outside") + ": first one outside", UiTheme.TextDim);
            foreach (var names in session.PrimaryCrew.Values)
                foreach (var crewName in names)
                    Row(session, crewName);
        }

        private void Hint(string text, Color color)
        {
            var label = UiKit.Label(_content, "Hint", text, UiTheme.FontSmall, color,
                TextAlignmentOptions.MidlineLeft);
            label.enableWordWrapping = true;
        }

        private void Row(DemoFreePlaySession session, string crewName)
        {
            var row = new GameObject("CrewRow_" + crewName);
            row.transform.SetParent(_content, false);
            row.AddComponent<RectTransform>();
            var h = row.AddComponent<HorizontalLayoutGroup>();
            h.spacing = UiTheme.Pad;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;

            var member = session.Roster.Find(crewName);
            var name = UiKit.Label(row.transform, "Name", crewName, UiTheme.FontBody, UiTheme.Text,
                TextAlignmentOptions.MidlineLeft);
            name.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            if (member != null)
                UiKit.Label(row.transform, "Role", member.Role.ToString(), UiTheme.FontSmall, UiTheme.TextDim,
                    TextAlignmentOptions.MidlineRight);

            var eva = UiKit.Button(row.transform, "EVA", "EVA");
            var le = eva.GetComponent<LayoutElement>();
            le.flexibleWidth = 0f;
            le.preferredWidth = EvaButtonWidth;
            le.minHeight = UiTheme.ButtonHeight * 0.75f;
            eva.onClick.AddListener(() =>
            {
                var failed = session.GoEva(crewName);
                if (failed != null)
                    FlightMessage.Show("Cannot go outside: " + failed);
            });
        }
    }
}
