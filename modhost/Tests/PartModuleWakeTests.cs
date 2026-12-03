// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1821: a part module is in its part's module list when its OnAwake runs. TweakScale's module reads <c>part.Modules.OfType&lt;TweakScale&gt;().First()</c>
/// from its awake, so a module that wakes before it is listed threw "Sequence contains no elements" and its scale state (type, scaler) was never set;
/// the companion's buoyancy integrator then found no TweakScale module on its part.
/// </summary>
[Collection("NativeWorld")]
public sealed class PartModuleWakeTests
{
    private sealed class WakeProbe : PartModule
    {
        public static bool ListedInAwake;

        public override void OnAwake() => ListedInAwake = part != null && part.Modules.Cast<PartModule>().Contains(this);
    }

    [Fact]
    public void A_module_is_listed_on_its_part_before_its_OnAwake_runs_and_only_once()
    {
        WakeProbe.ListedInAwake = false;
        var part = new UnityEngine.GameObject("wake-probe").AddComponent<Part>();

        var module = part.AddModule(typeof(WakeProbe), "WakeProbe");

        Assert.True(WakeProbe.ListedInAwake);
        Assert.Same(part, module!.part);
        Assert.Single(part.Modules.Cast<PartModule>());
    }

    private sealed class OtherProbe : PartModule
    {
    }

    /// <summary>
    /// Plan 1826: <c>GetModule&lt;T&gt;(index)</c> is the index-th module of type T, not the index-th listed module. TweakScale's prefab check asks for
    /// <c>GetModule&lt;TweakScale&gt;(0)</c> on a B9 part whose first listed module is <c>ModuleB9PartSwitch</c>; the list index gave null there.
    /// </summary>
    [Fact]
    public void GetModule_by_index_counts_the_modules_of_that_type()
    {
        var part = new UnityEngine.GameObject("index-probe").AddComponent<Part>();
        part.AddModule(typeof(OtherProbe), "OtherProbe");
        var first = part.AddModule(typeof(WakeProbe), "WakeProbe");
        var second = part.AddModule(typeof(WakeProbe), "WakeProbe");

        Assert.Same(first, part.Modules.GetModule<WakeProbe>(0));
        Assert.Same(second, part.Modules.GetModule<WakeProbe>(1));
        Assert.Null(part.Modules.GetModule<WakeProbe>(2));
        Assert.Null(part.Modules.GetModule<WakeProbe>(-1));
    }
}
