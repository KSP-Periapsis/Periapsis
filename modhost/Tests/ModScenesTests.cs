// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1620: scenes beyond the flight with the fixture mod: an addon of the space centre, editor and flight (the corpus's -5 startup) starts in each scene,
/// is destroyed when the scene ends and starts again in the next; its toolbar button is there in every scene, its hover callbacks run, and its window opens
/// from it; a scenario module loads its saved node in its scenes, saves it when the scene ends, and the saved text carries it into a new provider.
/// </summary>
[Collection("NativeWorld")]
public sealed class ModScenesTests : IDisposable
{
    public void Dispose() => ExternalModules.Provider = null;

    private static string InstallWithTestMod()
    {
        var root = Path.Combine(CorpusCopy.RunRoot, "periapsis-1620-" + Guid.NewGuid().ToString("N"));
        var plugins = Path.Combine(root, "GameData", "TestMod", "Plugins");
        Directory.CreateDirectory(plugins);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Periapsis.ModHost.TestMod.dll"), Path.Combine(plugins, "Periapsis.ModHost.TestMod.dll"));
        return root;
    }

    private static List<string> Trace(NativeModuleProvider p) =>
        (List<string>)p.Loader!.Assemblies[0].GetType("Periapsis.ModHost.TestMod.Trace")!.GetField("Calls")!.GetValue(null)!;

    private static object Field(object o, string name) => o.GetType().GetField(name)!.GetValue(o)!;

    [Fact]
    public void An_addon_and_its_toolbar_button_follow_the_scenes_and_a_scenario_keeps_its_node()
    {
        var install = InstallWithTestMod();
        if (StockInstall.Root is null)
            return;
        var p = new NativeModuleProvider(install, new[] { "TestMod" }) { StockDataInstallRoot = StockInstall.Root };
        p.EnterScene(ExternalScene.SpaceCentre);
        var trace = Trace(p);
        Assert.Contains("ToolbarStart:SPACECENTER", trace);
        var button = Assert.Single(p.ToolbarButtons());
        Assert.False(button.On);

        // Hover callbacks.
        p.ToolbarHover(button.Key, true);
        p.ToolbarHover(button.Key, false);
        Assert.Equal(new[] { "Hover", "HoverOut" }, trace.Where(c => c.StartsWith("Hover", StringComparison.Ordinal)));

        // The button opens the window in this scene, ticked by SceneStep.
        p.ToolbarPress(button.Key);
        p.SceneStep(0.02);
        var window = Assert.Single(p.GuiWindows(), w => !w.Screen);
        Assert.Contains(window.Elements, e => e.Text == "scene SPACECENTER");

        // The scenario module of the space centre: first load.
        var scenario = Assert.Single(p.Scenarios);
        Assert.Equal(1, (int)Field(scenario, "loads"));
        scenario.GetType().GetField("note")!.SetValue(scenario, "kept");

        // The editor: the addon is destroyed and made again, the toolbar is fresh (its button off), the scenario is not in this scene.
        p.EnterScene(ExternalScene.Editor);
        Assert.Contains("ToolbarDestroy", trace);
        Assert.Contains("ToolbarStart:EDITOR", trace);
        Assert.False(Assert.Single(p.ToolbarButtons()).On);
        Assert.Empty(p.Scenarios);
        Assert.DoesNotContain(p.GuiWindows(), w => !w.Screen);

        // The flight: the scenario loads what the space centre saved.
        p.EnterScene(ExternalScene.Flight);
        Assert.Contains("ToolbarStart:FLIGHT", trace);
        scenario = Assert.Single(p.Scenarios);
        Assert.Equal(2, (int)Field(scenario, "loads"));
        Assert.Equal("kept", (string)Field(scenario, "note"));

        // The save text carries it into another provider (a loaded game).
        var text = p.SaveScenarios();
        Assert.NotNull(text);
        Assert.Contains("TestScenario", text);
        var q = new NativeModuleProvider(install, new[] { "TestMod" }) { StockDataInstallRoot = StockInstall.Root };
        q.LoadScenarios(text);
        q.EnterScene(ExternalScene.SpaceCentre);
        scenario = Assert.Single(q.Scenarios);
        Assert.Equal(3, (int)Field(scenario, "loads"));
        Assert.Equal("kept", (string)Field(scenario, "note"));
    }

    /// <summary>
    /// Plan 2154: the main menu's addons are made by the staged load before any scene is entered, so the first scene (a pad launch goes straight to the
    /// flight) found them alive: Kopernicus's shadow manager then logged "ShadowMan instance already existed?" in its Awake. The original destroys the
    /// menu's addons when the first scene loads, so the scene's own are made with none of the menu's left.
    /// </summary>
    [Fact]
    public void The_first_scene_ends_the_menu_the_staged_load_started_before_it_makes_its_own_every_scene_addons()
    {
        var install = InstallWithTestMod();
        if (StockInstall.Root is null)
            return;
        var p = new NativeModuleProvider(install, new[] { "TestMod" }) { StockDataInstallRoot = StockInstall.Root };
        var steps = ((IExternalStagedStart)p).StartWorldSteps(Array.Empty<ExternalBody>());
        while (steps.MoveNext())
        {
        }

        var trace = Trace(p);
        var menuAwake = trace.LastIndexOf("EveryAwake:" + GameScenes.MAINMENU);
        Assert.True(menuAwake >= 0, "the menu made the every-scene addon: " + string.Join(",", trace));
        Assert.DoesNotContain("EveryDestroy", trace.Skip(menuAwake));

        p.EnterScene(ExternalScene.SpaceCentre);
        var sceneAwake = trace.LastIndexOf("EveryAwake:" + GameScenes.SPACECENTER);
        Assert.True(sceneAwake > menuAwake, "the space centre made its own: " + string.Join(",", trace));
        Assert.Contains("EveryDestroy", trace.Skip(menuAwake).Take(sceneAwake - menuAwake));
    }

    [Fact]
    public void The_corpus_startup_values_map_to_their_scenes()
    {
        Assert.Equal(-4, (int)KSPAddon.Startup.FlightAndEditor);
        Assert.Equal(-5, (int)KSPAddon.Startup.FlightEditorAndKSC);
        Assert.True(NativeModLoader.StartsIn(KSPAddon.Startup.FlightAndEditor, KSPAddon.Startup.EditorAny));
        Assert.False(NativeModLoader.StartsIn(KSPAddon.Startup.FlightAndEditor, KSPAddon.Startup.SpaceCentre));
        Assert.True(NativeModLoader.StartsIn(KSPAddon.Startup.FlightEditorAndKSC, KSPAddon.Startup.SpaceCentre));
        Assert.True(NativeModLoader.StartsIn(KSPAddon.Startup.EveryScene, KSPAddon.Startup.TrackingStation));
        Assert.False(NativeModLoader.StartsIn(KSPAddon.Startup.Flight, KSPAddon.Startup.EditorAny));
    }
}
