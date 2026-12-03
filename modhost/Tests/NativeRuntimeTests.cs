// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections;
using Periapsis.Data.Parts;
using Periapsis.ModHost.Native;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>The stand-ins' state is global (as the original's), so every test that makes a world runs in this one collection.</summary>
[CollectionDefinition("NativeWorld", DisableParallelization = true)]
public sealed class NativeWorldCollection
{
}

/// <summary>Plan 1610: the engine look-alike's lifecycle and the part module reflection, with a test mod loaded as a compiled mod DLL is.</summary>
[Collection("NativeWorld")]
public class NativeRuntimeTests
{
    private sealed class Probe : MonoBehaviour
    {
        public readonly List<string> Calls = new();

        private void Awake() => Calls.Add("Awake");

        private void Start() => Calls.Add("Start");

        private void FixedUpdate() => Calls.Add("FixedUpdate");

        private void Update() => Calls.Add("Update");

        private void OnDestroy() => Calls.Add("OnDestroy");

        public void Go() => StartCoroutine(Wait());

        private IEnumerator Wait()
        {
            Calls.Add("co:begin");
            yield return new WaitForSeconds(0.05f);
            Calls.Add("co:after");
            yield return null;
            Calls.Add("co:end");
        }
    }

    [Fact]
    public void Messages_run_in_the_engines_order_and_a_destroyed_object_equals_null()
    {
        var rt = Periapsis.ModHost.Native.Engine.EngineRuntime.Reset();
        var go = new GameObject("probe");
        var p = go.AddComponent<Probe>();
        Assert.Equal(new[] { "Awake" }, p.Calls);
        rt.Tick(0.02f);
        Assert.Equal(new[] { "Awake", "Start", "FixedUpdate", "Update" }, p.Calls);
        p.Calls.Clear();
        p.Go();
        Assert.Equal(new[] { "co:begin" }, p.Calls);
        rt.Tick(0.02f);
        rt.Tick(0.02f);
        Assert.DoesNotContain("co:after", p.Calls);
        rt.Tick(0.02f); // 0.06 s elapsed
        Assert.Contains("co:after", p.Calls);
        Assert.DoesNotContain("co:end", p.Calls);
        rt.Tick(0.02f);
        Assert.Contains("co:end", p.Calls);
        UnityEngine.Object.Destroy(p);
        Assert.True(p != null); // destruction waits for the end of the tick
        rt.Tick(0.02f);
        Assert.True(p == null);
        Assert.Equal("OnDestroy", p!.Calls[^1]);
    }

    [Fact]
    public void An_exception_in_a_message_is_logged_and_the_loop_goes_on()
    {
        var rt = Periapsis.ModHost.Native.Engine.EngineRuntime.Reset();
        var go = new GameObject("x");
        go.AddComponent<Thrower>();
        var p = go.AddComponent<Probe>();
        rt.Tick(0.02f);
        Assert.Contains("Update", p.Calls);
        Assert.Contains(rt.Log, l => l.Kind == Periapsis.ModHost.Native.Engine.LogKind.Exception && l.Text.Contains("boom"));
    }

    private sealed class Thrower : MonoBehaviour
    {
        private void Update() => throw new InvalidOperationException("boom");
    }

    private static string GameDataWithTestMod()
    {
        var root = Path.Combine(CorpusCopy.RunRoot, "periapsis-modhost-" + Guid.NewGuid().ToString("N"));
        var plugins = Path.Combine(root, "TestMod", "Plugins");
        Directory.CreateDirectory(plugins);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Periapsis.ModHost.TestMod.dll"), Path.Combine(plugins, "Periapsis.ModHost.TestMod.dll"));
        return root;
    }

    private const string PartText = """
        PART
        {
            name = tm.part
            title = Test part
            MODULE
            {
                name = TestModule
                label = hello
                flag = True
                count = 7
                rate = 2.5
                big = 1e10
                runs = 3
                NOTE
                {
                    text = kept
                }
            }
            MODULE
            {
                name = SomethingElse
            }
            MODULE
            {
                name = HidingModule
            }
        }
        """;

    private static object Field(PartModule m, string name) => m.Fields[name]?.GetValue(m) ?? m.GetType().GetField(name)!.GetValue(m)!;

    [Fact]
    public void A_mod_dll_binds_to_the_stand_ins_and_its_module_reads_fields_events_actions_and_saves()
    {
        var loader = NativeModLoader.Load(GameDataWithTestMod(), "TestMod");
        Assert.Empty(loader.Failures);
        Assert.True(loader.Modules.ContainsKey("TestModule"));
        Assert.True(loader.Modules.ContainsKey("HidingModule"));
        Assert.Same(loader.Modules["TestModule"], loader.Resolve("TestModule")); // plan 1781: the layer is on by default, so the DLL's class resolves
        // The DLL's base class is our stand-in, one type identity.
        Assert.Same(typeof(PartModule), loader.Modules["TestModule"].BaseType);
        Assert.NotSame(typeof(TestMod.TestModule), loader.Modules["TestModule"]);

        var world = new NativeWorld(null, null, null);
        world.Mirror(new VesselView("Home", true, 70000, Vessel.Situations.PRELAUNCH, 70, 0, 0, "LaunchPad", ""));
        var part = PartCatalogue.FromText(PartText).ByName["tm_part"];
        var host = NativePartHost.Create(world, part, n => loader.Resolve(n, force: true), 42, new[] { ("deploy", 1.0) }, PartModule.StartState.PreLaunch);
        Assert.Equal(new[] { 0, 2 }, host.Modules.Select(m => m.ConfigIndex).ToArray());
        var m = host.Modules[0].Module;
        Assert.Equal("TestModule", m.moduleName);
        Assert.Same(host.Part, m.part);
        Assert.Same(world.Vessel, m.vessel);
        Assert.Equal("hello", Field(m, "label"));
        Assert.Equal(true, Field(m, "flag"));
        Assert.Equal(7, Field(m, "count"));
        Assert.Equal(2.5f, (float)Field(m, "rate"), 6);
        Assert.Equal(1e10, (double)Field(m, "big"), 1);
        Assert.Equal(3, Field(m, "runs"));
        Assert.Equal("kept", Field(m, "note"));

        var trace = (List<string>)loader.Modules["TestModule"].Assembly.GetType("Periapsis.ModHost.TestMod.Trace")!.GetField("Calls")!.GetValue(null)!;
        // Plan 1633: the part's prefab wakes and loads its two modules first (made once per definition), then the instance's wake, load and start.
        Assert.Equal(new[] { "OnAwake", "OnAwake", "OnLoad", "OnLoad", "OnAwake", "OnAwake", "OnLoad", "OnLoad", "OnStart:PreLaunch", "OnStart:PreLaunch" }, trace.ToArray());

        // Events and actions from the attributes; guiName defaults to the method name.
        Assert.Equal("Run", m.Events["RunEvent"].guiName);
        Assert.True(m.Events["RunEvent"].guiActive);
        Assert.False(m.Events["HiddenEvent"].active);
        Assert.Equal("HiddenEvent", m.Events["HiddenEvent"].guiName);
        Assert.Equal("Run it", m.Actions["RunAction"].guiName);
        Assert.Equal("State", m.Fields["state"].guiName);

        world.Tick(0.02);
        m.Events["RunEvent"].Invoke();
        Assert.Equal("waiting", Field(m, "state"));
        for (var i = 0; i < 6; i++)
            world.Tick(0.02);
        Assert.True("done" == (string)Field(m, "state"), string.Join("\n", world.Runtime.Log.Select(l => l.Kind + " " + l.Text)));
        m.Actions["RunAction"].Invoke(new KSPActionParam(KSPActionGroup.None, KSPActionType.Activate));
        Assert.Equal(5, Field(m, "runs"));
        Assert.True((int)Field(m, "updates") > 0 && (int)Field(m, "fixedUpdates") > 0);

        // A base event hidden with `new` and no attribute runs the hiding method [H].
        var hiding = host.Modules[1].Module;
        hiding.Events["RunEvent"].Invoke();
        Assert.Equal("hidden-run", Field(hiding, "state"));

        // Save writes name, isEnabled, the persistent fields and the module's own node; loading it back restores them.
        var saved = host.Save()[0];
        Assert.Equal("TestModule", saved.GetValue("name"));
        Assert.Equal("5", saved.GetValue("runs"));
        Assert.Equal("waiting", saved.GetValue("state")); // the action started a new wait
        Assert.Null(saved.GetValue("label")); // not persistent
        Assert.Equal("kept", saved.GetNode("NOTE")!.GetValue("text"));
        var again = host.Part.AddModule(loader.Modules["TestModule"], "TestModule");
        again.Load(saved);
        Assert.Equal(5, Field(again, "runs"));
        Assert.Equal("kept", Field(again, "note"));

        // Addons for the main menu start once.
        var once = new HashSet<Type>();
        // (Plan 2154: the fixture's every-scene addon starts at every call, so the once-only one is picked out by name.)
        Assert.Single(loader.StartAddons(KSPAddon.Startup.MainMenu, once), a => a.GetType().Name == "TestAddon");
        Assert.DoesNotContain(loader.StartAddons(KSPAddon.Startup.MainMenu, once), a => a.GetType().Name == "TestAddon");
        world.Tick(0.02);
        Assert.Contains("AddonStart", trace);
    }

    [Fact]
    public void Config_text_parses_by_field_type_and_a_bad_value_keeps_the_default()
    {
        var node = new ConfigNode("MODULE");
        node.AddValue("x", 1.5f);
        node.AddValue("b", true);
        Assert.Equal("1.5", node.GetValue("x"));
        Assert.Equal("True", node.GetValue("b"));
        var data = NodeConvert.ToData(node);
        Assert.Equal("1.5", data.GetValues("x")[0]);
        Assert.Equal("MODULE", NodeConvert.ToStub(data).name);
    }

    [Fact]
    public void The_load_context_hands_a_mod_our_stand_in_for_each_binding_name()
    {
        foreach (var name in new[] { "Assembly-CSharp", "UnityEngine.CoreModule", "UnityEngine.AnimationModule", "UnityEngine.PhysicsModule", "UnityEngine.InputLegacyModule", "UnityEngine.IMGUIModule", "UnityEngine.TextRenderingModule" })
        {
            var asm = NativeModLoadContext.StandIns[name];
            Assert.Equal(name, asm.GetName().Name);
            Assert.Equal(new Version(0, 0, 0, 0), asm.GetName().Version);
            Assert.Empty(asm.GetName().GetPublicKeyToken() ?? Array.Empty<byte>());
        }
    }

    // Plan 1946: our own tolerance (1e-8 units), not a value from the original. MechJeb's fuel-flow simulation reads it; a stand-in
    // that kept 0 gave 0 to 16 max-steps lines per ascent in plan 1940's baseline runs.
    [Fact]
    public void A_new_part_starts_its_resource_request_threshold_at_a_small_positive_tolerance()
    {
        var go = new GameObject("threshold-probe");
        var part = go.AddComponent<Part>();
        Assert.Equal(1e-8, part.resourceRequestRemainingThreshold, 12);
    }
}
