// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2063: closing a window with the head's X turns off the mod's own shown flag of the window's draw target (or of a behaviour field of it), so
/// the mod saves the window closed. Fixtures are plain classes named after the Unity members; no install is read.
/// </summary>
public sealed class ModWindowVisibilityTests
{
    /// <summary>A behaviour with the Unity <c>enabled</c> property (a module's draw target).</summary>
    private sealed class Behaviour
    {
        public bool enabled { get; set; } = true;
    }

    /// <summary>A draw target that is a closure over its module: the module is a field, the target has no flag of its own.</summary>
    private sealed class Closure
    {
        public Behaviour Module = new();
    }

    /// <summary>A draw target with a plain field flag.</summary>
    private sealed class FieldFlag
    {
        public bool enabled = true;
    }

    [Fact]
    public void TurnOff_clears_the_enabled_property_of_the_target()
    {
        var module = new Behaviour();
        var turned = ModWindowVisibility.TurnOff(module);
        Assert.Same(module, turned);
        Assert.False(module.enabled);
        Assert.Equal(false, ModWindowVisibility.ShownOf(module));
    }

    /// <summary>A module whose window flag is <c>EnabledFlight</c>, with its own <c>Enabled</c> still on (MechJeb's shape).</summary>
    private sealed class FlightWindow
    {
        public bool EnabledFlight { get; set; } = true;
        public bool Enabled { get; set; } = true;
    }

    [Fact]
    public void TurnOff_clears_the_flight_flag_and_leaves_the_module_enabled()
    {
        var module = new FlightWindow();
        Assert.Same(module, ModWindowVisibility.TurnOff(module));
        Assert.False(module.EnabledFlight);
        Assert.True(module.Enabled);
    }

    [Fact]
    public void TurnOff_clears_the_enabled_field_of_the_target()
    {
        var target = new FieldFlag();
        Assert.Same(target, ModWindowVisibility.TurnOff(target));
        Assert.False(target.enabled);
    }

    [Fact]
    public void TurnOff_reaches_the_behaviour_a_closure_draws_through()
    {
        var closure = new Closure();
        var turned = ModWindowVisibility.TurnOff(closure);
        Assert.Same(closure.Module, turned);
        Assert.False(closure.Module.enabled);
    }

    /// <summary>The mod's own drawing object (the owner): its flag is the whole behaviour's; the window's flag is on the module it captured.</summary>
    private sealed class OwnerDraw
    {
        public bool enabled = true;
        public Behaviour Module = new();
    }

    [Fact]
    public void TurnOff_skips_the_owner_and_turns_off_the_window_module()
    {
        var owner = new OwnerDraw();
        var turned = ModWindowVisibility.TurnOff(owner, typeof(OwnerDraw).FullName!);
        Assert.Same(owner.Module, turned);
        Assert.False(owner.Module.enabled);
        Assert.True(owner.enabled);
    }

    /// <summary>A module the owner holds in a list; its title names the window it draws.</summary>
    private sealed class Windowed
    {
        public bool enabled { get; set; } = true;
        public string Title = "";
    }

    /// <summary>The drawing object: one draw target for every window, holding the modules in a list.</summary>
    private sealed class ModuleHolder
    {
        public readonly System.Collections.Generic.List<Windowed> Modules = new();
    }

    [Fact]
    public void TurnOff_finds_the_module_whose_title_names_the_window()
    {
        var holder = new ModuleHolder();
        var orbit = new Windowed { Title = "Orbit Info" };
        var ascent = new Windowed { Title = "Ascent Guidance" };
        holder.Modules.Add(orbit);
        holder.Modules.Add(ascent);
        var turned = ModWindowVisibility.TurnOff(holder, typeof(ModuleHolder).FullName!, "Orbit Info");
        Assert.Same(orbit, turned);
        Assert.False(orbit.enabled);
        Assert.True(ascent.enabled);
    }

    [Fact]
    public void TurnOff_on_a_target_with_no_shown_flag_changes_nothing()
    {
        var plain = new Closure { Module = null! };
        Assert.Null(ModWindowVisibility.TurnOff(plain));
        Assert.Null(ModWindowVisibility.TurnOff(null));
    }
}
