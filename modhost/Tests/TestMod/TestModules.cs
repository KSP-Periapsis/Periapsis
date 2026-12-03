// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Periapsis.ModHost.TestMod
{
    /// <summary>Records what the runtime called, in order.</summary>
    public static class Trace
    {
        public static readonly List<string> Calls = new List<string>();
    }

    /// <summary>A part module exercising fields, events, actions, the lifecycle, a coroutine and custom save data.</summary>
    public class TestModule : PartModule
    {
        [KSPField] public string label = "none";
        [KSPField] public bool flag;
        [KSPField] public int count = 1;
        [KSPField] public float rate = 0.5f;
        [KSPField] public double big;
        [KSPField(isPersistant = true)] public int runs;
        [KSPField(isPersistant = true, guiActive = true, guiName = "State")] public string state = "idle";

        public int updates;
        public int fixedUpdates;
        public string note = "";

        public override void OnAwake() => Trace.Calls.Add("OnAwake");

        public override void OnLoad(ConfigNode node)
        {
            Trace.Calls.Add("OnLoad");
            if (node.GetNode("NOTE") is ConfigNode n)
                note = n.GetValue("text");
        }

        public override void OnSave(ConfigNode node) => node.AddNode("NOTE").AddValue("text", note);

        public override void OnStart(StartState s) => Trace.Calls.Add("OnStart:" + s);

        private void Start() => Trace.Calls.Add("Start");

        private void Update() => updates++;

        private void FixedUpdate() => fixedUpdates++;

        private void OnDestroy() => Trace.Calls.Add("OnDestroy");

        [KSPEvent(guiActive = true, guiName = "Run")]
        public void RunEvent()
        {
            runs++;
            state = "waiting";
            StartCoroutine("Finish", 0.1f);
        }

        private IEnumerator Finish(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            state = "done";
        }

        [KSPEvent(guiActive = false, active = false)]
        public void HiddenEvent()
        {
        }

        [KSPAction("Run it")]
        public void RunAction(KSPActionParam p) => RunEvent();
    }

    /// <summary>A subclass that hides the base event method with <c>new</c> and no attribute (the DMagic pattern).</summary>
    public class HidingModule : TestModule
    {
        public new void RunEvent() => state = "hidden-run";
    }

    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class TestAddon : MonoBehaviour
    {
        private void Start() => Trace.Calls.Add("AddonStart");
    }

    /// <summary>
    /// Plan 2154: an every-scene addon whose Awake and OnDestroy are traced with the scene (Kopernicus's shadow manager logs "instance already existed"
    /// in its Awake when the scene before's instance has not been destroyed).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.EveryScene, false)]
    public class TestEverySceneAddon : MonoBehaviour
    {
        private void Awake() => Trace.Calls.Add("EveryAwake:" + HighLogic.LoadedScene);

        private void OnDestroy() => Trace.Calls.Add("EveryDestroy");
    }

    /// <summary>
    /// Plan 1680: an autopilot of the flight: it joins the controlled vessel's fly-by-wire chain and, when the pilot holds no pitch, pitches up by half and
    /// sets the throttle to three quarters (what an attitude hold or ascent guidance does to the control state).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class TestAutopilotAddon : MonoBehaviour
    {
        private Vessel _vessel;

        private void Update()
        {
            var v = FlightGlobals.ActiveVessel;
            if (v == null || v == _vessel)
                return;
            _vessel = v;
            v.OnFlyByWire += Fly;
        }

        private static void Fly(FlightCtrlState st)
        {
            if (Mathf.Abs(st.pitch) < 1e-6f)
                st.pitch = 0.5f;
            st.mainThrottle = 0.75f;
        }
    }

    /// <summary>Plan 1620: a toolbar addon of the flight, editor and space centre (the -5 startup), with hover callbacks, and a window its button opens.</summary>
    [KSPAddon(KSPAddon.Startup.FlightEditorAndKSC, false)]
    public class TestToolbarAddon : MonoBehaviour
    {
        private KSP.UI.Screens.ApplicationLauncherButton _button;
        private bool _open;

        private void Start()
        {
            Trace.Calls.Add("ToolbarStart:" + HighLogic.LoadedScene);
            GameEvents.onGUIApplicationLauncherReady.Add(OnReady);
            if (KSP.UI.Screens.ApplicationLauncher.Ready)
                OnReady();
        }

        private void OnReady()
        {
            if (_button != null)
                return;
            _button = KSP.UI.Screens.ApplicationLauncher.Instance.AddModApplication(() => _open = true, () => _open = false,
                () => Trace.Calls.Add("Hover"), () => Trace.Calls.Add("HoverOut"), null, null, KSP.UI.Screens.ApplicationLauncher.AppScenes.ALWAYS,
                GameDatabase.Instance.GetTexture("TestMod/icon", false));
        }

        private void OnDestroy()
        {
            Trace.Calls.Add("ToolbarDestroy");
            GameEvents.onGUIApplicationLauncherReady.Remove(OnReady);
        }

        private void OnGUI()
        {
            if (_open)
                GUILayout.Window(4242, new Rect(100, 100, 200, 80), id => GUILayout.Label("scene " + HighLogic.LoadedScene), "Test window");
        }
    }

    /// <summary>Plan 1620: a scenario module of the space centre and flight that counts its loads and keeps a value.</summary>
    [KSPScenario(ScenarioCreationOptions.AddToAllGames, GameScenes.SPACECENTER, GameScenes.FLIGHT)]
    public class TestScenario : ScenarioModule
    {
        public static TestScenario Instance;
        public int loads;
        public string note = "";

        public override void OnAwake() => Instance = this;

        public override void OnLoad(ConfigNode node)
        {
            loads = int.TryParse(node.GetValue("loads"), out var n) ? n + 1 : 1;
            note = node.GetValue("note") ?? "";
        }

        public override void OnSave(ConfigNode node)
        {
            node.AddValue("loads", loads);
            node.AddValue("note", note);
        }
    }
}
