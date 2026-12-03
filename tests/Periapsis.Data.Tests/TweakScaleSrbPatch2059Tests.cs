// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Content;
using Xunit;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 2059: the patch database gives the RT-5 "Flea" the SRB behaviour's <c>ModuleEngines</c> exponents on its TweakScale module. TweakScale's
/// <c>patches/Squad/Engines.cfg</c> line <c>#@TWEAKSCALEBEHAVIOR[SRB]/MODULE[TweakScale] { }</c> is a ModuleManager copy, not a comment: the
/// preset's maxThrust, minFuelFlow and maxFuelFlow exponent (3) land on the part. Reads <c>PERIAPSIS_MOD_CORPUS</c> (a copy of
/// the mod install) or an install that has <c>GameData/TweakScale</c>; skipped without one.
/// </summary>
[Trait("Tier", "Install")]
public sealed class TweakScaleSrbPatch2059Tests
{
    [ModFact("TweakScale")]
    public void Flea_tweakscale_module_carries_the_srb_engine_exponents()
    {
        var root = ModTier.RootRequired("TweakScale");
        var db = ConfigDatabase.Build(Path.Combine(root, "GameData"));
        var flea = db.TopLevel("PART").Select(p => p.Node).Single(p => p.GetValues("name").Contains("solidBooster_sm_v2"));
        var module = flea.Nodes.Single(m => m.Name == "MODULE" && m.GetValues("name").Contains("TweakScale"));
        Assert.Equal("stack", module.GetValues("type").Single());
        var exponents = module.Nodes.Single(n => n.Name == "TWEAKSCALEEXPONENTS");
        Assert.Equal("ModuleEngines", exponents.GetValues("name").Single());
        Assert.Equal("3", exponents.GetValues("maxThrust").Single());
        Assert.Equal("3", exponents.GetValues("minFuelFlow").Single());
        Assert.Equal("3", exponents.GetValues("maxFuelFlow").Single());
    }
}
