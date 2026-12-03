// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1834: the two stand-in members TweakScale's prefab checks read, which threw a null reference on the parts of plan 1833's run. The
/// <c>GetModule&lt;T&gt;(index)</c> index counts the modules of type T (plan 1826); a part's game object takes its config name with the underscores read
/// as dots, so TweakScale's <c>SetupPrefab</c> finds the config (plan 1822).
/// </summary>
[Collection("NativeWorld")]
public sealed class PartModuleLookupTests
{
    private sealed class FirstOtherProbe : PartModule
    {
    }

    private sealed class IndexedProbe : PartModule
    {
    }

    [Fact]
    public void GetModule_by_index_counts_the_modules_of_that_type_not_the_part_list()
    {
        var part = new GameObject("lookup-index-probe").AddComponent<Part>();
        part.AddModule(typeof(FirstOtherProbe), "FirstOtherProbe");
        var first = part.AddModule(typeof(IndexedProbe), "IndexedProbe");
        var second = part.AddModule(typeof(IndexedProbe), "IndexedProbe");

        // The part's list starts with another module (B9's ModuleB9PartSwitch on a B9 part): index 0 is still the first module of the type.
        Assert.Same(first, part.Modules.GetModule<IndexedProbe>(0));
        Assert.Same(second, part.Modules.GetModule<IndexedProbe>(1));
        Assert.Null(part.Modules.GetModule<IndexedProbe>(2));
        Assert.Null(part.Modules.GetModule<IndexedProbe>(-1));
    }

    [Fact]
    public void GetModule_by_index_is_null_when_no_module_has_that_type()
    {
        var part = new GameObject("lookup-missing-probe").AddComponent<Part>();
        part.AddModule(typeof(FirstOtherProbe), "FirstOtherProbe");

        Assert.Null(part.Modules.GetModule<IndexedProbe>(0));
    }

    [Theory]
    [InlineData("B9_Adapter_SM1", "B9.Adapter.SM1")]
    [InlineData("Decoupler_2", "Decoupler.2")]
    [InlineData("fuelTank", "fuelTank")]
    [InlineData("radialDecoupler1-2", "radialDecoupler1-2")]
    public void Game_object_name_reads_underscores_as_dots(string configName, string gameObjectName)
    {
        Assert.Equal(gameObjectName, NativePartHost.GameObjectNameOf(configName));
    }

    [Theory]
    [InlineData("B9_Adapter_SM1")]
    [InlineData("Rockomax16_BW")]
    [InlineData("liquidEngine2-2_v2")]
    public void Tweak_scale_config_lookup_finds_the_config_of_a_game_object(string configName)
    {
        // TweakScale's SetupPrefab: config name.Replace('_', '.') == part.name. Every config name the stand-in gives a game object matches it.
        var configs = new[] { configName, "fuelTank" };
        var partName = NativePartHost.GameObjectNameOf(configName);

        Assert.Equal(configName, configs.FirstOrDefault(c => c.Replace('_', '.') == partName));
    }
}
