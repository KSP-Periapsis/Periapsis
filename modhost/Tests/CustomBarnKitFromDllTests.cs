// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;
using Xunit.Abstractions;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1660: the building-levels mod (CustomBarnKit.dll) binds whole and its space-centre addon puts its own career-variables subclass in place of the
/// stand-in's instance, with no exception thrown through its code.
/// </summary>
[Collection("NativeWorld")]
[Trait("Tier", "Install")]
public sealed class CustomBarnKitFromDllTests : IDisposable
{
    private readonly ITestOutputHelper _out;

    public CustomBarnKitFromDllTests(ITestOutputHelper o) => _out = o;

    public void Dispose() => ExternalModules.Provider = null;

    [ModCorpusFact]
    public void The_space_centre_runs_the_mods_own_career_variables()
    {
        var exceptions = new List<string>();
        var provider = CorpusCopy.Provider(new[] { "ModuleManager.4.2.3.dll", "CustomBarnKit" });
        provider.Log = (k, t) =>
        {
            if (k == "Exception" && t.Contains("at CustomBarnKit.", StringComparison.Ordinal))
                exceptions.Add(string.Join(" | ", t.Split('\n').Take(6)));
        };
        ModBundleTests.SupplyBodies(provider);
        foreach (var scene in new[] { ExternalScene.MainMenu, ExternalScene.SpaceCentre })
        {
            provider.EnterScene(scene);
            for (var i = 0; i < 5; i++)
                provider.SceneStep(0.02);
        }
        var instance = GameVariables.Instance;
        _out.WriteLine("instance " + instance?.GetType().FullName);
        foreach (var e in exceptions)
            _out.WriteLine("  [exception] " + e);
        Assert.Contains(provider.SceneAddons, a => a.GetType().FullName == "CustomBarnKit.CustomBarnKit");
        Assert.Equal("CustomBarnKit.CustomGameVariables", instance?.GetType().FullName);
        Assert.Empty(exceptions);
    }

    /// <summary>
    /// Plan 1898: the mod's addon finds the space centre's stand-in buildings and sets their level costs from its config (default.cfg: each building three
    /// levels; VAB and SPH 56000 / 225000 / 845000, pad and runway and astronauts and mission 19000 / 75000 / 282000, tracking and administration
    /// 38000 / 150000 / 563000, research 113000 / 451000 / 1690000). The career reads them back.
    /// </summary>
    [ModCorpusFact]
    public void The_space_centre_buildings_take_the_mods_prices()
    {
        var provider = CorpusCopy.Provider(new[] { "ModuleManager.4.2.3.dll", "CustomBarnKit" });
        ModBundleTests.SupplyBodies(provider);
        ((IExternalModuleProvider)provider).SupplyCareer(new ExternalCareer(true, 1000, 0, 0, Array.Empty<(string, string, bool)>()));
        foreach (var scene in new[] { ExternalScene.MainMenu, ExternalScene.SpaceCentre })
        {
            provider.EnterScene(scene);
            for (var i = 0; i < 5; i++)
                provider.SceneStep(0.02);
        }
        var costs = ((IExternalFacilityLevels)provider).FacilityCosts();
        Assert.NotNull(costs);
        Assert.Equal(9, costs!.Count);
        Assert.Equal(new double[] { 56000, 225000, 845000 }, costs["VehicleAssemblyBuilding"]);
        Assert.Equal(new double[] { 56000, 225000, 845000 }, costs["SpaceplaneHangar"]);
        Assert.Equal(new double[] { 19000, 75000, 282000 }, costs["LaunchPad"]);
        Assert.Equal(new double[] { 19000, 75000, 282000 }, costs["Runway"]);
        Assert.Equal(new double[] { 19000, 75000, 282000 }, costs["AstronautComplex"]);
        Assert.Equal(new double[] { 19000, 75000, 282000 }, costs["MissionControl"]);
        // The first three are CBK's; the fourth level is the install's OPM patch (levels = 4, upgrades ... 2185000), which the mod applies.
        Assert.Equal(new double[] { 38000, 150000, 563000, 2185000 }, costs["TrackingStation"]);
        Assert.Equal(new double[] { 38000, 150000, 563000 }, costs["Administration"]);
        Assert.Equal(new double[] { 113000, 451000, 1690000 }, costs["ResearchAndDevelopment"]);
    }
}
