// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Mods;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1522 (ADR-019): mod support is found through <see cref="ModPlugins"/>; a mod's stock-job modules are aliases read through <see cref="ModuleFamilies"/>.</summary>
public class ModRegistryTests
{
    [Fact]
    public void Installed_mods_are_found_beside_the_program_in_assembly_order()
    {
        var names = ModPlugins.Installed.Select(m => m.Name).ToList();
        Assert.Contains("DMagic Orbital Science", names);
        Assert.Contains("ReStock", names);
        Assert.True(names.IndexOf("DMagic Orbital Science") < names.IndexOf("ReStock"));
    }

    [Fact]
    public void A_mods_modules_are_in_the_built_in_registry()
    {
        Assert.True(ModuleBehaviourRegistry.TryGet("DMSIGINT", out _));
        Assert.Contains("DMModuleScienceAnimate", ModuleBehaviourRegistry.BuiltInNames);
    }

    [Theory]
    [InlineData("ModuleRestockLaunchClamp", "LaunchClamp")]
    [InlineData("ModuleRestockLinkedMesh", "CModuleLinkedMesh")]
    [InlineData("ModuleEngines", "ModuleEngines")]
    public void An_alias_resolves_to_its_stock_module(string name, string stock)
    {
        Assert.Equal(stock, ModuleFamilies.Resolve(name));
        Assert.True(ModuleFamilies.Is(stock, name));
    }

    [Fact]
    public void The_family_lookups_accept_stock_and_aliased_names_and_nothing_else()
    {
        Assert.True(LaunchClampData.IsClampModule("LaunchClamp"));
        Assert.True(LaunchClampData.IsClampModule("ModuleRestockLaunchClamp"));
        Assert.False(LaunchClampData.IsClampModule("ModuleRestockLinkedMesh"));
        Assert.False(LaunchClampData.IsClampModule(null));
        Assert.True(LinkedMeshData.IsLinkedMeshModule("CModuleLinkedMesh"));
        Assert.True(LinkedMeshData.IsLinkedMeshModule("ModuleRestockLinkedMesh"));
        Assert.False(LinkedMeshData.IsLinkedMeshModule("LaunchClamp"));
    }
}
