// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 357: the exhaust each stock engine's own EFFECTS blocks choose, per mode (corpus-guarded).</summary>
public class EngineEffects357Tests
{
    private readonly ITestOutputHelper _out;
    public EngineEffects357Tests(ITestOutputHelper o) => _out = o;

    private static PartCatalogue? Stock()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return null;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        return catalogue;
    }

    [Fact]
    public void Hand_values_of_the_emission_curve()
    {
        var f = new EngineFlame(PlumeStyle.AfterburnerFlame, "smokePoint", new[] { (0.0, 0.0), (0.16, 0.0), (0.3, 0.5), (0.5, 1.0), (1.0, 1.0) }, false);
        Assert.Equal(0.0, f.EmissionAt(0.1), 9);
        Assert.Equal(0.0, f.EmissionAt(0.16), 9);
        Assert.Equal(0.25, f.EmissionAt(0.23), 9);
        Assert.Equal(1.0, f.EmissionAt(0.7), 9);
        Assert.Equal(1.0, new EngineFlame(null, null, System.Array.Empty<(double, double)>(), false).EmissionAt(0.4), 9);
    }

    [Fact]
    public void A_jet_whose_effects_are_a_mods_particle_kind_gets_no_plume_of_ours()
    {
        // Plan 2112: B9's F119 declares its flame and smoke as SmokeScreen's MODEL_MULTI_SHURIKEN_PERSIST. Read as "no particle entry", the engine fell back to its propellant style
        // (air-breathing: an orange cone with a round disc at its square nozzle) beside the mod's own particles.
        var def = PartDefinition.Parse(@"
PART
{
    name = jet
    mass = 1
    EFFECTS
    {
        power_wet
        {
            MODEL_MULTI_SHURIKEN_PERSIST
            {
                name = flame
                modelName = B9_Aerospace/FX/HR/flamejet3
                transformName = thrust_transform
            }
        }
    }
    MODULE
    {
        name = ModuleEnginesFX
        engineID = Wet
        powerEffectName = power_wet
        PROPELLANT { name = LiquidFuel }
        PROPELLANT { name = IntakeAir }
    }
}");
        var flame = EngineEffects.Resolve(def, false);
        Assert.Null(flame.Style);
        Assert.True(EngineEffects.IsParticleEntry("MODEL_MULTI_SHURIKEN_PERSIST"));
        Assert.True(EngineEffects.IsParticleEntry("MODEL_PARTICLE"));
        Assert.False(EngineEffects.IsParticleEntry("AUDIO"));
        // The same engine with no EFFECTS keeps the propellant style.
        var plain = PartDefinition.Parse("PART\n{\n name = jet\n mass = 1\n MODULE\n {\n  name = ModuleEnginesFX\n  PROPELLANT { name = LiquidFuel }\n  PROPELLANT { name = IntakeAir }\n }\n}");
        Assert.Equal(PlumeStyle.AirBreathing, EngineEffects.Resolve(plain, false).Style);
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Each_stock_engine_shows_the_exhaust_its_effects_define()
    {
        var c = Stock();
        Assert.NotNull(c);
        PlumeStyle? Of(string part, bool secondary)
        {
            Assert.True(c.TryGet(part, out var def), part);
            var flame = EngineEffects.Resolve(def, secondary);
            _out.WriteLine($"{part,-16} secondary={secondary,-5} style={flame.Style?.ToString() ?? "none"} transform={flame.TransformName} keys={flame.Emission.Count} diamonds={flame.Diamonds}");
            return flame.Style;
        }

        // Air-breathing jets: smoke trails only, so no flame.
        Assert.Null(Of("miniJetEngine", false));
        Assert.Null(Of("JetEngine", false));
        Assert.Null(Of("turboFanSize2", false));
        // Panther: dry has smoke only, the afterburner (wet) is the shock effect.
        Assert.Null(Of("turboJet", false));
        Assert.Equal(PlumeStyle.AfterburnerFlame, Of("turboJet", true));
        // Whiplash: the afterburner flame with its shock diamonds.
        Assert.Equal(PlumeStyle.AfterburnerFlame, Of("turboFanEngine", false));
        Assert.True(EngineEffects.Resolve(Stock()!.TryGet("turboFanEngine", out var wd) ? wd : null, false).Diamonds);
        // Dual-mode engine: red shock exhaust air-breathing, blue shock closed-cycle.
        Assert.Equal(PlumeStyle.ShockRed, Of("RAPIER", false));
        Assert.Equal(PlumeStyle.ShockBlue, Of("RAPIER", true));
        // A rocket whose effects hold no particle keeps its propellant style.
        Assert.Equal(PlumeStyle.LiquidFuelOxidizer, Of("liquidEngine3_v2", false));
    }
}
